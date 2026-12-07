using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TavoSoft.App.Common.Options;
using TavoSoft.App.Data.Interceptors;

namespace TavoSoft.App.Data;

public static class DataExtensions
{
    public static IServiceCollection AddAppData(this IServiceCollection services)
    {
        services.AddScoped<AuditableEntitySaveChangesInterceptor>();
        services.AddScoped<TransactionRunner>();

        services.AddDbContext<AppDbContext>((serviceProvider, options) =>
        {
            DatabaseOptions dbOptions = serviceProvider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
            AuditableEntitySaveChangesInterceptor auditInterceptor =
                serviceProvider.GetRequiredService<AuditableEntitySaveChangesInterceptor>();

            options
                .UseNpgsql(dbOptions.ConnectionString, npgsql =>
                {
                    if (dbOptions.MaxRetryCount > 0)
                    {
                        npgsql.EnableRetryOnFailure(dbOptions.MaxRetryCount);
                    }

                    npgsql.CommandTimeout(dbOptions.CommandTimeoutSeconds);
                })
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(auditInterceptor);
        });

        return services;
    }

    public static async Task ApplyAutoMigrationsIfEnabledAsync(this WebApplication app)
    {
        DatabaseOptions dbOptions = app.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        if (!dbOptions.AutoMigrate)
        {
            return;
        }

        if (!app.Environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "Database:AutoMigrate cannot be enabled outside Development. Run migrations explicitly.");
        }

        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
    }
}
