using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Jellyfin.Plugin.Prunarr.Shelf;

/// <summary>
/// Stores shelf entries and their removal history in one atomically replaced JSON file.
/// </summary>
public sealed class ShelfStore
{
    private const int RemovalLimit = 200;

    private readonly object _syncRoot = new();
    private readonly string _path;
    private ShelfState _state;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShelfStore"/> class.
    /// </summary>
    /// <param name="path">The JSON file path.</param>
    public ShelfStore(string path)
    {
        _path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        _state = Load();
    }

    /// <summary>
    /// Adds an entry and replaces any entry with the same candidate key.
    /// </summary>
    /// <param name="entry">The frozen entry to store.</param>
    public void Shelve(ShelfEntry entry)
    {
        lock (_syncRoot)
        {
            var entries = _state.Entries
                .Where(existing => !string.Equals(existing.CandidateKey, entry.CandidateKey, StringComparison.Ordinal))
                .Append(entry)
                .ToArray();
            Replace(new ShelfState(entries, _state.Removals));
        }
    }

    /// <summary>
    /// Removes one candidate and records the reason.
    /// </summary>
    /// <param name="candidateKey">The candidate key to remove.</param>
    /// <param name="reason">The removal reason.</param>
    /// <returns><see langword="true"/> when an entry was removed.</returns>
    public bool Remove(string candidateKey, string reason)
    {
        lock (_syncRoot)
        {
            var removed = _state.Entries
                .Where(entry => string.Equals(entry.CandidateKey, candidateKey, StringComparison.Ordinal))
                .ToArray();
            if (removed.Length == 0)
            {
                return false;
            }

            var entries = _state.Entries.Except(removed).ToArray();
            Replace(new ShelfState(entries, AppendRemovals(removed, reason)));
            return true;
        }
    }

    /// <summary>
    /// Removes every candidate for a Jellyfin item and records each removal.
    /// </summary>
    /// <param name="jellyfinId">The Jellyfin item identifier.</param>
    /// <param name="reason">The removal reason.</param>
    /// <returns>The number of removed entries.</returns>
    public int RemoveByItem(Guid jellyfinId, string reason)
    {
        lock (_syncRoot)
        {
            var removed = _state.Entries.Where(entry => entry.JellyfinId == jellyfinId).ToArray();
            if (removed.Length == 0)
            {
                return 0;
            }

            var entries = _state.Entries.Except(removed).ToArray();
            Replace(new ShelfState(entries, AppendRemovals(removed, reason)));
            return removed.Length;
        }
    }

    /// <summary>
    /// Lists a snapshot of all shelf entries.
    /// </summary>
    /// <returns>All stored shelf entries.</returns>
    public IReadOnlyList<ShelfEntry> List()
    {
        lock (_syncRoot)
        {
            return _state.Entries.ToArray();
        }
    }

    /// <summary>
    /// Lists entries claimed by one policy.
    /// </summary>
    /// <param name="policyId">The policy identifier in invariant text form.</param>
    /// <returns>The entries owned by the policy.</returns>
    public IReadOnlyList<ShelfEntry> ListOwnedBy(string policyId)
    {
        lock (_syncRoot)
        {
            return _state.Entries
                .Where(entry => string.Equals(entry.OwnerPolicyId, policyId, StringComparison.Ordinal))
                .ToArray();
        }
    }

    /// <summary>
    /// Lists entries whose promised grace period has ended.
    /// </summary>
    /// <param name="asOf">The time used to evaluate expiry.</param>
    /// <returns>The expired shelf entries.</returns>
    public IReadOnlyList<ShelfEntry> Expired(DateTimeOffset asOf)
    {
        lock (_syncRoot)
        {
            return _state.Entries.Where(entry => entry.ExpiresAt <= asOf).ToArray();
        }
    }

    /// <summary>
    /// Lists the retained removal history.
    /// </summary>
    /// <returns>The last two hundred removals.</returns>
    public IReadOnlyList<ShelfRemoval> Removals()
    {
        lock (_syncRoot)
        {
            return _state.Removals.ToArray();
        }
    }

    private ShelfRemoval[] AppendRemovals(IEnumerable<ShelfEntry> removed, string reason)
    {
        var timestamp = DateTimeOffset.UtcNow;
        return _state.Removals
            .Concat(removed.Select(entry => new ShelfRemoval(timestamp, entry.CandidateKey, reason)))
            .TakeLast(RemovalLimit)
            .ToArray();
    }

    private ShelfState Load()
    {
        if (!File.Exists(_path))
        {
            return new ShelfState([], []);
        }

        using var stream = File.OpenRead(_path);
        return JsonSerializer.Deserialize<ShelfState>(stream) ?? new ShelfState([], []);
    }

    private void Replace(ShelfState state)
    {
        Save(state);
        _state = state;
    }

    private void Save(ShelfState state)
    {
        var temporaryPath = string.Concat(_path, ".", Guid.NewGuid().ToString("N"), ".tmp");
        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, state);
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
