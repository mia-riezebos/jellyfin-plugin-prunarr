namespace Jellyfin.Plugin.Prunarr.Scoring;

/// <summary>
/// The delete-direction signal values for one candidate, each normalised to [0, 1]
/// where 1 means "delete me". A <c>null</c> value means the signal does not apply to
/// this candidate at all: it neither adds pressure nor dilutes the normalisation
/// (issue #10). Out-of-range values are clamped by the scorer.
/// </summary>
public sealed record SignalValues
{
    /// <summary>Gets the relative size on the library scale, or <c>null</c> when size is unknown (not 0, which means "tiny").</summary>
    public double? Size { get; init; }

    /// <summary>Gets the never-watched-here signal, damped by history depth (issue #22).</summary>
    public double? NeverWatched { get; init; }

    /// <summary>Gets staleness; only applicable once at least one play exists (issue #22).</summary>
    public double? Staleness { get; init; }

    /// <summary>Gets the staircased frontier distance, normalised (issues #5, #13).</summary>
    public double? FrontierDistance { get; init; }

    /// <summary>Gets critic-weighted abandonment (issue #5).</summary>
    public double? Abandonment { get; init; }

    /// <summary>Gets how early abandoners bailed (issue #5).</summary>
    public double? ShallowDropoff { get; init; }

    /// <summary>Gets how little of the series anyone reached; needs a starter (issue #22).</summary>
    public double? LowSurvival { get; init; }

    /// <summary>Gets re-acquirability from global popularity (issue #6).</summary>
    public double? Reacquirable { get; init; }
}
