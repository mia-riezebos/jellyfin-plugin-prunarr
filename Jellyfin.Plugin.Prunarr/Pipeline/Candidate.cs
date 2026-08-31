using System;
using System.Collections.Generic;
using Jellyfin.Plugin.Prunarr.Executor;
using Jellyfin.Plugin.Prunarr.Scoring;

namespace Jellyfin.Plugin.Prunarr.Pipeline;

/// <summary>One ranked deletion candidate.</summary>
/// <param name="Kind">The candidate kind.</param>
/// <param name="Key">The stable selection key.</param>
/// <param name="JellyfinId">The Jellyfin item this candidate belongs to.</param>
/// <param name="Title">Display title, including season or range detail.</param>
/// <param name="Bytes">Bytes this candidate would eventually reclaim, summed across copies.</param>
/// <param name="Unmanaged">No *arr record: visible, scored, not actionable (issue #7).</param>
/// <param name="Scored">Score, pressure and explanation.</param>
/// <param name="Actions">The actions that reclaim this candidate.</param>
public sealed record Candidate(
    CandidateKind Kind,
    string Key,
    Guid JellyfinId,
    string Title,
    long Bytes,
    bool Unmanaged,
    ScoredCandidate Scored,
    IReadOnlyList<ArrAction> Actions);
