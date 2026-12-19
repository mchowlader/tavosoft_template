using System.Globalization;
using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.WebEncoders;
using TavoSoft.App.Common.Errors;
using TavoSoft.App.Common.Health;
using TavoSoft.App.Common.Integrations;
using TavoSoft.App.Common.Jobs;
using TavoSoft.App.Common.Logging;
using TavoSoft.App.Common.Notifications;
using TavoSoft.App.Common.Options;
using TavoSoft.App.Common.Request;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Storage;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Common.Ui;
using TavoSoft.App.Data;
using TavoSoft.App.Resources;

namespace TavoSoft.App.Common;

public static class PlatformExtensions
{
    private static readonly string[] SupportedCultures = ["en", "bn"];

    public static IServiceCollection AddAppPlatform(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<Options.DataProtectionOptions>()
            .Bind(configuration.GetSection(Options.DataProtectionOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddAppEmail(configuration, environment);
        services.AddAppIntegrationsAndSms(configuration, environment);

        services.AddOptions<ProxyOptions>()
            .Bind(configuration.GetSection(ProxyOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<RateLimitingOptions>()
            .Bind(configuration.GetSection(RateLimitingOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<StorageOptions>()
            .Bind(configuration.GetSection(StorageOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<AuthOptions>()
            .Bind(configuration.GetSection(AuthOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<MaintenanceOptions>()
            .Bind(configuration.GetSection(MaintenanceOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<IFileStorage, LocalFileStorage>();

        Options.DataProtectionOptions dpOptions = configuration.GetSection(Options.DataProtectionOptions.SectionName).Get<Options.DataProtectionOptions>()
            ?? new Options.DataProtectionOptions();
        IDataProtectionBuilder dpBuilder = services.AddDataProtection()
            .SetApplicationName(dpOptions.ApplicationName);
        if (!string.IsNullOrWhiteSpace(dpOptions.KeysPath))
        {
            dpBuilder.PersistKeysToFileSystem(new DirectoryInfo(dpOptions.KeysPath));
        }
        else if (environment.IsEnvironment("Testing"))
        {
            dpBuilder.UseEphemeralDataProtectionProvider();
            services.Configure<KeyManagementOptions>(options =>
            {
                options.XmlRepository = new InMemoryXmlRepository();
            });
        }

        services.Configure<HostFilteringOptions>(options =>
        {
            options.AllowEmptyHosts = false;
        });

        services.AddHsts(options =>
        {
            options.MaxAge = TimeSpan.FromDays(365);
        });

        services.AddHttpContextAccessor();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<IRequestContext, HttpRequestContext>();

        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();

        services.AddAppForwardedHeaders();
        services.AddAppRateLimiting();
        services.AddAppData();

        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("postgresql", tags: ["ready"]);

        services.AddAppIdentityAndRbac(environment);

        services.AddResponseCompression(options =>
        {
            // Restrict HTTPS compression to static/non-secret asset types to avoid BREACH side-channel on CSRF-bearing HTML.
            options.EnableForHttps = true;
            options.MimeTypes = ["text/css", "application/javascript", "text/javascript", "image/svg+xml"];
            options.Providers.Add<BrotliCompressionProvider>();
            options.Providers.Add<GzipCompressionProvider>();
        });

        services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
        services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);

        services.AddSingleton<MenuRegistry>();

        services.AddLocalization();

        services.Configure<WebEncoderOptions>(options =>
        {
            options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.BasicLatin, UnicodeRanges.Bengali);
        });

        services.Configure<RequestLocalizationOptions>(options =>
        {
            options.DefaultRequestCulture = new RequestCulture(culture: "en", uiCulture: "en");
            options.SupportedCultures = [new CultureInfo("en")];
            options.SupportedUICultures = SupportedCultures.Select(c => new CultureInfo(c)).ToList();
            options.RequestCultureProviders =
            [
                new CookieRequestCultureProvider(),
                new QueryStringRequestCultureProvider()
            ];
        });

        services.AddControllersWithViews(options =>
        {
            options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
        })
        .AddViewLocalization()
        .AddDataAnnotationsLocalization(options =>
        {
            options.DataAnnotationLocalizerProvider = (_, factory) => factory.Create(typeof(SharedResource));
        });

        services.Configure<RazorViewEngineOptions>(options =>
        {
            options.ViewLocationFormats.Add("/Common/Ui/{0}.cshtml");
        });

        return services;
    }

    private static void AddAppEmail(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddOptions<EmailOptions>()
            .Bind(configuration.GetSection(EmailOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddScoped<IPublicUrlBuilder, PublicUrlBuilder>();
        services.AddScoped<IEmailOutbox, EmailOutboxService>();
        services.AddScoped<MaintenanceCleanupService>();
        services.AddHostedService<PlatformMaintenanceWorker>();

        EmailOptions email = configuration.GetSection(EmailOptions.SectionName).Get<EmailOptions>() ?? new EmailOptions();
        if (!email.IsSmtpConfigured)
        {
            services.AddScoped<IEmailSender, ConsoleEmailSender>();
            return;
        }

        if (string.IsNullOrWhiteSpace(email.FromAddress))
        {
            throw new InvalidOperationException("Email:FromAddress is required when Email:Host is configured.");
        }

        if (string.IsNullOrWhiteSpace(email.PublicBaseUrl)
            && !environment.IsDevelopment()
            && !environment.IsEnvironment("Testing"))
        {
            throw new InvalidOperationException("Email:PublicBaseUrl is required outside Development when Email:Host is configured.");
        }

        services.AddScoped<IEmailSender, SmtpEmailSender>();
    }

    private static void AddAppIntegrationsAndSms(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddSingleton<IThirdPartyApiLogger, ThirdPartyApiLogger>();

        services.AddOptions<SmsOptions>()
            .Bind(configuration.GetSection(SmsOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        SmsOptions sms = configuration.GetSection(SmsOptions.SectionName).Get<SmsOptions>() ?? new SmsOptions();
        if (string.Equals(sms.Provider, SmsNetBdProvider.Name, StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrWhiteSpace(sms.ApiKey)
            && !environment.IsDevelopment()
            && !environment.IsEnvironment("Testing"))
        {
            throw new InvalidOperationException("Sms:ApiKey is required outside Development when Sms:Provider is 'SmsNetBd'.");
        }

        services.AddSmsProvider<DatabaseSmsProvider>();
        services.AddSmsProvider<SmsNetBdProvider>(
            SmsNetBdProvider.HttpClientName,
            (sp, client) =>
            {
                SmsOptions opts = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<SmsOptions>>().Value;
                client.Timeout = TimeSpan.FromSeconds(Math.Clamp(opts.TimeoutSeconds, 2, 120));
            });

        services.AddScoped<ISmsGateway, SmsDispatcher>();
        services.AddScoped<ISmsSender>(sp => sp.GetRequiredService<ISmsGateway>());
    }

    public static WebApplication UseAppPlatform(this WebApplication app)
    {
        EnsureProductionConfiguration(app);

        // ForwardedHeaders MUST be first so all downstream security, rate limiting, and logging see the validated client IP.
        app.UseForwardedHeaders();
        app.UseAppSecurityHeaders();
        app.UseAppRequestLogging();
        app.UseExceptionHandler();

        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
            app.UseHttpsRedirection();
        }

        app.UseResponseCompression();

        // Serve runtime-uploaded public assets (/uploads/*) from the app-scoped external storage folder
        // before routing/rate-limiting so they never consume API/page rate-limit buckets.
        IFileStorage fileStorage = app.Services.GetRequiredService<IFileStorage>();
        fileStorage.EnsureDirectoriesExist();
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(fileStorage.PublicRootPath),
            RequestPath = "/uploads",
            OnPrepareResponse = ctx =>
            {
                ctx.Context.Response.Headers.XContentTypeOptions = "nosniff";
                ctx.Context.Response.Headers.CacheControl = "public, max-age=604800, immutable";
            }
        });

        app.UseRouting();
        app.UseRequestLocalization();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();

        app.MapStaticAssets()
            .AllowAnonymous()
            .DisableRateLimiting()
            .WithMetadata(new AllowAnonymousJustificationAttribute("Public static assets (CSS, JS, images)."));

        app.MapAppHealthEndpoints();
        app.MapControllers();

        return app;
    }

    private static void EnsureProductionConfiguration(WebApplication app)
    {
        if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"))
        {
            return;
        }

        string? allowedHosts = app.Configuration["AllowedHosts"];
        string[] parsed = string.IsNullOrWhiteSpace(allowedHosts)
            ? []
            : allowedHosts.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (parsed.Length == 0 || parsed.Any(h => h == "*"))
        {
            throw new InvalidOperationException(
                "AllowedHosts must be explicitly configured without wildcards ('*') outside Development/Testing.");
        }

        string? keysPath = app.Configuration[$"{Options.DataProtectionOptions.SectionName}:{nameof(Options.DataProtectionOptions.KeysPath)}"];
        if (string.IsNullOrWhiteSpace(keysPath))
        {
            throw new InvalidOperationException(
                "DataProtection:KeysPath must be explicitly configured outside Development/Testing.");
        }
    }
}
