using Jellyfin.Plugin.Prunarr.Arr;

namespace Jellyfin.Plugin.Prunarr.Executor;

/// <summary>Describes one independent action against an arr instance.</summary>
/// <param name="Instance">The target instance.</param>
public abstract record ArrAction(ArrInstance Instance);
