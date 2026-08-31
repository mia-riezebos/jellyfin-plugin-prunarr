using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Jellyfin.Plugin.Prunarr.Keeps;

/// <summary>
/// Stores keep markers in one atomically replaced JSON file.
/// </summary>
public sealed class KeepStore
{
    private readonly object _syncRoot = new();
    private readonly string _path;
    private KeepMarker[] _markers;

    /// <summary>
    /// Initializes a new instance of the <see cref="KeepStore"/> class.
    /// </summary>
    /// <param name="path">The JSON file path.</param>
    public KeepStore(string path)
    {
        _path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        _markers = Load();
    }

    /// <summary>
    /// Adds a marker, replacing any marker for the same target.
    /// </summary>
    /// <param name="marker">The marker to store.</param>
    public void Add(KeepMarker marker)
    {
        lock (_syncRoot)
        {
            var updated = _markers.Where(existing => existing.TargetId != marker.TargetId).Append(marker).ToArray();
            Save(updated);
            _markers = updated;
        }
    }

    /// <summary>
    /// Removes the marker for a target.
    /// </summary>
    /// <param name="targetId">The target identifier.</param>
    /// <returns><see langword="true"/> when a marker was removed.</returns>
    public bool Remove(Guid targetId)
    {
        lock (_syncRoot)
        {
            var updated = _markers.Where(marker => marker.TargetId != targetId).ToArray();
            if (updated.Length == _markers.Length)
            {
                return false;
            }

            Save(updated);
            _markers = updated;
            return true;
        }
    }

    /// <summary>
    /// Lists markers that have not expired.
    /// </summary>
    /// <returns>A snapshot of the live markers.</returns>
    public IReadOnlyList<KeepMarker> List()
    {
        lock (_syncRoot)
        {
            var asOf = DateTimeOffset.UtcNow;
            return _markers.Where(marker => marker.ExpiresAt is null || marker.ExpiresAt > asOf).ToArray();
        }
    }

    private KeepMarker[] Load()
    {
        if (!File.Exists(_path))
        {
            return Array.Empty<KeepMarker>();
        }

        using var stream = File.OpenRead(_path);
        return JsonSerializer.Deserialize<KeepMarker[]>(stream) ?? Array.Empty<KeepMarker>();
    }

    private void Save(KeepMarker[] markers)
    {
        var temporaryPath = string.Concat(_path, ".", Guid.NewGuid().ToString("N"), ".tmp");
        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, markers);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, _path, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
