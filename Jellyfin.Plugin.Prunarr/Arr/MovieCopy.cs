namespace Jellyfin.Plugin.Prunarr.Arr;

/// <summary>One copy of a movie: the instance that holds it and its record there.</summary>
/// <param name="Instance">The owning instance.</param>
/// <param name="Movie">The movie record on that instance.</param>
public sealed record MovieCopy(ArrInstance Instance, RadarrMovie Movie);
