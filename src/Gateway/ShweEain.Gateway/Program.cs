using ShweEain.BuildingBlocks.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("shweeain-gateway");
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

app.UseServiceDefaults();
app.MapReverseProxy();

await app.RunAsync().ConfigureAwait(false);
