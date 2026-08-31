using System;

namespace Jellyfin.Plugin.Prunarr.Shelf;

/// <summary>
/// Records why a candidate left the shelf.
/// </summary>
/// <param name="Timestamp">The removal time.</param>
/// <param name="CandidateKey">The removed candidate key.</param>
/// <param name="Reason">The removal reason.</param>
public sealed record ShelfRemoval(
    DateTimeOffset Timestamp,
    string CandidateKey,
    string Reason);
