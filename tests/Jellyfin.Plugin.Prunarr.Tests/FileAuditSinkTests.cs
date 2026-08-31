using System;
using System.IO;
using Jellyfin.Plugin.Prunarr.Executor;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class FileAuditSinkTests
{
    [Fact]
    public void Append_writes_one_complete_json_line()
    {
        var path = Path.Combine(Path.GetTempPath(), $"prunarr-audit-{Guid.NewGuid():N}.jsonl");
        try
        {
            var sink = new FileAuditSink(path);
            sink.Append(new AuditEntry(
                DateTimeOffset.Parse("2026-08-31T12:00:00Z"),
                "radarr",
                new RenderedCall("DELETE", "http://arr/api/v3/moviefile/1", null),
                202,
                null,
                1,
                "Succeeded"));

            var lines = File.ReadAllLines(path);
            Assert.Single(lines);
            Assert.Contains("\"instanceName\":\"radarr\"", lines[0], StringComparison.Ordinal);
            Assert.Contains("\"responseStatus\":202", lines[0], StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
