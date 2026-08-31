using System;
using System.Collections.Generic;
using Jellyfin.Plugin.Prunarr.Pipeline;

namespace Jellyfin.Plugin.Prunarr.Scan;

/// <summary>The outcome of one scan.</summary>
/// <param name="StartedAt">When the scan began.</param>
/// <param name="FinishedAt">When it completed.</param>
/// <param name="Candidates">Ranked candidates, highest score first.</param>
public sealed record ScanResult(
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    IReadOnlyList<Candidate> Candidates);
