using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.Prunarr.Api;

/// <summary>The outcomes for one executed plan.</summary>
/// <param name="PlanId">The plan id.</param>
/// <param name="Items">The per item outcomes.</param>
public sealed record PlanExecutionDto(Guid PlanId, IReadOnlyList<PlanItemOutcomeDto> Items);
