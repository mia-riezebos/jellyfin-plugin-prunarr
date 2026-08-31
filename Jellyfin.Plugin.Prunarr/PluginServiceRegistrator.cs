using System.IO;
using Jellyfin.Plugin.Prunarr.Policies;
using Jellyfin.Plugin.Prunarr.Shelf;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.Prunarr;

/// <summary>
/// Registers shelf services through the plugin registrator path, because Prunarr rebuilds for each Jellyfin minor version.
/// </summary>
public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <summary>
    /// Registers the shared shelf store and its live veto service.
    /// </summary>
    /// <param name="serviceCollection">The Jellyfin service collection.</param>
    /// <param name="applicationHost">The Jellyfin application host.</param>
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        _ = applicationHost;
        serviceCollection.AddSingleton(serviceProvider =>
        {
            var paths = serviceProvider.GetRequiredService<IApplicationPaths>();
            return new ShelfStore(Path.Combine(paths.DataPath, "prunarr", "shelf.json"));
        });
        serviceCollection.AddSingleton<System.Func<long?>>(() =>
        {
            // Disk probing lands with the pools slice.
            return null;
        });
        serviceCollection.AddHostedService<ShelfVetoService>();
        serviceCollection.AddHostedService<LeavingSoonCollectionService>();
        serviceCollection.AddHostedService<PolicyEngine>();
    }
}
