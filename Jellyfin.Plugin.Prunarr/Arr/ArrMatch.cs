using System.Collections.Generic;

namespace Jellyfin.Plugin.Prunarr.Arr;

/// <summary>
/// Where one title lives across the configured instances. A title is one candidate
/// covering every copy (issue #2), so all its per-instance records travel together;
/// an empty movie and series list means the title is unmanaged (issue #7).
/// </summary>
/// <param name="Movies">Matched Radarr records, one per instance holding a copy.</param>
/// <param name="Series">Matched Sonarr records, one per instance holding the show.</param>
public sealed record ArrMatch(
    IReadOnlyList<MovieCopy> Movies,
    IReadOnlyList<SeriesCopy> Series)
{
    /// <summary>Gets a value indicating whether no instance knows this title.</summary>
    public bool Unmanaged => Movies.Count == 0 && Series.Count == 0;
}
