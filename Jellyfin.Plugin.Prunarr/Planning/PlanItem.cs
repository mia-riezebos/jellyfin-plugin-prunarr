using System.Collections.Generic;
using Jellyfin.Plugin.Prunarr.Executor;
using Jellyfin.Plugin.Prunarr.Pipeline;

namespace Jellyfin.Plugin.Prunarr.Planning;

/// <summary>Pairs one candidate with the calls its actions render.</summary>
/// <param name="Candidate">The selected candidate.</param>
/// <param name="Calls">The calls execution will send.</param>
public sealed record PlanItem(Candidate Candidate, IReadOnlyList<RenderedCall> Calls);
