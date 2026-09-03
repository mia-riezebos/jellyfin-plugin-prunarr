using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Collections;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Prunarr.Shelf;

/// <summary>
/// Publishes live shelf entries as the Leaving Soon Jellyfin collection.
/// </summary>
public sealed class LeavingSoonCollectionService : IHostedService
{
    private const string CollectionName = "Leaving Soon";

    private readonly ICollectionManager _collectionManager;
    private readonly ILibraryManager _libraryManager;
    private readonly ILogger<LeavingSoonCollectionService> _logger;
    private readonly ShelfStore _store;
    private CancellationTokenSource? _stopping;
    private Task? _worker;

    /// <summary>
    /// Initializes a new instance of the <see cref="LeavingSoonCollectionService"/> class.
    /// </summary>
    /// <param name="collectionManager">The Jellyfin collection manager.</param>
    /// <param name="libraryManager">The Jellyfin library manager.</param>
    /// <param name="logger">The service logger.</param>
    /// <param name="store">The shared shelf store.</param>
    public LeavingSoonCollectionService(
        ICollectionManager collectionManager,
        ILibraryManager libraryManager,
        ILogger<LeavingSoonCollectionService> logger,
        ShelfStore store)
    {
        _collectionManager = collectionManager;
        _libraryManager = libraryManager;
        _logger = logger;
        _store = store;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _worker = RunAsync(_stopping.Token);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_stopping is null || _worker is null)
        {
            return;
        }

        await _stopping.CancelAsync().ConfigureAwait(false);
        try
        {
            await _worker.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Host shutdown owns this cancellation.
        }

        _stopping.Dispose();
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
        {
            try
            {
                await SyncAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Prunarr Leaving Soon collection sync failed");
            }
        }
    }

    private async Task SyncAsync(CancellationToken cancellationToken)
    {
        if (Plugin.Instance?.Configuration.PublishLeavingSoonCollection != true)
        {
            return;
        }

        var desired = _store.List().Select(entry => entry.JellyfinId).Distinct().ToArray();
        var collection = FindCollection();
        if (collection is null)
        {
            if (desired.Length == 0)
            {
                return;
            }

            collection = await _collectionManager.CreateCollectionAsync(
                new CollectionCreationOptions { Name = CollectionName }).ConfigureAwait(false);
        }

        var current = collection.GetLinkedChildren().Select(item => item.Id).ToArray();
        var (toAdd, toRemove) = LeavingSoonSync.Diff(desired, current);
        if (toAdd.Count > 0)
        {
            await _collectionManager.AddToCollectionAsync(collection.Id, toAdd).ConfigureAwait(false);
        }

        if (toRemove.Count > 0)
        {
            await _collectionManager.RemoveFromCollectionAsync(collection.Id, toRemove).ConfigureAwait(false);
        }
    }

    private BoxSet? FindCollection()
        => _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.BoxSet],
            Recursive = true,
        }).OfType<BoxSet>().FirstOrDefault(item => string.Equals(item.Name, CollectionName, StringComparison.Ordinal));
}
