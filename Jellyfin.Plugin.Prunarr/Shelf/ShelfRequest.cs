using System.Collections.Generic;

namespace Jellyfin.Plugin.Prunarr.Api;

/// <summary>
/// Selects candidates to place on the shelf.
/// </summary>
public sealed class ShelfRequest
{
    /// <summary>
    /// Gets or sets the selected candidate keys.
    /// </summary>
    public IReadOnlyList<string> CandidateKeys { get; set; } = [];
}
