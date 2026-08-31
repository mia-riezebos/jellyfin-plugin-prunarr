namespace Jellyfin.Plugin.Prunarr.Arr;

/// <summary>
/// One configured *arr instance. Config is a list because multi-instance
/// (radarr + radarr-4k, sonarr + sonarr-anime) is the supported shape (issue #2).
/// Use the cluster-internal service URL, never a public hostname: the public
/// routes sit behind forward-auth and 302 regardless of API key (issue #9).
/// </summary>
public class ArrInstance
{
    /// <summary>Gets or sets which application this is.</summary>
    public ArrKind Kind { get; set; }

    /// <summary>Gets or sets the display name, e.g. "radarr-4k".</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the base URL, e.g. http://radarr.media.svc.cluster.local:7878.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets the API key.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether this instance takes part in scans.</summary>
    public bool Enabled { get; set; } = true;
}
