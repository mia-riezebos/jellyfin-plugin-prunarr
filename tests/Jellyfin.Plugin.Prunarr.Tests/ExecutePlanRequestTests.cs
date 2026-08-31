using System.Text.Json;
using Jellyfin.Plugin.Prunarr.Api;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class ExecutePlanRequestTests
{
    [Fact]
    public void Dry_run_must_be_present_in_the_request_json()
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ExecutePlanRequest>("{}"));
}
