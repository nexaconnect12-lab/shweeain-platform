using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace ShweEain.Listing.Infrastructure;

/// <summary>
/// Where the unit-number key ring lives and how it is protected at rest (K-101, THREAT_MODEL T-60). The key files are
/// encrypted with an X.509 certificate (<c>DataProtection:Certificate:Path</c>, a PKCS#12 file, and its password), so a
/// copy of the key folder plus a database backup no longer reveals unit numbers without the certificate, which is kept
/// in the host's secret store. Provider-neutral until hosting is chosen (D-16); a KMS can replace it later.
/// Outside Development and Testing both the key path and the certificate are required.
/// </summary>
internal static class UnitNumberKeyRing
{
    public const string KeysPathKey = "DataProtection:KeysPath";
    public const string CertificatePathKey = "DataProtection:Certificate:Path";
    public const string CertificatePasswordKey = "DataProtection:Certificate:Password";

    /// <summary>Earlier certificates, separated by <c>;</c>, still accepted for reading keys during a rotation.</summary>
    public const string PreviousCertificatePathsKey = "DataProtection:Certificate:PreviousPaths";

    public static void Configure(IDataProtectionBuilder dataProtection, IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(dataProtection);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        var relaxed = environment.IsDevelopment() || environment.IsEnvironment("Testing");

        if (configuration[KeysPathKey] is { Length: > 0 } keysPath)
        {
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
            if (!relaxed && Unencrypted(keysPath) is { } file)
            {
                // Left from before the certificate, or planted: Data Protection would accept it as a key like any other.
                throw new InvalidOperationException($"The key file '{file}' in {KeysPathKey} is not encrypted with the key-ring certificate (K-101).");
            }
        }
        else if (!relaxed)
        {
            // Without a persistent, shared key ring every encrypted unit number becomes unreadable after a restart or on
            // another instance (T-60).
            throw new InvalidOperationException($"{KeysPathKey} must point to persistent storage shared by every Core.Api instance.");
        }

        if (configuration[CertificatePathKey] is { Length: > 0 } certificatePath)
        {
            var password = configuration[CertificatePasswordKey];
            var current = Load(certificatePath, password, "current");
            dataProtection.ProtectKeysWithCertificate(current);
            var previous = (configuration[PreviousCertificatePathsKey] ?? string.Empty)
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(path => Load(path, password, "previous"));
            dataProtection.UnprotectKeysWithAnyCertificate([current, .. previous]);
        }
        else if (!relaxed)
        {
            throw new InvalidOperationException($"{CertificatePathKey} must name the certificate that encrypts the unit-number key ring (K-101).");
        }
    }

    /// <summary>The first key without an encrypted secret. Every XML file counts, whatever its name: Data Protection reads them all.</summary>
    private static string? Unencrypted(string keysPath)
    {
        foreach (var path in Directory.Exists(keysPath) ? Directory.EnumerateFiles(keysPath, "*.xml") : [])
        {
            var xml = File.ReadAllText(path);
            if (xml.Contains("<masterKey", StringComparison.Ordinal)
                || (xml.Contains("<descriptor", StringComparison.Ordinal) && !xml.Contains("<encryptedSecret", StringComparison.Ordinal)))
            {
                return Path.GetFileName(path);
            }
        }

        return null;
    }

    private static X509Certificate2 Load(string path, string? password, string role)
    {
        X509Certificate2 certificate;
        try
        {
            certificate = X509CertificateLoader.LoadPkcs12FromFile(path, password, X509KeyStorageFlags.EphemeralKeySet);
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or IOException or UnauthorizedAccessException)
        {
            // The path and the reason only; never the password.
            throw new InvalidOperationException($"The {role} key-ring certificate could not be loaded from '{path}': {ex.GetType().Name}.", ex);
        }

        if (!certificate.HasPrivateKey || certificate.GetRSAPrivateKey() is null)
        {
            certificate.Dispose();
            throw new InvalidOperationException($"The {role} key-ring certificate at '{path}' needs an RSA private key.");
        }

        return certificate;
    }
}
