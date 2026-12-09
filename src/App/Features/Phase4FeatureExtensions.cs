using TavoSoft.App.Common.Ui;
using TavoSoft.App.Features.About;
using TavoSoft.App.Features.Categories;
using TavoSoft.App.Features.Contacts;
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
        services.AddScoped<RemoveSiteLogoHandler>();
        services.AddScoped<LogoStorageService>();
        services.AddScoped<SubmitContactHandler>();
        services.AddScoped<ListContactsHandler>();

        services.AddScoped<AboutImageStorageService>();
        services.AddScoped<ListPublicAboutSectionsHandler>();
        services.AddScoped<ListAboutSectionsHandler>();
        services.AddScoped<GetAboutSectionHandler>();
        services.AddScoped<CreateAboutSectionHandler>();
        services.AddScoped<UpdateAboutSectionHandler>();
        services.AddScoped<DeleteAboutSectionHandler>();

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
            Title: "Contacts",
            Href: "/admin/contacts",
            Icon: "inbox",
            RequiredPermission: ContactsPermissions.View,
            Order: 45,
            ShowInMobileBottomNav: false));

        menu.Register(new AdminNavItem(
            Title: "About Page",
            Href: "/admin/about",
            Icon: "activity",
            RequiredPermission: AboutPermissions.View,
            Order: 48,
            ShowInMobileBottomNav: false));

        menu.Register(new AdminNavItem(
            Title: "Settings",
            Href: "/admin/settings",
            Icon: "settings",
            RequiredPermission: SettingsPermissions.View,
            Order: 50,
            ShowInMobileBottomNav: false));

        return app;
    }
}
