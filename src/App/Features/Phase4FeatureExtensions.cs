using TavoSoft.App.Common.Ui;
using TavoSoft.App.Features.Categories;
using TavoSoft.App.Features.Settings;

namespace TavoSoft.App.Features;

public static class Phase4FeatureExtensions
{
    public static IServiceCollection AddPhase4Features(this IServiceCollection services)
    {
        services.AddScoped<ListCategoriesHandler>();
        services.AddScoped<GetCategoryHandler>();
        services.AddScoped<CreateCategoryHandler>();
        services.AddScoped<UpdateCategoryHandler>();
        services.AddScoped<DeleteCategoryHandler>();

        services.AddScoped<GetSiteSettingsHandler>();
        services.AddScoped<UpdateSiteSettingsHandler>();

        return services;
    }

    public static WebApplication UsePhase4MenuRegistry(this WebApplication app)
    {
        MenuRegistry menu = app.Services.GetRequiredService<MenuRegistry>();

        menu.Register(new AdminNavItem(
            Title: "Categories",
            Href: "/admin/categories",
            Icon: "folder",
            RequiredPermission: CategoriesPermissions.View,
            Order: 15,
            ShowInMobileBottomNav: true));

        menu.Register(new AdminNavItem(
            Title: "Settings",
            Href: "/admin/settings",
            Icon: "edit",
            RequiredPermission: SettingsPermissions.View,
            Order: 50,
            ShowInMobileBottomNav: false));

        return app;
    }
}
