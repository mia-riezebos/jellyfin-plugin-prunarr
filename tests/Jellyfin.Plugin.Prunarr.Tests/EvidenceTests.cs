using System;
using Jellyfin.Plugin.Prunarr.Scoring;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class EvidenceTests
{
    [Fact]
    public void Frecency_is_1_for_a_watch_just_now()
        => Assert.Equal(1.0, Evidence.Frecency(TimeSpan.Zero, 365), 6);

    [Fact]
    public void Frecency_halves_at_the_half_life()
        => Assert.Equal(0.5, Evidence.Frecency(TimeSpan.FromDays(365), 365), 6);

    [Fact]
    public void Frecency_of_never_watched_is_0()
        => Assert.Equal(0.0, Evidence.Frecency(null, 365));

    [Fact]
    public void Shrink_with_no_evidence_returns_the_prior_exactly()
        => Assert.Equal(0.62, Evidence.Shrink(observed: 0.0, n: 0, k: 3, prior: 0.62), 6);

    [Fact]
    public void Shrink_pulls_a_single_observation_toward_the_prior()
    {
        // 1 abandoner (observed 0.0 completion) against a library prior of 0.62
        var shrunk = Evidence.Shrink(observed: 0.0, n: 1, k: 3, prior: 0.62);
        Assert.Equal(0.465, shrunk, 3);
    }

    [Fact]
    public void Shrink_converges_to_observed_as_evidence_grows()
        => Assert.Equal(0.1, Evidence.Shrink(observed: 0.1, n: 10_000, k: 3, prior: 0.9), 3);

    [Fact]
    public void RelativeSize_is_half_at_the_library_median()
        => Assert.Equal(0.5, Evidence.RelativeSize(20, 20), 6);

    [Fact]
    public void RelativeSize_approaches_1_for_the_very_large()
        => Assert.True(Evidence.RelativeSize(2_000, 20) > 0.98);

    [Fact]
    public void RelativeSize_of_zero_bytes_is_0()
        => Assert.Equal(0.0, Evidence.RelativeSize(0, 20));
}
