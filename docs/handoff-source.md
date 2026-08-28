# Handoff — Prunarr (Jellyfin pruning plugin)

**Next session's job:** write the spec, in `~/mia-riezebos/jellyfin-plugin-prunarr`.

Nothing about this project is written down anywhere yet. This document is the only record of the design — everything below was decided in conversation and needs to land in the spec.

## What Prunarr is

A Jellyfin plugin that **ranks deletion candidates** rather than matching a rule and deleting. Existing tools (Maintainerr, Jellysweep, Janitorr, shemanaev's Media Cleaner) are all rule-match-and-delete; none of them score and sort. That gap is the whole reason to build.

## Repo state

- `~/mia-riezebos/jellyfin-plugin-prunarr` — fork of `jellyfin/jellyfin-plugin-template`, cloned, default branch `master`, **completely untouched template contents**.
- https://github.com/mia-riezebos/jellyfin-plugin-prunarr
- Not yet done: rename `Jellyfin.Plugin.Template` → `Jellyfin.Plugin.Prunarr` across sln/csproj/namespaces; fill `build.yaml` with guid, name, target ABI.

## Architecture (decided)

- **In-server C# plugin, not a standalone service.** Nearly all inputs are in-process: `IUserDataManager.GetUserData` (played, playcount, resume position, last played, favorites), `ILibraryManager.GetItemList` (size — already cached from library scan, so no filesystem walk — runtime, date added, tags, collections, hierarchy), `IUserManager.Users`, plus `playback_reporting.db` opened read-only off the data dir. A standalone service pays HTTP for all of it and can't reach the Playback Reporting DB at all.
- **`IScheduledTask`** for the nightly scan. The "inefficient scheduler" worry doesn't apply — this is ~N_items × N_users SQLite reads, single-digit seconds, not a library scan. `IHostedService` via `IPluginServiceRegistrator` is the escape hatch if measurement ever says otherwise.
- **Plugin exposes its own REST controllers** (`ControllerBase`, attribute-routed, `[Authorize(Policy = "RequiresElevation")]`). Any external UI authenticates with an ordinary Jellyfin API key — no second credential.
- **UI:** build a real frontend and ship the bundle as an embedded resource served as the config page. Split into a separate app only if that proves too constraining.
- **ABI fragility** is the known sharp edge — Jellyfin plugins break across 10.x, `IPluginServiceRegistrator` especially (jellyfin#13191). Pin target ABI, expect a rebuild per minor.

## Deletion path (decided)

Deletion goes **through the Radarr/Sonarr APIs**, never the filesystem. This preserves *arr's Recycle Bin, which gives a free N-day undo window with zero code.

Default action is *drop the bytes, keep the record*:

| | Radarr | Sonarr |
|---|---|---|
| Delete file | `DELETE /api/v3/moviefile/{id}` | `DELETE /api/v3/episodefile/bulk` (body `{episodeFileIds: []}`) |
| Stop re-grab | `PUT /api/v3/movie/{id}` → `monitored: false` | `PUT /api/v3/series/{id}` → `seasons[].monitored: false` |

Unmonitoring is mandatory — delete while monitored and it re-grabs within the hour. Full removal (`DELETE /api/v3/movie/{id}?deleteFiles=true&addImportExclusion=true`) is a second, rarer action; tie the exclusion flag to the *reason* (space-pressure → stay re-addable; retention-verdict → exclude). Param naming drifted across versions, verify against the live instances.

Caveat to surface in the UI: the Recycle Bin **defers** space reclamation to its cleanup interval. Report "reclaims X GB now / Y GB after bin cleanup" separately, and consider bypassing the bin only in the disk-pressure path.

### Matching (the hard part)

Jellyfin → *arr via `ProviderIds` (`Tmdb`/`Imdb` → Radarr, `Tvdb` → Sonarr). **Never paths** — Jellyfin and *arr see different mount points under k8s and path-mapping config is a permanent tax.

Three consequences to design for:
1. **Unmatched = untouchable.** Hand-imported / pre-*arr media can't be deleted this way. Give it a visible "unmanaged — handle manually" bucket, don't silently omit.
2. **Multi-instance** (radarr + radarr-4k, sonarr + sonarr-anime). Config is a list; one Jellyfin item may map into several.
3. **Hardlinks.** Files hardlinked into a torrent client's dir free nothing until seeding stops. Stat `nlink` and show "reclaims 0 GB — still seeding" rather than a phantom number.

### Rails

Dry-run default-on rendering literal HTTP calls; blast-radius cap per run (max items *and* max GB); re-verify criteria at execution time so anything watched since the scan drops out; order is *arr delete → then `ILibraryManager.DeleteItem` with file deletion disabled (never the reverse — a failure there leaves a recoverable ghost); append-only audit log in the plugin data dir.

## Heuristics to score on

Started from: last watched, distinct viewer count, size on disk. Refined and extended to:

**Cost of retention** — GB-per-play over lifetime is the single best ranking metric. Bitrate overkill is a *downgrade* candidate, a separate action from delete. Duplicate editions / same episode at two qualities.

**Audience retention (the user's favourite, and the only signal that measures whether content is any good)** — `PlaybackPositionTicks > 0 && !Played` is the abandonment flag, free on every item, because marking played zeroes the position. Playback Reporting's `PlaybackActivity.PlayDuration` summed per user ÷ runtime gives true retention including chunked viewing. Metrics: start rate (starters ÷ users with access), completion rate (of starters, who finished), drop-off depth (bailing at 20% is a harsher review than at 80%), series survival curve (furthest episode index per user), and a confidence weight so a single user bouncing doesn't condemn a show.
Gotchas: credits inflate the tail (treat >85% as finished); fell-asleep looks identical to abandoned on day one (require `LastPlayedDate` older than ~30d); manually-marked-watched zeroes position with zero `PlayDuration`; rewatchers skew `PlayCount` without touching retention.

**Prune to the watched frontier** — the payoff of the retention work, and what no existing tool does. Everyone quit a 10-season show at S1E3? Delete S2–S10 and unmonitor those seasons. ~95% of the bytes reclaimed, show stays browsable. Maps directly onto the Sonarr bulk-delete + season-unmonitor calls above.

**Re-acquirability** — community rating / provider IDs are already local on `BaseItem`; currently-streaming-elsewhere (JustWatch) means safe delete; still seeding means don't touch.

**Intent** — abandoned is a stronger delete signal than never-touched; never-played-since-added crossed with the Jellyseerr requester finds the "requested and forgot" pile.

**Keep-signals (negative weight)** — favorited, ever rewatched, collection/franchise membership (deleting film 3 of a trilogy is worse than its stats suggest), seasonal content suppressed in-season.

**Operational** — which pool/disk it's on; grace period with a "leaving soon" shelf that resets on play.

## Open questions for the spec

- Scoring model shape: weighted sum with configurable weights, or tiered rules with a score only for tie-breaking?
- Where the scored snapshot persists (own SQLite in plugin data dir vs JSON).
- Whether the frontend is embedded-resource from day one or a later addition.
- Whether "downgrade candidate" is in scope for v1 or deferred.

## Suggested skills

- **`doc-coauthoring`** — primary fit for writing the spec itself.
- **`wayfinder`** — if this should be planned as decision tickets on an issue tracker rather than one document; the open questions above are decision-shaped.
- **`create-prd`** — alternative if the output should be a GitHub issue, followed by `prd-to-issues`.
- **`codebase-design`** — for the scoring-engine seam (scorer / matcher / executor want to be independently testable with no Jellyfin runtime).
- **`grilling`** — worth stress-testing the scoring model before committing to it.

## Note

`disable-model-invocation: true` was stripped from all 22 skills in `~/.claude/skills/` this session — t3 code exposes skills as `$name` with no `/` invocation path, so the flag made them unreachable.
