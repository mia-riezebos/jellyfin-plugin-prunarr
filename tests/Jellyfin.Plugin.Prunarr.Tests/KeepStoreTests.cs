using System;
using System.IO;
using Jellyfin.Plugin.Prunarr.Keeps;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class KeepStoreTests
{
    private static readonly DateTimeOffset SetAt = new(2026, 8, 31, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Add_list_and_remove_mutate_the_marker_set()
    {
        var store = CreateStore();
        var targetId = Guid.NewGuid();
        var original = Marker(targetId, "original");
        var replacement = Marker(targetId, "replacement");

        store.Add(original);
        store.Add(replacement);

        Assert.Equal(replacement, Assert.Single(store.List()));
        Assert.True(store.Remove(targetId));
        Assert.False(store.Remove(targetId));
        Assert.Empty(store.List());
    }

    [Fact]
    public void Markers_persist_across_store_instances()
    {
        var path = CreatePath();
        var marker = Marker(Guid.NewGuid(), "persistent");
        new KeepStore(path).Add(marker);

        var reloaded = new KeepStore(path);

        Assert.Equal(marker, Assert.Single(reloaded.List()));
    }

    [Fact]
    public void Expired_snoozes_are_absent_from_the_live_marker_list()
    {
        var store = CreateStore();
        store.Add(Marker(Guid.NewGuid(), "expired", DateTimeOffset.UtcNow.AddMinutes(-1)));
        var live = Marker(Guid.NewGuid(), "live", DateTimeOffset.UtcNow.AddMinutes(1));
        store.Add(live);

        Assert.Equal(live, Assert.Single(store.List()));
    }

    private static KeepStore CreateStore() => new(CreatePath());

    private static string CreatePath()
        => Path.Combine(Path.GetTempPath(), "prunarr-tests", Guid.NewGuid().ToString("N"), "keeps.json");

    private static KeepMarker Marker(Guid targetId, string reason, DateTimeOffset? expiresAt = null)
        => new(targetId, "mia", SetAt, reason, expiresAt);
}
