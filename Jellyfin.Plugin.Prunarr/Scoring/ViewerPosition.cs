namespace Jellyfin.Plugin.Prunarr.Scoring;

/// <summary>
/// One viewer's place in a series, over episodes in aired order with specials
/// already excluded (issue #2 — specials never move a frontier or hold a bound).
/// </summary>
/// <param name="FurthestEpisodeIndex">Furthest episode index ever reached (never moves backwards — issue #18).</param>
/// <param name="Active">Whether the viewer's last series play is within the series staleness window (issue #5).</param>
public sealed record ViewerPosition(int FurthestEpisodeIndex, bool Active);
