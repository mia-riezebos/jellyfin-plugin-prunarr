namespace Jellyfin.Plugin.Prunarr.Arr;

/// <summary>Which *arr application an instance is.</summary>
public enum ArrKind
{
    /// <summary>A Radarr instance, matched by TMDb/IMDb ids.</summary>
    Radarr,

    /// <summary>A Sonarr instance, matched by TVDb ids.</summary>
    Sonarr,
}
