using System;
using Jellyfin.Plugin.Prunarr.Keeps;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class KeepResolverTests
{
    private static readonly DateTimeOffset AsOf = new(2026, 8, 31, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Direct_marker_keeps_the_item()
    {
        var itemId = Guid.NewGuid();
        var marker = Marker(itemId, "direct");
        var resolver = new KeepResolver([marker]);

        Assert.Equal(marker, resolver.Resolve(itemId, [], AsOf));
    }

    [Fact]
    public void Ancestor_marker_keeps_the_item()
    {
        var ancestorId = Guid.NewGuid();
        var marker = Marker(ancestorId, "inherited");
        var resolver = new KeepResolver([marker]);

        Assert.Equal(marker, resolver.Resolve(Guid.NewGuid(), [ancestorId], AsOf));
    }

    [Fact]
    public void Nearest_live_ancestor_marker_wins()
    {
        var nearestId = Guid.NewGuid();
        var distantId = Guid.NewGuid();
        var nearest = Marker(nearestId, "nearest");
        var resolver = new KeepResolver([Marker(distantId, "distant"), nearest]);

        Assert.Equal(nearest, resolver.Resolve(Guid.NewGuid(), [nearestId, distantId], AsOf));
    }

    [Fact]
    public void Expired_direct_snooze_falls_through_to_live_ancestor()
    {
        var itemId = Guid.NewGuid();
        var ancestorId = Guid.NewGuid();
        var ancestor = Marker(ancestorId, "ancestor");
        var expired = Marker(itemId, "expired", AsOf);
        var resolver = new KeepResolver([expired, ancestor]);

        Assert.Equal(ancestor, resolver.Resolve(itemId, [ancestorId], AsOf));
    }

    [Fact]
    public void Item_without_a_live_marker_is_not_kept()
    {
        var resolver = new KeepResolver([]);

        Assert.Null(resolver.Resolve(Guid.NewGuid(), [Guid.NewGuid()], AsOf));
    }

    private static KeepMarker Marker(Guid targetId, string reason, DateTimeOffset? expiresAt = null)
        => new(targetId, "mia", AsOf.AddDays(-1), reason, expiresAt);
}
