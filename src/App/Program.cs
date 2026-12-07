using TavoSoft.App.Common;
using TavoSoft.App.Common.Logging;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Data;
using TavoSoft.App.Features;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = 10 * 1024 * 1024; // 10 MB hard ceiling
});

builder.AddAppSerilog();
builder.Services.AddAppPlatform(builder.Configuration, builder.Environment);
builder.Services.AddPhase2Features();
builder.Services.AddPhase3Features();
builder.Services.AddPhase4Features();

WebApplication app = builder.Build();

await app.ApplyAutoMigrationsIfEnabledAsync();
await app.SyncPermissionsAtStartupAsync();

app.UseAppPlatform();
app.UsePhase3MenuRegistry();
app.UsePhase4MenuRegistry();

await app.RunAsync();
