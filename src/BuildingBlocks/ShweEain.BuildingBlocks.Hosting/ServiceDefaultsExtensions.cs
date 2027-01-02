using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace ShweEain.BuildingBlocks.Hosting;

public static class HealthCheckTags
{
    /// <summary>Checks with this tag decide readiness (<c>/health/ready</c>): databases, broker, cache.</summary>
    public const string Ready = "ready";
}

/// <summary>
/// Defaults shared by every ShweEain HTTP host: Problem Details errors, correlation IDs,
/// liveness and readiness endpoints, and OpenTelemetry traces, metrics and logs.
/// </summary>
public static class ServiceDefaultsExtensions
{
    public const string LivePath = "/health/live";
    public const string ReadyPath = "/health/ready";

    /// <summary>Networks (CIDR) whose reverse proxy may name the client address. Empty: only the connection counts.</summary>
    public const string TrustedNetworksKey = "Proxy:TrustedNetworks";

    public static WebApplicationBuilder AddServiceDefaults(this WebApplicationBuilder builder, string serviceName)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        var problemTypeBase = ProblemTypeBase(builder.Configuration["Problems:TypeBaseUri"]);
        builder.Services.AddProblemDetails(options =>
            options.CustomizeProblemDetails = ctx =>
            {
                var correlationId = CorrelationId.Get(ctx.HttpContext);
                if (correlationId is not null)
                {
                    ctx.ProblemDetails.Extensions["correlationId"] = correlationId;
                }

                // A stable error code ("location.postal_code_invalid") gets a type URI under the configured base
                // (API_DESIGN.md §4); the domain comes from configuration (D-03), never from code.
                if (problemTypeBase is not null && ctx.ProblemDetails.Extensions.TryGetValue("code", out var code) && code is string text)
                {
                    ctx.ProblemDetails.Type = problemTypeBase + text.Replace('.', '-').Replace('_', '-');
                }
            });

        builder.AddTrustedProxies();
        builder.Services.AddHealthChecks();
        builder.AddObservability(serviceName);
        return builder;
    }

    /// <summary>
    /// Rate limits and view counts go by client address. Behind a proxy that is the proxy's own address, one for everybody,
    /// unless its X-Forwarded-For is believed. Each hop replaces the header, so only the last entry is read.
    /// </summary>
    private static void AddTrustedProxies(this WebApplicationBuilder builder)
    {
        var networks = (builder.Configuration.GetSection(TrustedNetworksKey).Get<string[]>() ?? [])
            .Select(text => System.Net.IPNetwork.TryParse(text, out var network) && network.PrefixLength > 0
                ? network
                : throw new InvalidOperationException($"{TrustedNetworksKey} holds '{text}', which is not a network such as 172.30.0.0/24."))
            .ToList();
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = networks.Count == 0 ? ForwardedHeaders.None : ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            networks.ForEach(options.KnownIPNetworks.Add);
        });
    }

    private static string? ProblemTypeBase(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return null;
        }

        if (!Uri.TryCreate(configured, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || !configured.EndsWith('/'))
        {
            throw new InvalidOperationException("Problems:TypeBaseUri must be an absolute https URI ending with '/'.");
        }

        return configured;
    }

    public static WebApplication UseServiceDefaults(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseForwardedHeaders();
        app.UseMiddleware<CorrelationIdMiddleware>();
        // Set at the last moment, so that errors have it too and a proxied answer has it once.
        app.Use((context, next) =>
        {
            context.Response.OnStarting(static state =>
            {
                ((HttpResponse)state).Headers.XContentTypeOptions = "nosniff";
                return Task.CompletedTask;
            }, context.Response);
            return next(context);
        });
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        // Liveness: the process is running. No dependency checks, so a database outage does not restart the service.
        app.MapHealthChecks(LivePath, new HealthCheckOptions
        {
            Predicate = _ => false,
            ResponseWriter = HealthResponseWriter.WriteAsync,
        });

        // Readiness: every check tagged "ready" must pass before traffic is sent here.
        app.MapHealthChecks(ReadyPath, new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains(HealthCheckTags.Ready),
            ResponseWriter = HealthResponseWriter.WriteAsync,
        });

        return app;
    }

    private static void AddObservability(this WebApplicationBuilder builder, string serviceName)
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        var otel = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing => tracing
                .AddSource("ShweEain.*")
                .AddAspNetCoreInstrumentation(options =>
                    options.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
                .AddHttpClientInstrumentation())
            .WithMetrics(metrics => metrics
                .AddMeter("ShweEain.*")
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation());

        // Export only when a collector is configured (standard OTEL_EXPORTER_OTLP_ENDPOINT variable).
        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            otel.UseOtlpExporter();
        }
    }
}
