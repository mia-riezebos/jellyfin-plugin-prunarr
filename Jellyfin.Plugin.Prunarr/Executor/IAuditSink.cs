namespace Jellyfin.Plugin.Prunarr.Executor;

/// <summary>Receives append only executor audit entries.</summary>
public interface IAuditSink
{
    /// <summary>Appends one entry.</summary>
    /// <param name="entry">The entry to append.</param>
    void Append(AuditEntry entry);
}
