namespace Jellyfin.Plugin.Prunarr.Scoring;

/// <summary>A signal's rendered contribution to the score.</summary>
/// <param name="Signal">Signal name.</param>
/// <param name="Points">Weighted points contributed before normalisation.</param>
public sealed record Contribution(string Signal, double Points);
