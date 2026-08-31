using System;

namespace Jellyfin.Plugin.Prunarr.Executor;

/// <summary>Records one action attempt.</summary>
/// <param name="Timestamp">The UTC timestamp.</param>
/// <param name="InstanceName">The target instance name.</param>
/// <param name="Call">The call that completed or failed the attempt.</param>
/// <param name="ResponseStatus">The response status, when one was received.</param>
/// <param name="Error">The error, when the attempt failed.</param>
/// <param name="Attempt">The attempt number.</param>
/// <param name="Outcome">The attempt outcome.</param>
public sealed record AuditEntry(
    DateTimeOffset Timestamp,
    string InstanceName,
    RenderedCall Call,
    int? ResponseStatus,
    string? Error,
    int Attempt,
    string Outcome);
