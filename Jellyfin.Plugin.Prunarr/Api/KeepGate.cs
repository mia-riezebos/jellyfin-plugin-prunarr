using System;
using System.IO;
using System.Linq;
using Jellyfin.Plugin.Prunarr.Keeps;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.Prunarr.Api;

/// <summary>Resolves keep markers against Jellyfin item ancestry.</summary>
public sealed class KeepGate
{
    private readonly ILibraryManager _libraryManager;
    private readonly KeepResolver _resolver;

    /// <summary>Initializes a new instance of the <see cref="KeepGate"/> class.</summary>
    /// <param name="libraryManager">The Jellyfin library manager.</param>
    /// <param name="paths">The Jellyfin application paths.</param>
    public KeepGate(ILibraryManager libraryManager, IApplicationPaths paths)
    {
        _libraryManager = libraryManager;
        var store = new KeepStore(Path.Combine(paths.DataPath, "prunarr", "keeps.json"));
        _resolver = new KeepResolver(store.List());
    }

    /// <summary>Checks whether an item or one of its ancestors has a live keep marker.</summary>
    /// <param name="itemId">The candidate Jellyfin item id.</param>
    /// <param name="asOf">The time used to evaluate marker expiry.</param>
    /// <returns><see langword="true"/> when a keep marker applies.</returns>
    public bool IsKept(Guid itemId, DateTimeOffset asOf)
    {
        var item = _libraryManager.GetItemById(itemId);
        var ancestorIds = item?.GetAncestorIds().ToList() ?? [];

        // Playlist membership is not assembled yet.
        return _resolver.Resolve(itemId, ancestorIds, asOf) is not null;
    }
}
