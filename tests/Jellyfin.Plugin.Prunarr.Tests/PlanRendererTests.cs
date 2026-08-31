using Jellyfin.Plugin.Prunarr.Arr;
using Jellyfin.Plugin.Prunarr.Executor;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class PlanRendererTests
{
    private static readonly ArrInstance Instance = new()
    {
        Name = "media",
        BaseUrl = "http://arr.local/",
        ApiKey = "key",
    };

    [Fact]
    public void Movie_action_renders_read_modify_write_before_delete()
    {
        var calls = PlanRenderer.Render(new DeleteMovieAction(Instance, 5, 808));

        Assert.Equal(3, calls.Count);
        Assert.Equal(new RenderedCall("GET", "http://arr.local/api/v3/movie/5", null), calls[0]);
        Assert.Equal(
            new RenderedCall("PUT", "http://arr.local/api/v3/movie/5", "<full GET response with monitored set to false>"),
            calls[1]);
        Assert.Equal(new RenderedCall("DELETE", "http://arr.local/api/v3/moviefile/808", null), calls[2]);
    }

    [Fact]
    public void Seasons_action_renders_read_modify_write_before_bulk_delete()
    {
        var calls = PlanRenderer.Render(new DeleteSeasonsAction(Instance, 7, [1, 2], [11, 12]));

        Assert.Equal(3, calls.Count);
        Assert.Equal(new RenderedCall("GET", "http://arr.local/api/v3/series/7", null), calls[0]);
        Assert.Equal(
            new RenderedCall("PUT", "http://arr.local/api/v3/series/7", "<full GET response with selected seasons monitored set to false>"),
            calls[1]);
        Assert.Equal(
            new RenderedCall(
                "DELETE",
                "http://arr.local/api/v3/episodefile/bulk",
                "{\"episodeFileIds\":[11,12]}"),
            calls[2]);
    }
}
