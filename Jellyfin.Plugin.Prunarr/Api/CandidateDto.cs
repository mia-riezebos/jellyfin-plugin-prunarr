using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.Prunarr.Pipeline;

namespace Jellyfin.Plugin.Prunarr.Api;

/// <summary>One row of the ranked list as the API serves it.</summary>
public sealed record CandidateDto
{
    /// <summary>Gets the candidate kind.</summary>
    public required string Kind { get; init; }

    /// <summary>Gets the Jellyfin item id.</summary>
    public required Guid JellyfinId { get; init; }

    /// <summary>Gets the display title.</summary>
    public required string Title { get; init; }

    /// <summary>Gets the bytes this candidate would eventually reclaim.</summary>
    public required long Bytes { get; init; }

    /// <summary>Gets a value indicating whether no *arr record can act on this.</summary>
    public required bool Unmanaged { get; init; }

    /// <summary>Gets the final score.</summary>
    public required double Score { get; init; }

    /// <summary>Gets the one-line explanation (issue #12).</summary>
    public required string Explanation { get; init; }

    /// <summary>Gets the per-signal breakdown, descending.</summary>
    public required IReadOnlyList<ContributionDto> Contributions { get; init; }

    /// <summary>Maps a pipeline candidate to the wire shape.</summary>
    /// <param name="candidate">The candidate.</param>
    /// <returns>The DTO.</returns>
    public static CandidateDto From(Candidate candidate) => new()
    {
        Kind = candidate.Kind.ToString(),
        JellyfinId = candidate.JellyfinId,
        Title = candidate.Title,
        Bytes = candidate.Bytes,
        Unmanaged = candidate.Unmanaged,
        Score = Math.Round(candidate.Scored.Score, 1),
        Explanation = candidate.Scored.Explanation,
        Contributions = candidate.Scored.Contributions
            .Select(c => new ContributionDto { Signal = c.Signal, Points = Math.Round(c.Points, 1) })
            .ToList(),
    };
}
