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
builder.Services.AddIdentityAndAdminFeatures();
builder.Services.AddReferenceCatalogFeatures();
builder.Services.AddPublicSiteFeatures();

WebApplication app = builder.Build();

await app.ApplyAutoMigrationsIfEnabledAsync();
await app.SyncPermissionsAtStartupAsync();

app.UseAppPlatform();
app.UseCoreAdminMenuRegistry();
app.UseReferenceCatalogMenuRegistry();
app.UsePublicSiteMenuRegistry();

await app.RunAsync();
