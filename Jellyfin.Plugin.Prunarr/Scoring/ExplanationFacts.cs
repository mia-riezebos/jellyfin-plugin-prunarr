using System;

namespace Jellyfin.Plugin.Prunarr.Scoring;

/// <summary>
/// The numbers the explanation clauses render; kept apart from the signals so the
/// sentence is generated from the same data that scored (issue #12).
/// </summary>
/// <param name="Abandoners">Distinct users who abandoned the item.</param>
/// <param name="Starters">Distinct users who ever started it.</param>
/// <param name="IdleFor">Time since the most recent play, if any.</param>
public sealed record ExplanationFacts(int Abandoners, int Starters, TimeSpan? IdleFor);
