using System.IO;
using System.Text.Json;

namespace Jellyfin.Plugin.Prunarr.Executor;

/// <summary>Writes audit entries as flushed JSON lines.</summary>
public sealed class FileAuditSink : IAuditSink
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly object _sync = new();
    private readonly string _path;

    /// <summary>Initializes a new instance of the <see cref="FileAuditSink"/> class.</summary>
    /// <param name="path">The JSONL file path.</param>
    public FileAuditSink(string path)
    {
        _path = path;
    }

    /// <inheritdoc />
    public void Append(AuditEntry entry)
    {
        var line = JsonSerializer.Serialize(entry, Json);
        lock (_sync)
        {
            using var writer = new StreamWriter(_path, append: true);
            writer.WriteLine(line);
            writer.Flush();
        }
    }
}
