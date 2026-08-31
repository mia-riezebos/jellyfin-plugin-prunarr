namespace Jellyfin.Plugin.Prunarr.Executor;

/// <summary>Reports that unmonitoring succeeded but deletion did not.</summary>
/// <param name="Error">The final error.</param>
/// <param name="Attempts">The number of attempts.</param>
public sealed record PartiallyApplied(string Error, int Attempts) : ActionResult;
