namespace Jellyfin.Plugin.Prunarr.Executor;

/// <summary>Describes one HTTP call shown by a dry run.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Url">The absolute URL.</param>
/// <param name="Body">The request body, or null when the call has no body.</param>
public sealed record RenderedCall(string Method, string Url, string? Body);
