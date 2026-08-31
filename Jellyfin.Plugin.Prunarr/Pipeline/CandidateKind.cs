namespace Jellyfin.Plugin.Prunarr.Pipeline;

/// <summary>The four candidate kinds (issue #2).</summary>
public enum CandidateKind
{
    /// <summary>A movie, covering every copy across instances.</summary>
    Movie,

    /// <summary>An entire series; the only kind that may fully remove the record.</summary>
    Series,

    /// <summary>One season past the frontier (the leading cut).</summary>
    Season,

    /// <summary>The watched range behind active viewers (the trailing cut).</summary>
    EpisodeRange,
}
