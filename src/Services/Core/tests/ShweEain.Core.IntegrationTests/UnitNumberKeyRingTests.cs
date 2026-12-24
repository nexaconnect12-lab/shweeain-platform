using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using ShweEain.Listing.Infrastructure;

namespace ShweEain.Core.IntegrationTests;

/// <summary>The unit-number key ring is encrypted at rest with the configured certificate (K-101, THREAT_MODEL T-60).</summary>
public sealed class UnitNumberKeyRingTests : IDisposable
{
    private const string Purpose = "ShweEain.Listing.UnitNumber.v1";

    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("shweeain-keyring-");
    private readonly string _password = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));

    public void Dispose() => _dir.Delete(recursive: true);

    [Fact]
    public void Keys_are_written_encrypted_and_read_back_only_with_the_certificate()
    {
        var keys = Path.Combine(_dir.FullName, "keys");
        var certificate = WriteCertificate("current.pfx");
        var settings = new Dictionary<string, string?>
        {
            [UnitNumberKeyRing.KeysPathKey] = keys,
            [UnitNumberKeyRing.CertificatePathKey] = certificate,
            [UnitNumberKeyRing.CertificatePasswordKey] = _password,
        };

        var secret = Provider(settings, "Production").CreateProtector(Purpose).Protect("12-345");

        var xml = string.Concat(Directory.GetFiles(keys, "*.xml").Select(File.ReadAllText));
        Assert.Contains("<encryptedSecret", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("<masterKey", xml, StringComparison.Ordinal);

        // Another instance with the same certificate reads it; a copy of the folder without the certificate cannot.
        Assert.Equal("12-345", Provider(settings, "Production").CreateProtector(Purpose).Unprotect(secret));
        var withoutCertificate = new Dictionary<string, string?> { [UnitNumberKeyRing.KeysPathKey] = keys };
        Assert.ThrowsAny<CryptographicException>(() => Provider(withoutCertificate, "Development").CreateProtector(Purpose).Unprotect(secret));
    }

    [Fact]
    public void A_previous_certificate_still_reads_keys_after_a_rotation()
    {
        var keys = Path.Combine(_dir.FullName, "keys");
        var old = WriteCertificate("old.pfx");
        var secret = Provider(new Dictionary<string, string?>
        {
            [UnitNumberKeyRing.KeysPathKey] = keys,
            [UnitNumberKeyRing.CertificatePathKey] = old,
            [UnitNumberKeyRing.CertificatePasswordKey] = _password,
        }, "Production").CreateProtector(Purpose).Protect("07-01");

        var rotated = Provider(new Dictionary<string, string?>
        {
            [UnitNumberKeyRing.KeysPathKey] = keys,
            [UnitNumberKeyRing.CertificatePathKey] = WriteCertificate("new.pfx"),
            [UnitNumberKeyRing.CertificatePasswordKey] = _password,
            [UnitNumberKeyRing.PreviousCertificatePathsKey] = old,
        }, "Production");
        Assert.Equal("07-01", rotated.CreateProtector(Purpose).Unprotect(secret));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Production_refuses_to_start_without_a_key_path_or_a_certificate(bool keysPath, bool certificate)
    {
        var settings = new Dictionary<string, string?>();
        if (keysPath)
        {
            settings[UnitNumberKeyRing.KeysPathKey] = Path.Combine(_dir.FullName, "keys");
        }

        if (certificate)
        {
            settings[UnitNumberKeyRing.CertificatePathKey] = WriteCertificate("c.pfx");
            settings[UnitNumberKeyRing.CertificatePasswordKey] = _password;
        }

        Assert.Throws<InvalidOperationException>(() => Provider(settings, "Production"));
    }

    [Fact]
    public void Production_refuses_an_unencrypted_key_in_the_ring()
    {
        var keys = Path.Combine(_dir.FullName, "keys");
        Provider(new Dictionary<string, string?> { [UnitNumberKeyRing.KeysPathKey] = keys }, "Development").CreateProtector(Purpose).Protect("1");
        var error = Assert.Throws<InvalidOperationException>(() => Provider(new Dictionary<string, string?>
        {
            [UnitNumberKeyRing.KeysPathKey] = keys,
            [UnitNumberKeyRing.CertificatePathKey] = WriteCertificate("c.pfx"),
            [UnitNumberKeyRing.CertificatePasswordKey] = _password,
        }, "Production"));
        Assert.Contains("not encrypted", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_wrong_password_fails_at_start_without_revealing_the_password()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Provider(new Dictionary<string, string?>
        {
            [UnitNumberKeyRing.KeysPathKey] = Path.Combine(_dir.FullName, "keys"),
            [UnitNumberKeyRing.CertificatePathKey] = WriteCertificate("c.pfx"),
            [UnitNumberKeyRing.CertificatePasswordKey] = "not-the-password",
        }, "Production"));
        Assert.DoesNotContain("not-the-password", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_password, error.Message, StringComparison.Ordinal);
    }

    private string WriteCertificate(string name)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=shweeain-keyring-test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        var path = Path.Combine(_dir.FullName, name);
        File.WriteAllBytes(path, certificate.Export(X509ContentType.Pfx, _password));
        return path;
    }

    private static IDataProtectionProvider Provider(Dictionary<string, string?> settings, string environment)
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        UnitNumberKeyRing.Configure(services.AddDataProtection().SetApplicationName("shweeain-core"), configuration, new Environment(environment));
        return services.BuildServiceProvider().GetRequiredService<IDataProtectionProvider>();
    }

    private sealed class Environment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "ShweEain.Core.Api";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
