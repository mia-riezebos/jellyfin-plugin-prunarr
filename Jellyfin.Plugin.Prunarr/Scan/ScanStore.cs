namespace Jellyfin.Plugin.Prunarr.Scan;

/// <summary>
/// Holds the latest scan result in memory. Deliberately not persisted: where the
/// scored snapshot durably lives is an open decision on the map, and a nightly scan
/// rebuilds this in seconds, so losing it on restart costs one rescan.
/// </summary>
public static class ScanStore
{
    /// <summary>Gets or sets the most recent completed scan, if any.</summary>
    public static ScanResult? Latest { get; set; }
}
