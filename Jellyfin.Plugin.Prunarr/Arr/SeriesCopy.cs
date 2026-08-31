namespace Jellyfin.Plugin.Prunarr.Arr;

/// <summary>One copy of a series: the instance that holds it and its record there.</summary>
/// <param name="Instance">The owning instance.</param>
/// <param name="Series">The series record on that instance.</param>
public sealed record SeriesCopy(ArrInstance Instance, SonarrSeries Series);
