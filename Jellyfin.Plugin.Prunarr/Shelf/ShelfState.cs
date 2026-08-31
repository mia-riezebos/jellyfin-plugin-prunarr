namespace Jellyfin.Plugin.Prunarr.Shelf;

internal sealed record ShelfState(
    ShelfEntry[] Entries,
    ShelfRemoval[] Removals);
