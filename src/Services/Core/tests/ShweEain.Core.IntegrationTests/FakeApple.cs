using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// Stands in for <c>appleid.apple.com</c>, whose addresses are fixed in the add-on: a proxy that answers Keycloak's
/// calls itself, with a certificate only the test container trusts. It checks what Apple checks: the client secret
/// signed with the team's key, the code, and the return address.
/// </summary>
public sealed class FakeApple : IAsyncDisposable
{
    public const string Host = "appleid.apple.com";
    public const string ServicesId = "com.example.signin";
    public const string TeamId = "TEAM123456";
    public const string KeyId = "KEYID12345";

    private readonly TcpListener _listener = new(IPAddress.Any, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly ECDsa _teamKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly RSA _signing = RSA.Create(2048);
    private readonly RSA _foreign = RSA.Create(2048);
    private readonly X509Certificate2 _certificate;
    private readonly ConcurrentDictionary<string, (string IdToken, string RedirectUri)> _codes = new();
    private readonly ConcurrentDictionary<string, string> _refreshTokens = new();
    private readonly Task _serving;

    public FakeApple()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=" + Host, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(Host);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        CertificatePem = created.ExportCertificatePem();
        _certificate = X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12), null);
        _listener.Start();
        _serving = ServeAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public string CertificatePem { get; }

    /// <summary>The team's key as it stands in <c>.env</c>: the text of the .p8 file in one line.</summary>
    public string PrivateKey => Convert.ToBase64String(_teamKey.ExportPkcs8PrivateKey());

    /// <summary>The sign-ins that were ended, by the person's number at Apple.</summary>
    public ConcurrentQueue<string> Ended { get; } = new();

    /// <summary>What Apple answers to the wish to end a sign-in: 200, or a status that stands for a fault.</summary>
    public int EndingStatus { get; set; } = 200;

    /// <summary>Why the last call was refused, if it was.</summary>
    public string? Refusal { get; private set; }

    /// <summary>The person agreed at Apple: the code Apple sends back with the browser.</summary>
    public string Agree(string subject, string email, string? nonce, string redirectUri, bool foreignKey = false)
    {
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
        _codes[code] = (IdToken(subject, email, nonce, foreignKey), redirectUri);
        return code;
    }

    /// <summary>What Apple says about a person to the app or website named by <paramref name="audience"/>.</summary>
    public string IdToken(string subject, string email, string? nonce, bool foreignKey = false, string audience = ServicesId)
    {
        var claims = new Dictionary<string, object>
        {
            ["sub"] = subject,
            ["email"] = email,
            ["email_verified"] = true,
            ["is_private_email"] = email.EndsWith("@privaterelay.appleid.com", StringComparison.Ordinal),
        };
        if (nonce is not null)
        {
            claims["nonce"] = nonce;
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "https://" + Host,
            Audience = audience,
            IssuedAt = DateTime.UtcNow,
            Expires = DateTime.UtcNow.AddMinutes(5),
            Claims = claims,
            SigningCredentials = new SigningCredentials(new RsaSecurityKey(foreignKey ? _foreign : _signing) { KeyId = "apple-1" }, SecurityAlgorithms.RsaSha256),
        });
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        await _serving;
        _certificate.Dispose();
        _teamKey.Dispose();
        _signing.Dispose();
        _foreign.Dispose();
        _stop.Dispose();
    }

    private async Task ServeAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                _ = AnswerAsync(client);
            }
            catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }
        }
    }

    private async Task AnswerAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var plain = client.GetStream();
                var connect = await HeadersAsync(plain);
                if (!connect.StartsWith($"CONNECT {Host}:443 ", StringComparison.Ordinal))
                {
                    return;
                }

                await plain.WriteAsync("HTTP/1.1 200 OK\r\n\r\n"u8.ToArray());
                await using var secure = new SslStream(plain);
                await secure.AuthenticateAsServerAsync(_certificate);
                var headers = await HeadersAsync(secure);
                var length = headers.Split("\r\n").Select(h => h.Split(':', 2)).Where(h => h[0].Equals("Content-Length", StringComparison.OrdinalIgnoreCase)).Select(h => int.Parse(h[1], System.Globalization.CultureInfo.InvariantCulture)).FirstOrDefault();
                var body = new byte[length];
                await secure.ReadExactlyAsync(body);
                var (status, answer) = await RouteAsync(headers, Encoding.UTF8.GetString(body));
                var bytes = JsonSerializer.SerializeToUtf8Bytes(answer);
                await secure.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status} X\r\nContent-Type: application/json\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n"));
                await secure.WriteAsync(bytes);
                await secure.ShutdownAsync();
            }
            catch (Exception e) when (e is IOException or System.Security.Authentication.AuthenticationException)
            {
                Refusal = e.Message;
            }
        }
    }

    private static async Task<string> HeadersAsync(Stream stream)
    {
        var text = new StringBuilder();
        var one = new byte[1];
        while (!text.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            await stream.ReadExactlyAsync(one);
            text.Append((char)one[0]);
        }

        return text.ToString();
    }

    private async Task<(int Status, object Answer)> RouteAsync(string headers, string body)
    {
        if (headers.StartsWith("GET /auth/keys ", StringComparison.Ordinal))
        {
            var p = _signing.ExportParameters(false);
            return (200, new { keys = new[] { new { kty = "RSA", kid = "apple-1", use = "sig", alg = "RS256", n = Base64UrlEncoder.Encode(p.Modulus), e = Base64UrlEncoder.Encode(p.Exponent) } } });
        }

        var ending = headers.StartsWith("POST /auth/revoke ", StringComparison.Ordinal);
        Refusal = ending || headers.StartsWith("POST /auth/token ", StringComparison.Ordinal) ? null : "unknown address";
        var form = body.Split('&').Select(f => f.Split('=', 2)).ToDictionary(f => f[0], f => WebUtility.UrlDecode(f[1]));
        var secret = await new JsonWebTokenHandler().ValidateTokenAsync(form.GetValueOrDefault("client_secret"), new TokenValidationParameters
        {
            ValidIssuer = TeamId,
            ValidAudience = "https://" + Host,
            ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
            IssuerSigningKey = new ECDsaSecurityKey(_teamKey) { KeyId = KeyId },
        });
        if (!secret.IsValid || ((JsonWebToken)secret.SecurityToken).Subject != ServicesId || ((JsonWebToken)secret.SecurityToken).Kid != KeyId || form["client_id"] != ServicesId)
        {
            Refusal ??= "client secret: " + secret.Exception?.Message;
        }
        else if (ending)
        {
            if (EndingStatus != 200)
            {
                return (EndingStatus, new { error = "synthetic" });
            }

            if (form["token_type_hint"] == "refresh_token" && _refreshTokens.TryGetValue(form["token"], out var subject))
            {
                Ended.Enqueue(subject);
                return (200, new { });
            }

            Refusal = "token";
        }
        else if (!_codes.TryRemove(form["code"], out var agreed) || agreed.RedirectUri != form["redirect_uri"])
        {
            Refusal ??= "code or return address";
        }
        else if (Refusal is null)
        {
            var refresh = "r." + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            _refreshTokens[refresh] = new JsonWebToken(agreed.IdToken).Subject;
            return (200, new { access_token = "synthetic", token_type = "Bearer", expires_in = 3600, refresh_token = refresh, id_token = agreed.IdToken });
        }

        return (400, new { error = "invalid_client" });
    }
}
