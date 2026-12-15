using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;
namespace Jellyfin.Plugin.MediaHider;
public sealed class ServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection services, IServerApplicationHost host)
    {
        services.AddSingleton<ShareService>();
        services.AddHostedService(provider => provider.GetRequiredService<ShareService>());
        services.AddSingleton<ShareGuestAuthentication>();
        services.AddSingleton<MediaBrowser.Controller.Authentication.IAuthenticationProvider>(provider => provider.GetRequiredService<ShareGuestAuthentication>());
        services.AddScoped<ShareGuestFilter>();
        services.Configure<Microsoft.AspNetCore.Mvc.MvcOptions>(options => options.Filters.AddService<ShareGuestFilter>());
        services.AddSingleton<NotificationService>();
        services.AddHostedService(provider => provider.GetRequiredService<NotificationService>());
        services.AddSingleton<WebIntegration>();
        services.AddHostedService(provider => provider.GetRequiredService<WebIntegration>());
        services.AddSingleton<VisibilityService>();
        services.AddHostedService(provider => provider.GetRequiredService<VisibilityService>());
    }
}
