using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace ShweEain.Testing;

/// <summary>
/// Access tokens shaped like Keycloak's, signed with a key generated per test run, for tests that need a signed-in
/// caller without a Keycloak server. <see cref="UseTestKeys"/> makes the JWT handler trust only that key and issuer.
/// Linked into each test project that needs it (shared source, not a library).
/// </summary>
public static class TestTokens
{
    public const string Issuer = "https://keycloak.test/realms/shweeain";
    public const string Audience = "shweeain-api";

    private static readonly RsaSecurityKey Key = new(RSA.Create(2048)) { KeyId = "test-" + Guid.NewGuid().ToString("N")[..8] };

    /// <summary>Configuration for <c>AddShweEainAuthentication</c>; the authority is never contacted (see <see cref="UseTestKeys"/>).</summary>
    public static IReadOnlyDictionary<string, string?> Settings { get; } = new Dictionary<string, string?>
    {
        ["Auth:Authority"] = Issuer,
        ["Auth:Audience"] = Audience,
        ["Auth:RequireHttpsMetadata"] = "true",
    };

    public static void UseTestKeys(IServiceCollection services)
    {
        var configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
        configuration.SigningKeys.Add(Key);
        services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            options.Configuration = configuration;
            options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
        });
    }

    public static string Create(
        Guid subject,
        IReadOnlyList<string>? roles = null,
        string tokenType = "Bearer",
        string audience = Audience,
        string issuer = Issuer,
        DateTime? expires = null,
        bool emailVerified = true,
        IReadOnlyDictionary<string, object>? extraClaims = null,
        SecurityKey? signingKey = null)
    {
        var claims = new Dictionary<string, object>
        {
            ["sub"] = subject.ToString(),
            ["typ"] = tokenType,
            ["email_verified"] = emailVerified,
            ["auth_time"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ["realm_access"] = new Dictionary<string, object> { ["roles"] = roles ?? ["user"] },
        };
        foreach (var (name, value) in extraClaims ?? new Dictionary<string, object>())
        {
            claims[name] = value;
        }

        var expiry = expires ?? DateTime.UtcNow.AddMinutes(5);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = expiry.AddMinutes(-10),
            NotBefore = expiry.AddMinutes(-10),
            Expires = expiry,
            Claims = claims,
            SigningCredentials = new SigningCredentials(signingKey ?? Key, SecurityAlgorithms.RsaSha256),
        });
    }

    /// <summary>
    /// A token issued to the admin portal's client after multi-factor sign-in (Phase 20, ADR-0018): only such tokens carry
    /// administrative roles. <paramref name="acr"/> other than "mfa" models a sign-in without the second factor.
    /// </summary>
    public static string Admin(Guid subject, IReadOnlyList<string>? roles = null, string acr = "mfa", string clientId = "shweeain-admin", bool emailVerified = true) =>
        Create(subject, roles ?? ["moderator"], emailVerified: emailVerified, extraClaims: new Dictionary<string, object> { ["azp"] = clientId, ["acr"] = acr });

    /// <summary>A key the tests' JWT handler does not trust.</summary>
    public static SecurityKey ForeignKey() => new RsaSecurityKey(RSA.Create(2048)) { KeyId = "foreign" };
}
