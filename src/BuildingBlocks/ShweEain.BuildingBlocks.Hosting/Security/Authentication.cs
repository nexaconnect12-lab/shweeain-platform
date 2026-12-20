using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ShweEain.BuildingBlocks.Hosting.Security;

/// <summary>Access-token validation settings (configuration section <c>Auth</c>, SECURITY_ARCHITECTURE.md §1).</summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    /// <summary>The Keycloak realm URL, for example <c>http://localhost:58080/realms/shweeain</c>. Issuer and keys come from its metadata.</summary>
    [Required, Url] public string Authority { get; set; } = string.Empty;

    /// <summary>Audience the realm adds to access tokens for the APIs (audience mapper on each client).</summary>
    [Required, RegularExpression("^[a-z][a-z0-9-]{2,60}$")] public string Audience { get; set; } = "shweeain-api";

    /// <summary>Only a local development realm may be reached over plain http.</summary>
    public bool RequireHttpsMetadata { get; set; } = true;

    [Range(0, 120)] public int ClockSkewSeconds { get; set; } = 30;
}

/// <summary>Permissions checked by the APIs (SECURITY_ARCHITECTURE.md §2). Roles grant permissions; endpoints ask for permissions.</summary>
public static class Permissions
{
    /// <summary>Read and change one's own profile, settings and blocks; request deletion of one's own account.</summary>
    public const string ProfileManage = "profile.manage";

    /// <summary>Create, save and publish one's own listing drafts and upload photos (Phase 13).</summary>
    public const string ListingManage = "listing.manage";

    /// <summary>See listings held for review and approve or reject them (Phase 13 minimal API; the portal is Phase 20).</summary>
    public const string ListingModerate = "listing.moderate";

    /// <summary>Post one's own Room Wanted and roommate ads, and browse and match those of others (Phase 15; signed-in only).</summary>
    public const string WantedUse = "wanted.use";

    /// <summary>See Wanted ads held for review and approve or reject them (Phase 15).</summary>
    public const string WantedModerate = "wanted.moderate";

    /// <summary>Save rooms and searches, get alerts, and read and manage one's own notifications and devices (Phase 16).</summary>
    public const string AlertsUse = "alerts.use";

    /// <summary>Chat about listings and room requests, report conversations and reveal consented contacts (Phase 17).</summary>
    public const string MessagingUse = "messaging.use";

    /// <summary>Realm roles and what they grant. Roles not listed grant nothing; administrative permissions arrive with their phases.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> ByRole = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
    {
        ["user"] = new HashSet<string>(StringComparer.Ordinal) { ProfileManage, ListingManage, WantedUse, AlertsUse, MessagingUse },
        ["moderator"] = new HashSet<string>(StringComparer.Ordinal) { ListingModerate, WantedModerate },
    };

    public static readonly IReadOnlySet<string> All = ByRole.Values.SelectMany(p => p).ToHashSet(StringComparer.Ordinal);

    public static bool Has(ClaimsPrincipal user, string permission)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.Identity?.IsAuthenticated == true
            && user.FindAll(KeycloakClaims.Role).Any(r => ByRole.TryGetValue(r.Value, out var granted) && granted.Contains(permission));
    }

    /// <summary>The authorization policy name for a permission.</summary>
    public static string Policy(string permission) => "permission:" + permission;
}

/// <summary>Claim names in Keycloak access tokens and the role claim this service derives from them.</summary>
public static class KeycloakClaims
{
    public const string Subject = "sub";
    public const string EmailVerified = "email_verified";
    public const string TokenType = "typ";
    public const string RealmAccess = "realm_access";

    /// <summary>Added on validation, one per realm role in <c>realm_access.roles</c>.</summary>
    public const string Role = "shweeain_role";

    /// <summary>Keycloak sets <c>typ</c> to <c>Bearer</c> on access tokens (<c>ID</c> on ID tokens, <c>Refresh</c> on refresh tokens).</summary>
    public const string AccessTokenType = "Bearer";

    /// <summary>Realm roles from the <c>realm_access</c> claim; anything that is not the expected shape yields none.</summary>
    public static IReadOnlyList<string> RealmRoles(string? realmAccessJson)
    {
        if (string.IsNullOrEmpty(realmAccessJson))
        {
            return [];
        }

        try
        {
            using var doc = JsonDocument.Parse(realmAccessJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("roles", out var roles) || roles.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            return [.. roles.EnumerateArray().Where(r => r.ValueKind == JsonValueKind.String).Select(r => r.GetString()!).Where(r => r.Length is > 0 and <= 100).Distinct(StringComparer.Ordinal)];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}

/// <summary>The caller of the current request. <see cref="Id"/> is the Keycloak <c>sub</c>; null for anonymous calls.</summary>
public interface ICurrentUser
{
    Guid? Id { get; }

    bool EmailVerified { get; }

    bool Has(string permission);
}

internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? User => accessor.HttpContext?.User is { Identity.IsAuthenticated: true } user ? user : null;

    public Guid? Id => User?.FindFirst(KeycloakClaims.Subject)?.Value is { } sub && Guid.TryParse(sub, out var id) && id != Guid.Empty ? id : null;

    public bool EmailVerified => string.Equals(User?.FindFirst(KeycloakClaims.EmailVerified)?.Value, "true", StringComparison.OrdinalIgnoreCase);

    public bool Has(string permission) => User is { } user && Permissions.Has(user, permission);
}

public static class AuthenticationExtensions
{
    /// <summary>
    /// Validates Keycloak access tokens (signature, issuer, audience, lifetime, <c>typ = Bearer</c>, a UUID <c>sub</c>)
    /// and registers one policy per permission plus <see cref="ICurrentUser"/>. Anonymous requests stay allowed unless
    /// an endpoint requires a policy. Claims are not renamed (<c>MapInboundClaims = false</c>).
    /// </summary>
    public static WebApplicationBuilder AddShweEainAuthentication(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var development = builder.Environment.IsDevelopment();
        builder.Services.AddOptions<AuthOptions>()
            .Bind(builder.Configuration.GetSection(AuthOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(o => o.RequireHttpsMetadata || development, "Auth:RequireHttpsMetadata may be false only in Development (signing keys would be fetched unencrypted).")
            .ValidateOnStart();

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthOptions>>((jwt, auth) =>
            {
                var settings = auth.Value;
                jwt.Authority = settings.Authority;
                jwt.Audience = settings.Audience;
                jwt.RequireHttpsMetadata = settings.RequireHttpsMetadata;
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters.NameClaimType = KeycloakClaims.Subject;
                jwt.TokenValidationParameters.RoleClaimType = KeycloakClaims.Role;
                jwt.TokenValidationParameters.ValidateAudience = true;
                jwt.TokenValidationParameters.ValidAudience = settings.Audience;
                jwt.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(settings.ClockSkewSeconds);
                jwt.TokenValidationParameters.RequireExpirationTime = true;
                jwt.TokenValidationParameters.RequireSignedTokens = true;
                // Keycloak signs access tokens with the realm's RS256 key; nothing else is accepted (defence in depth).
                jwt.TokenValidationParameters.ValidAlgorithms = [SecurityAlgorithms.RsaSha256];
                jwt.Events = new JwtBearerEvents { OnTokenValidated = OnTokenValidated };
            });

        builder.Services.AddAuthorizationBuilder().AddPermissionPolicies();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
        return builder;
    }

    /// <summary>Adds authentication and authorization to the pipeline, after the service defaults.</summary>
    public static WebApplication UseShweEainAuthentication(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseAuthentication();
        app.UseAuthorization();
        return app;
    }

    private static AuthorizationBuilder AddPermissionPolicies(this AuthorizationBuilder authorization)
    {
        foreach (var permission in Permissions.All)
        {
            authorization.AddPolicy(Permissions.Policy(permission), policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(ctx => Permissions.Has(ctx.User, permission)));
        }

        return authorization;
    }

    internal static Task OnTokenValidated(TokenValidatedContext context)
    {
        var principal = context.Principal;
        if (principal?.Identity is not ClaimsIdentity identity)
        {
            context.Fail("No identity.");
            return Task.CompletedTask;
        }

        // Only access tokens: an ID token or refresh token of the same realm must not work as a bearer token.
        if (!string.Equals(identity.FindFirst(KeycloakClaims.TokenType)?.Value, KeycloakClaims.AccessTokenType, StringComparison.Ordinal))
        {
            context.Fail("Not an access token.");
            return Task.CompletedTask;
        }

        if (!Guid.TryParse(identity.FindFirst(KeycloakClaims.Subject)?.Value, out var subject) || subject == Guid.Empty)
        {
            context.Fail("The subject is not a user ID.");
            return Task.CompletedTask;
        }

        // A role claim sent directly in the token is never trusted; roles come only from realm_access.
        foreach (var claim in identity.FindAll(KeycloakClaims.Role).ToList())
        {
            identity.RemoveClaim(claim);
        }

        foreach (var role in KeycloakClaims.RealmRoles(identity.FindFirst(KeycloakClaims.RealmAccess)?.Value))
        {
            identity.AddClaim(new Claim(KeycloakClaims.Role, role));
        }

        return Task.CompletedTask;
    }
}

/// <summary>Endpoint conventions for permission checks.</summary>
public static class PermissionEndpointExtensions
{
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.RequireAuthorization(Permissions.Policy(permission));
    }
}
