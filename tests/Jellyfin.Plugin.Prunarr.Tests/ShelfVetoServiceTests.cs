using Jellyfin.Plugin.Prunarr.Shelf;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class ShelfVetoServiceTests
{
    [Fact]
    public void Marking_an_item_played_is_always_meaningful()
        => Assert.True(ShelfVetoService.IsMeaningfulWatch(true, null, null, 0.05));

    [Fact]
    public void Playback_at_the_configured_fraction_is_meaningful()
        => Assert.True(ShelfVetoService.IsMeaningfulWatch(false, 50, 1000, 0.05));

    [Fact]
    public void Playback_below_the_configured_fraction_is_not_meaningful()
        => Assert.False(ShelfVetoService.IsMeaningfulWatch(false, 49, 1000, 0.05));

    [Fact]
    public void Playback_with_an_unknown_runtime_is_not_meaningful()
        => Assert.False(ShelfVetoService.IsMeaningfulWatch(false, 50, null, 0.05));

    [Fact]
    public void Playback_with_a_zero_runtime_is_not_meaningful()
        => Assert.False(ShelfVetoService.IsMeaningfulWatch(false, 50, 0, 0.05));
}
