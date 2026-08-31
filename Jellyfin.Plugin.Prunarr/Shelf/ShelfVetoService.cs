using System;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Hosting;

namespace Jellyfin.Plugin.Prunarr.Shelf;

/// <summary>
/// Removes shelf entries as soon as Jellyfin records a meaningful watch.
/// </summary>
public sealed class ShelfVetoService : IHostedService
{
    private const string WatchedReason = "watched";

    private readonly IUserDataManager _userDataManager;
    private readonly ShelfStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShelfVetoService"/> class.
    /// </summary>
    /// <param name="userDataManager">The Jellyfin user data manager.</param>
    /// <param name="store">The shared shelf store.</param>
    public ShelfVetoService(IUserDataManager userDataManager, ShelfStore store)
    {
        _userDataManager = userDataManager;
        _store = store;
    }

    /// <summary>
    /// Decides whether saved user data represents a meaningful watch.
    /// </summary>
    /// <param name="played">Whether Jellyfin marks the item as played.</param>
    /// <param name="positionTicks">The saved playback position in ticks.</param>
    /// <param name="runtimeTicks">The item runtime in ticks.</param>
    /// <param name="fraction">The runtime fraction required for a veto.</param>
    /// <returns><see langword="true"/> when the save vetoes deletion.</returns>
    public static bool IsMeaningfulWatch(
        bool played,
        long? positionTicks,
        long? runtimeTicks,
        double fraction)
    {
        if (played)
        {
            return true;
        }

        return positionTicks is >= 0
            && runtimeTicks is > 0
            && positionTicks.Value / (double)runtimeTicks.Value >= fraction;
    }

    /// <summary>
    /// Subscribes to Jellyfin user data saves.
    /// </summary>
    /// <param name="cancellationToken">The host cancellation token.</param>
    /// <returns>A completed task.</returns>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _userDataManager.UserDataSaved += OnUserDataSaved;
        return Task.CompletedTask;
    }

    /// <summary>
    /// Unsubscribes from Jellyfin user data saves.
    /// </summary>
    /// <param name="cancellationToken">The host cancellation token.</param>
    /// <returns>A completed task.</returns>
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _userDataManager.UserDataSaved -= OnUserDataSaved;
        return Task.CompletedTask;
    }

    private void OnUserDataSaved(object? sender, UserDataSaveEventArgs eventArgs)
    {
        var configuration = Plugin.Instance?.Configuration;
        var fraction = configuration?.VetoWatchFraction ?? 0.05;
        if (!IsMeaningfulWatch(
                eventArgs.UserData.Played,
                eventArgs.UserData.PlaybackPositionTicks,
                eventArgs.Item.RunTimeTicks,
                fraction))
        {
            return;
        }

        _store.RemoveByItem(eventArgs.Item.Id, WatchedReason);
        if (eventArgs.Item is Episode { Series: { } series })
        {
            _store.RemoveByItem(series.Id, WatchedReason);
        }
    }
}
