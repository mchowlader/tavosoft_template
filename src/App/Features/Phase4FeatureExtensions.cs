using TavoSoft.App.Common.Ui;
using TavoSoft.App.Features.Categories;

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

        return app;
    }
}
