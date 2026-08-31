namespace Jellyfin.Plugin.Prunarr.Executor;

/// <summary>Reports that an action made no known safe change.</summary>
/// <param name="Error">The final error.</param>
/// <param name="Attempts">The number of attempts.</param>
public sealed record Failed(string Error, int Attempts) : ActionResult;
