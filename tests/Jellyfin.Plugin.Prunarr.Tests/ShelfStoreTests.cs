using System;
using System.IO;
using System.Linq;
using Jellyfin.Plugin.Prunarr.Shelf;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class ShelfStoreTests
{
    private static readonly DateTimeOffset ShelvedAt = new(2026, 8, 31, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Shelve_replaces_an_entry_with_the_same_candidate_key()
    {
        var store = CreateStore();
        store.Shelve(Entry("same", Guid.NewGuid(), score: 60));
        var replacement = Entry("same", Guid.NewGuid(), score: 80);

        store.Shelve(replacement);

        Assert.Equal(replacement, Assert.Single(store.List()));
        Assert.Empty(store.Removals());
    }

    [Fact]
    public void Remove_by_item_removes_every_candidate_key_for_the_item()
    {
        var store = CreateStore();
        var itemId = Guid.NewGuid();
        store.Shelve(Entry("season", itemId));
        store.Shelve(Entry("range", itemId));
        var retained = Entry("other", Guid.NewGuid());
        store.Shelve(retained);

        var removed = store.RemoveByItem(itemId, "watched");

        Assert.Equal(2, removed);
        Assert.Equal(retained, Assert.Single(store.List()));
        Assert.Equal(["range", "season"], store.Removals().Select(removal => removal.CandidateKey).Order());
        Assert.All(store.Removals(), removal => Assert.Equal("watched", removal.Reason));
    }

    [Fact]
    public void Expired_lists_only_entries_at_or_before_the_requested_time()
    {
        var store = CreateStore();
        var expired = Entry("expired", Guid.NewGuid(), expiresAt: ShelvedAt.AddDays(1));
        var live = Entry("live", Guid.NewGuid(), expiresAt: ShelvedAt.AddDays(2));
        store.Shelve(expired);
        store.Shelve(live);

        Assert.Equal(expired, Assert.Single(store.Expired(ShelvedAt.AddDays(1))));
        Assert.Equal(2, store.List().Count);
    }

    [Fact]
    public void Entries_persist_across_store_instances()
    {
        var path = CreatePath();
        var entry = Entry("persistent", Guid.NewGuid());
        new ShelfStore(path).Shelve(entry);

        var reloaded = new ShelfStore(path);

        Assert.Equal(entry, Assert.Single(reloaded.List()));
    }

    [Fact]
    public void Pre_extension_json_round_trips_with_null_policy_ownership()
    {
        var path = CreatePath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(
            path,
            """
            {"Entries":[{"CandidateKey":"legacy","JellyfinId":"00000000-0000-0000-0000-000000000001","Title":"Legacy","Bytes":1000,"Score":80,"Explanation":"Legacy entry.","ShelvedAt":"2026-08-31T12:00:00+00:00","ExpiresAt":"2026-09-07T12:00:00+00:00"}],"Removals":[]}
            """);
        var store = new ShelfStore(path);
        var legacy = Assert.Single(store.List());

        store.Shelve(legacy);
        var reloaded = Assert.Single(new ShelfStore(path).List());

        Assert.Null(reloaded.OwnerPolicyId);
        Assert.Null(reloaded.OwnerSettingsHash);
        Assert.Equal("legacy", reloaded.CandidateKey);
    }

    [Fact]
    public void List_owned_by_returns_only_the_policy_claims()
    {
        var store = CreateStore();
        store.Shelve(Entry("manual", Guid.NewGuid()));
        store.Shelve(Entry("owned", Guid.NewGuid()) with { OwnerPolicyId = "policy" });
        store.Shelve(Entry("other", Guid.NewGuid()) with { OwnerPolicyId = "other" });

        Assert.Equal("owned", Assert.Single(store.ListOwnedBy("policy")).CandidateKey);
    }

    [Fact]
    public void Removal_log_persists_the_reason_across_store_instances()
    {
        var path = CreatePath();
        var store = new ShelfStore(path);
        store.Shelve(Entry("manual", Guid.NewGuid()));
        Assert.True(store.Remove("manual", "manual"));
        Assert.False(store.Remove("missing", "manual"));

        var removal = Assert.Single(new ShelfStore(path).Removals());

        Assert.Equal("manual", removal.CandidateKey);
        Assert.Equal("manual", removal.Reason);
        Assert.NotEqual(default, removal.Timestamp);
    }

    [Fact]
    public void Removal_log_keeps_only_the_last_two_hundred_removals()
    {
        var store = CreateStore();
        for (var index = 0; index < 201; index++)
        {
            var key = index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            store.Shelve(Entry(key, Guid.NewGuid()));
            store.Remove(key, "manual");
        }

        Assert.Equal(200, store.Removals().Count);
        Assert.Equal("1", store.Removals()[0].CandidateKey);
        Assert.Equal("200", store.Removals()[199].CandidateKey);
    }

    private static ShelfStore CreateStore() => new(CreatePath());

    private static string CreatePath()
        => Path.Combine(Path.GetTempPath(), "prunarr-tests", Guid.NewGuid().ToString("N"), "shelf.json");

    private static ShelfEntry Entry(
        string key,
        Guid jellyfinId,
        double score = 60,
        DateTimeOffset? expiresAt = null)
        => new(
            key,
            jellyfinId,
            "Title",
            1000,
            score,
            "Explanation.",
            ShelvedAt,
            expiresAt ?? ShelvedAt.AddDays(7));
}
