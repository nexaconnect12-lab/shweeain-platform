using System.IO.Compression;
using Microsoft.AspNetCore.ResponseCompression;
using ShweEain.BuildingBlocks.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("shweeain-gateway");

// JSON answers only: a page of 20 ads shrinks to about a fifth, which counts on mobile data. Photos and the data export
// are compressed already. EnableForHttps is safe here (BREACH needs a victim's browser to send its credentials with
// requests an attacker's page makes): the API takes bearer tokens, never cookies.
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.MimeTypes = ["application/json", "application/problem+json"];
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
});
builder.Services.Configure<BrotliCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

app.UseServiceDefaults();
app.UseResponseCompression();
app.MapReverseProxy();

await app.RunAsync().ConfigureAwait(false);
