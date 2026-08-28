namespace Jellyfin.Plugin.Prunarr.Scoring;

/// <summary>
/// Keep signals multiply pressure down rather than subtracting, so unbounded size can
/// never outvote them (issue #10). Rewatch was dropped as a signal entirely (issue #18),
/// leaving favourites; keep markers are gates upstream of scoring and never reach here.
/// </summary>
/// <param name="Favourited">Whether any user has favourited the item.</param>
public sealed record KeepSignals(bool Favourited);
