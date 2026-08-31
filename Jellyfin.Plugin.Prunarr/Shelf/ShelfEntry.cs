using System;

namespace Jellyfin.Plugin.Prunarr.Shelf;

/// <summary>
/// Records a frozen deletion candidate during its visible grace period.
/// </summary>
/// <param name="CandidateKey">The stable candidate key.</param>
/// <param name="JellyfinId">The Jellyfin item identifier.</param>
/// <param name="Title">The display title.</param>
/// <param name="Bytes">The bytes that the candidate can reclaim.</param>
/// <param name="Score">The score when the candidate was shelved.</param>
/// <param name="Explanation">The explanation when the candidate was shelved.</param>
/// <param name="ShelvedAt">The time when the candidate was shelved.</param>
/// <param name="ExpiresAt">The promised end of the grace period.</param>
/// <param name="OwnerPolicyId">The policy that claimed the entry, when unattended.</param>
/// <param name="OwnerSettingsHash">The policy settings hash that granted consent.</param>
public sealed record ShelfEntry(
    string CandidateKey,
    Guid JellyfinId,
    string Title,
    long Bytes,
    double Score,
    string Explanation,
    DateTimeOffset ShelvedAt,
    DateTimeOffset ExpiresAt,
    string? OwnerPolicyId = null,
    string? OwnerSettingsHash = null);
