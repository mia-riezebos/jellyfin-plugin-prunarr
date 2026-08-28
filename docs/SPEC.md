> **Pre-wayfinder draft.** Written before the Prunarr v1 map existed. Useful raw material,
> **not authoritative** — every decision in here is up for grabs and belongs to a map ticket.
> Delete this file when the PRD lands.

# Prunarr — Specification

**Status:** draft v1 · **Owner:** Mia · **Last updated:** 2026-08-14

A Jellyfin plugin that **ranks deletion candidates** instead of matching a rule and deleting.

---

## 1. Why this exists

Every existing tool in this space — Maintainerr, Jellysweep, Janitorr, shemanaev's Media Cleaner — is
rule-match-and-delete: *"unwatched for 90 days AND not favorited → delete"*. None of them score and
sort. That is a meaningful difference, not a cosmetic one:

- A rule gives you a **set**. A score gives you an **order**, so "free 500 GB" becomes a well-defined
  operation instead of "widen the rule until enough matches fall out".
- A rule can only encode *staleness*. Nothing in the existing tools measures **whether the content is
  any good** — whether people started it, finished it, or bailed 12 minutes in. That signal is sitting
  unused in every Jellyfin install.
- Because nobody measures retention, nobody can do the obvious payoff: **prune a series to its watched
  frontier**. Everyone quit the 10-season show at S1E3 → delete S2–S10, reclaim ~95% of the bytes, show
  stays browsable.

Prunarr's thesis: *the ranking is the product*. Deletion is just the last 5% of the code.

### Non-goals

- Not a general library-management tool. It ranks and (optionally) executes deletions. Nothing else.
- Not a replacement for *arr. All destructive work goes through Radarr/Sonarr.
- Not a multi-tenant / hosted product. One Jellyfin server, one admin.

---

## 2. Glossary

| Term | Meaning |
|---|---|
| **Candidate** | A unit that can be scored and deleted. One of: `Movie`, `Season`, `EpisodeRange`, `DuplicateEdition`. Not "a series" — series are never a delete unit. |
| **Cohort** | The set of candidates of one kind within one library, used as the normalization population for percentile ranks. |
| **Signal** | One measurable input (e.g. `RetentionCost`, `CompletionRate`). Normalized to `[0,1]` where 1 = "delete me". |
| **Gate** | A boolean veto evaluated before scoring. Produces `Eligible` / `Blocked(reason)` / `Unmanaged`. |
| **Score** | 0–100. Higher = better delete candidate. Weighted sum of normalized signals. |
| **Frontier** | For a series: the furthest episode any user has reached. Everything past it is prunable. |
| **Shelf** | The "leaving soon" grace state. Time-boxed; any playback resets it. |
| **Plan** | A frozen, reviewed list of actions with rendered HTTP calls. The only thing the executor accepts. |
| **Unmanaged** | A Jellyfin item with no matching *arr record. Visible, scored, but not actionable. |
| **Reclaim-now vs reclaim-later** | Bytes freed immediately vs bytes parked in *arr's Recycle Bin until its cleanup interval. |

---

## 3. Architecture

### 3.1 In-server C# plugin, not a standalone service

Nearly every input is already in-process:

| Input | Source |
|---|---|
| played / playcount / resume position / last played / favorite | `IUserDataManager.GetUserData(user, item)` |
| size on disk, runtime, date added, tags, collections, hierarchy | `ILibraryManager.GetItemList(InternalItemsQuery)` — size is cached from the library scan, so no filesystem walk |
| users and their library access | `IUserManager.Users` + `user.Policy.EnabledFolders` |
| true watch duration | `playback_reporting.db`, opened **read-only** off the server data dir |

A standalone service pays an HTTP round trip for all of it and **cannot reach the Playback Reporting
DB at all**. That alone settles it.

### 3.2 Components and seams

The scoring engine must be testable with no Jellyfin runtime. That means the pure core takes plain
records, never `BaseItem`.

```
IScheduledTask (nightly)
        │
        ▼
  SnapshotCollector ──────────► MediaSnapshot[]   (pure records, zero MediaBrowser.* types)
   (ILibraryManager,                  │
    IUserDataManager,                 │
    IUserManager,                     ▼
    PlaybackReportingReader)      ArrMatcher ────► MatchedSnapshot[]   (+ arr ids, file ids, sizes)
                                  (IArrClient[])       │
                                                       ▼
                                                    Scorer  ────────► ScoredCandidate[]   ← PURE
                                                       │
                                                       ▼
                                                   CandidateStore  (SQLite, plugin data dir)
                                                       │
                                    ┌──────────────────┴──────────────────┐
                                    ▼                                     ▼
                              PrunarrController                     PlanBuilder  ← PURE
                              (REST, RequiresElevation)                   │
                                    │                                     ▼
                                    └───────────────────────────►  PlanExecutor
                                                                  (the ONLY component
                                                                   with side effects)
```

**Purity contract** — `Scorer` and `PlanBuilder` are deterministic functions over records. No clock
(time is passed in as `asOf`), no I/O, no Jellyfin types. This is what makes the scoring model
reviewable and unit-testable, which matters more here than anywhere else in the plugin because the
scoring model is the thing we will iterate on for years.

**Assembly layout:** single plugin assembly. The pure code lives under `Scoring/` and `Planning/` and
is enforced by convention (zero `using MediaBrowser.*` in those folders) plus a test project that
constructs inputs by hand. A second assembly would buy nothing and would have to be listed in
`build.yaml` artifacts and shipped alongside. Split only if the convention starts leaking.

### 3.3 Scheduling

`IScheduledTask` for the nightly scan, default trigger 04:00 daily. The usual "Jellyfin's scheduler is
inefficient" objection doesn't apply: this is ~N_items × N_users in-memory lookups plus a handful of
SQLite queries — single-digit seconds on a large library, not a library scan. `IHostedService` via
`IPluginServiceRegistrator` is the escape hatch if measurement ever says otherwise.

The task also runs on demand via `POST /Prunarr/Scans`.

### 3.4 API and UI

The plugin exposes its own attribute-routed `ControllerBase` endpoints under `/Prunarr`, all
`[Authorize(Policy = "RequiresElevation")]`. Any external UI authenticates with an ordinary Jellyfin
API key — no second credential to manage.

The UI is a real frontend bundle shipped as an embedded resource and served as the config page. See
§11 for the v1 sequencing (API first, plain page, SPA in M4).

### 3.5 ABI fragility — the known sharp edge

Jellyfin plugins break across 10.x minors; `IPluginServiceRegistrator` is especially fragile
(jellyfin#13191). Mitigations:

- Pin `targetAbi` in `build.yaml` and the `Jellyfin.Controller` / `Jellyfin.Model` package versions to
  the **exact** running server version. A mismatch shows the plugin as `NotSupported`.
- Expect a rebuild per Jellyfin minor. Ship a per-ABI release lane rather than pretending one build
  spans versions.
- Keep the Jellyfin-coupled surface small and in one place (`Collectors/`, `Plugin.cs`,
  `Api/`). Everything else should survive an ABI bump untouched.
- The template as cloned is internally inconsistent (`csproj` says `net9.0`, `build.yaml` says
  `net8.0` / abi `10.9.0.0`, README says `10.11.3`). M0 resolves this against the live server.

---

## 4. Signals

Every signal normalizes to `[0,1]` where **1 means "delete me"**. Normalization is **percentile rank
within cohort** unless stated otherwise — self-calibrating, immune to library-size variance, and it
makes weights comparable across signals.

### 4.1 Cost of retention

| Signal | Definition | Notes |
|---|---|---|
| `RetentionCost` | `SizeBytes / (TotalPlays + 0.5)` → GB-per-play, percentile-ranked | **The single best ranking metric.** For `Season`, sum across its episodes. |
| `SizeRank` | `SizeBytes` percentile-ranked | Small independent weight; breaks ties toward reclaiming more. |
| `BitrateOverkill` | `bitrate / p50(bitrate of cohort at same resolution)` | **Not a delete signal.** Flagged only; drives the deferred downgrade action (§14). |
| `DuplicateEdition` | Same provider ID present in >1 *arr instance, or >1 media source in Jellyfin | Generates its own `DuplicateEdition` candidate; the lower-value edition is the candidate, not the title. |

### 4.2 Audience verdict

The differentiator. This is the only group that measures whether the content is *good*.

Definitions, per candidate:

- `usersWithAccess` — enabled users whose policy grants the containing library.
- **started** by user *u* — any play event exists (`PlayCount > 0` or a Playback Reporting row).
- **finished** by user *u* — `Played == true` **or** `PlaybackPositionTicks / RunTimeTicks ≥ 0.85`
  **or** `Σ PlayDuration / RuntimeSeconds ≥ 0.85`.
- **abandoned** by user *u* — `PlaybackPositionTicks > 0 && !Played && (asOf − LastPlayedDate) > 30d`.

| Signal | Definition | Direction |
|---|---|---|
| `StartRate` | `starters / usersWithAccess` | inverted (low starts → delete) |
| `CompletionRate` | `finishers / starters` | inverted |
| `DropOffDepth` | `median(furthestFraction)` over abandoners | inverted — bailing at 20% is a much harsher review than bailing at 80% |
| `SeriesSurvival` | `median(furthestEpisodeIndex) / totalEpisodes` over starters | inverted; series only |

**Gotchas, each with its handling:**

| Gotcha | Handling |
|---|---|
| Credits inflate the tail — nobody watches the last 6% | `≥ 0.85` counts as finished. |
| "Fell asleep" is indistinguishable from "abandoned" on day one | Abandonment requires `LastPlayedDate` older than 30d (`AbandonmentGraceDays`). |
| Marking watched manually zeroes the resume position with zero `PlayDuration` | If Playback Reporting is available and `Played == true` while `Σ PlayDuration < 0.1 × runtime`, exclude that user from **both** retention numerator and denominator. They didn't watch it. |
| Rewatchers inflate `PlayCount` without touching retention | All retention metrics count **distinct users**, never plays. `PlayCount` only feeds the rewatch keep-signal. |
| One user bouncing shouldn't condemn a show | **Confidence shrinkage**, below. |

**Confidence shrinkage.** With `n = starters` and `k = ConfidencePriorStrength` (default 3):

```
shrunk(signal) = (n·observed + k·cohortMedian) / (n + k)
```

Shrinking toward the **cohort median**, not toward zero, is deliberate: a title nobody has touched
should land mid-pack on audience verdict and be ranked by cost and staleness instead — not be
flattered into looking like a keep.

### 4.3 Recency and intent

| Signal | Definition |
|---|---|
| `Staleness` | `asOf − max(LastPlayedDate over users)`, percentile-ranked |
| `Abandoned` | Any user abandoned it (per §4.2). **A stronger delete signal than never-touched** — someone tried it and rejected it. |
| `NeverPlayedSinceAdded` | `DateCreated` older than `NeverPlayedDays` (default 120) with zero plays. The "requested and forgot" pile. Crossing this with the Jellyseerr requester is v2 (§14). |

### 4.4 Re-acquirability

| Signal | Definition |
|---|---|
| `Reacquirable` | Has usable provider IDs **and** an active *arr match → can be re-added with one click. Raises the score slightly: a cheap mistake is a smaller mistake. |
| `StillSeeding` | Hardlink count `> 1` on the item's file. **Gate, not signal** (§5) — deleting reclaims literally zero bytes. |
| `StreamingElsewhere` | JustWatch availability. Deferred to v2. |

### 4.5 Keep-signals (negative weight)

| Signal | Definition |
|---|---|
| `Favorited` | Any user has `IsFavorite`. **Gate by default**, downgradeable to a heavy negative weight in config. |
| `Rewatched` | Any user has `PlayCount ≥ 2`. Strong keep. |
| `FranchiseMember` | Belongs to a collection with retained siblings. Deleting film 3 of a trilogy is worse than its own stats suggest. |
| `InSeason` | Seasonal content (tag/date heuristic, e.g. Christmas titles in December) — score suppressed for the in-season window. |

### 4.6 Operational

Filters and state, not scores: pool/disk assignment (which physical volume the file is on, so
"free 200 GB on the array" targets the right items), and the **shelf** state machine (§8.4).

---

## 5. Gates

Gates run **before** scoring and produce eligibility. A blocked candidate is still scored and still
shown — silently omitting things is how tools lose trust — but cannot enter a plan.

| Gate | Result | Default |
|---|---|---|
| No *arr match | `Unmanaged` | always on |
| Favorited by any user | `Blocked(favorited)` | on |
| Hardlink count > 1 | `Blocked(seeding)` | on |
| Played within `MinIdleDays` (default 30) | `Blocked(recent)` | on |
| Added within `MinAgeDays` (default 60) | `Blocked(too-new)` | on |
| Library / tag on the exclusion list | `Blocked(excluded)` | configurable |
| On the shelf, timer not expired | `Blocked(shelved)` | on |
| Currently playing | `Blocked(in-use)` | on |

**Unmanaged is a first-class bucket, not an omission.** Hand-imported and pre-*arr media can't be
deleted through this path at all. It gets its own view — *"unmanaged — handle manually"* — with sizes
and scores, so the admin knows what Prunarr can't reach.

---

## 6. The scoring model

**Decision: weighted sum over normalized signals, with hard gates in front. Not tiered rules.**

Tiered rules with a tie-break score are just rule-match-and-delete with extra steps — they reintroduce
exactly the thing this plugin exists to replace. The absolutes that *do* deserve rule treatment
(favorited, seeding, too new) are gates, which is the honest place for them.

Weights are expressed as **points, summing to 100 at maximum**, not as abstract multipliers:

```
score = Σ over signals:  weight_i × normalized_i × confidence_i        →  clamped to [0, 100]
```

Points make the config legible. "Retention cost is worth 30 points" is a sentence an admin can reason
about; "retention cost has weight 1.7" is not.

**Default weights** (v1 starting point, all configurable):

| Signal | Points |
|---|---:|
| `RetentionCost` | 30 |
| `CompletionRate` (inverted) | 15 |
| `StartRate` (inverted) | 10 |
| `DropOffDepth` (inverted) | 8 |
| `SeriesSurvival` (inverted, series only) | 8 |
| `Staleness` | 15 |
| `Abandoned` | 8 |
| `NeverPlayedSinceAdded` | 5 |
| `SizeRank` | 5 |
| `Reacquirable` | 3 |
| `Rewatched` | −20 |
| `FranchiseMember` | −8 |
| `InSeason` | −15 |

**Explainability is a hard requirement.** A weighted sum is opaque unless every score carries its
breakdown. `GET /Prunarr/Candidates/{id}` returns the per-signal contribution, and the UI renders it
as a sentence:

> **82** — 14 GB for 1 play *(+29)*, nobody finished it *(+15)*, untouched 14 months *(+15)*,
> 3 of 4 viewers bailed before 25% *(+8)*, part of a collection *(−8)*.

If a score can't be explained in one line, the model is wrong, not the explanation.

### 6.1 Prune to the watched frontier

The payoff of the retention work, and the thing no existing tool does.

```
frontier      = max over users of (furthest episode index reached, aired order)
keepThrough   = the season containing `frontier`
candidates    = every season strictly after keepThrough
```

`max` over users, not median: the safe bound is the most-advanced viewer, not the typical one.

Preconditions before a frontier prune is offered:

- Series available ≥ `SeriesMinAgeDays` (default 90) — new shows haven't had time to be watched.
- No play anywhere in the series within `SeriesIdleDays` (default 90).
- Series is not currently airing (Sonarr `series.status != continuing`), unless overridden.

Execution maps directly onto Sonarr's bulk episode-file delete plus per-season unmonitor (§7.3). The
series, its metadata, and its early seasons all stay in the library — it remains browsable and
re-grabbable per season.

---

## 7. *arr integration

### 7.1 Deletion goes through the *arr APIs, never the filesystem

This preserves *arr's Recycle Bin, which is a free N-day undo window for zero code. Writing our own
trash directory would be strictly worse and duplicative.

**Recycle Bin caveat, surfaced in the UI:** the bin *defers* space reclamation to its cleanup
interval. Report the two numbers separately — **"reclaims 12 GB now / 340 GB after bin cleanup"** —
and never sum them into one reassuring figure. Bypassing the bin is permitted only in the explicit
disk-pressure path, and only with a confirmation that says so.

### 7.2 Matching — the hard part

Jellyfin → *arr matching is **by provider ID only**: `Tmdb`/`Imdb` → Radarr, `Tvdb` → Sonarr.

**Never paths.** Jellyfin and *arr see different mount points under k8s, and path-mapping config is a
permanent tax that breaks on every infra change.

At scan time, pull and cache the full lists per instance (`GET /api/v3/movie`,
`GET /api/v3/series` + `GET /api/v3/episodefile?seriesId=`), then join in memory by provider ID.

Three consequences fall out:

1. **Unmatched = untouchable** → the `Unmanaged` bucket (§5).
2. **Multi-instance** is the normal case (radarr + radarr-4k, sonarr + sonarr-anime). Config is a
   *list* of instances; one Jellyfin item may map into several. A multi-match is also how
   `DuplicateEdition` is detected — and it means the executor must be told *which* edition to act on,
   never "all matches" by default.
3. **Hardlinks.** Files hardlinked into a torrent client's download dir free nothing until seeding
   stops. Show **"reclaims 0 GB — still seeding"** rather than a phantom number.

**Hardlink detection detail:** `stat` the path **Jellyfin** knows (`BaseItem.Path`), not the path *arr
reports — same inode, and it's the one path guaranteed to resolve inside our own container. .NET
exposes no link count, so this is a guarded P/Invoke to `stat(2)` on Unix. On Windows or on failure,
report `Unknown` — flagged in the UI, non-blocking. A torrent-client API integration is the v2
fallback (§14).

### 7.3 Actions

Default action is *drop the bytes, keep the record*:

| | Radarr | Sonarr |
|---|---|---|
| Delete file | `DELETE /api/v3/moviefile/{id}` | `DELETE /api/v3/episodefile/bulk` (body `{episodeFileIds: []}`) |
| Stop re-grab | `PUT /api/v3/movie/{id}` → `monitored: false` | `PUT /api/v3/series/{id}` → `seasons[].monitored: false` |

**Unmonitoring is mandatory, not optional.** Delete a monitored item and *arr re-grabs it within the
hour — the plugin would be a bandwidth amplifier instead of a space reclaimer. The two calls are one
atomic action in the plan; unmonitor first, then delete, so a failure between them leaves a monitored
file (harmless) rather than an unmonitored hole that gets re-grabbed anyway.

**Full removal** (`DELETE /api/v3/movie/{id}?deleteFiles=true&addImportExclusion=true`) is a second,
rarer action. Tie the exclusion flag to the *reason*:

- Space pressure → **no** exclusion. It should stay re-addable; we deleted it for room, not for cause.
- Retention verdict → **exclusion on**. Nobody watched it; don't let it come back.

⚠️ *arr query-parameter naming has drifted across v3 point releases. M2 verifies every parameter
against the live instances before the executor is written; the plan renderer's literal HTTP output
(§8.1) is what makes this checkable.

---

## 8. Execution and safety rails

### 8.1 Dry run by default, rendering literal HTTP calls

The default for every run is dry. A dry run renders the **exact HTTP requests** that would be issued —
method, URL, body — not a prose summary. This doubles as the verification mechanism for §7.3's
parameter drift and as the audit format.

### 8.2 Blast radius cap

Every run is capped on **both** axes: `MaxItemsPerRun` (default 25) and `MaxGigabytesPerRun` (default
500). Items alone doesn't bound damage (25 4K remuxes is 2 TB); GB alone doesn't either (800 episodes
of a sitcom is 200 GB). Hitting a cap truncates the plan and says so explicitly — a silently
truncated plan reads as "that's everything" when it isn't.

### 8.3 Re-verify at execution time

Between the nightly scan and the click, someone may have watched it. Before each action the executor
re-reads live user data and re-evaluates the gates. Anything that changed **drops out of the plan and
is reported as dropped**, with the reason. A plan is a proposal, never a commitment.

### 8.4 Ordering

```
1. unmonitor in *arr
2. delete file(s) in *arr        ← Recycle Bin catches it
3. ILibraryManager.DeleteItem(item, DeleteFileLocation = false)
```

Never the reverse. Deleting from Jellyfin first, then failing at the *arr call, leaves a file on disk
that Jellyfin no longer knows about — invisible, unreclaimed, and only findable by hand. Failing at
step 3 instead leaves a recoverable ghost entry that the next library scan cleans up.

*(Alternative considered: skip step 3 entirely and let the next library scan notice the missing file.
Less code and strictly safer, but leaves ghost entries visible to users for up to a day. Kept as a
config flag, `CleanupMode = DeleteItem | AwaitScan`, defaulting to `DeleteItem`.)*

### 8.5 Shelf ("leaving soon")

```
None ──(enters plan with grace enabled)──► Shelved(until = asOf + ShelfDays)
Shelved ──(any playback event)──► None          # a play is a veto
Shelved ──(timer expires)──► Actionable ──(executed)──► Executed
```

`ShelfDays` default 14. The shelf is the humane version of a blast-radius cap: it gives the household
a chance to object before anything is destroyed. Optionally surfaced as a real Jellyfin collection via
`ICollectionManager` so users can browse what's about to go (v1.1).

### 8.6 Audit log

Append-only JSONL in the plugin data dir (`prunarr-audit.jsonl`), one record per action, mirrored into
the `action_log` table for querying. Records: timestamp, candidate identity, score and full signal
breakdown *at execution time*, rendered HTTP calls, responses, bytes claimed, and outcome. Append-only
JSONL specifically so it survives a corrupt DB and can be read with `grep`.

---

## 9. Persistence

**Decision: own SQLite database (`prunarr.db`) in the plugin data folder. Not JSON.**

The working set is N_items × N_users signal rows plus historical scans; JSON means rewriting the whole
file on every incremental change, and the UI needs server-side sort/filter/paginate over the ranked
list — which is a query, not a file read.

| Table | Purpose |
|---|---|
| `scan` | One row per scan: started, finished, item counts, config hash |
| `candidate` | Per scan × candidate: kind, jellyfin id, score, eligibility, size, reclaim-now/later |
| `signal_value` | Per candidate × signal: raw, normalized, weighted contribution — this is what makes §6's explanation renderable |
| `arr_cache` | Cached *arr lists per instance, with fetch timestamp |
| `shelf` | Shelf state machine (§8.5), survives scans |
| `action_log` | Mirror of the audit JSONL |
| `schema_version` | Migrations |

Use the `Microsoft.Data.Sqlite` version the server already ships rather than adding a divergent
`PackageReference` — plugins shipping duplicate assemblies of something the host already loaded is a
recurring source of load failures. Verify in M0.

**Playback Reporting DB** is opened separately, **read-only** (`Mode=ReadOnly`, `PRAGMA query_only`),
from the server data dir (path auto-detected, overridable in config). If the Playback Reporting plugin
isn't installed, degrade gracefully to `IUserDataManager`-only signals and show a persistent banner:
retention confidence is materially lower without it, and the admin should know which mode they're in.

---

## 10. REST API

All routes under `/Prunarr`, `[ApiController]`, `[Authorize(Policy = "RequiresElevation")]`.

| Method | Route | Purpose |
|---|---|---|
| `GET` | `/Prunarr/Scans` | Scan history |
| `POST` | `/Prunarr/Scans` | Trigger a scan now |
| `GET` | `/Prunarr/Candidates` | Ranked list. Query: `libraryId`, `kind`, `eligibility`, `minScore`, `sort`, `limit`, `offset` |
| `GET` | `/Prunarr/Candidates/{id}` | Full signal breakdown + the HTTP calls that would be issued |
| `POST` | `/Prunarr/Plans` | Build a plan from an explicit selection **or** from a target (`freeBytes`, `libraryId`) |
| `GET` | `/Prunarr/Plans/{id}` | Dry-run rendering |
| `POST` | `/Prunarr/Plans/{id}/Execute` | Execute. Body carries an explicit `dryRun` — no implicit default at this layer |
| `GET` | `/Prunarr/Audit` | Action history |
| `GET` | `/Prunarr/Config` | Config **with API keys masked** |
| `POST` | `/Prunarr/Instances/Test` | Connectivity + version check per *arr instance |

**`GET /Prunarr/Config` must never return *arr API keys.** They live in the plugin config XML in
plaintext (Jellyfin has no secret store), so the API is the one boundary where we can avoid handing
them out. Return a masked value; accept writes normally.

---

## 11. Configuration

```
ArrInstances[]        { Kind: Radarr|Sonarr, Name, BaseUrl, ApiKey, Enabled }
Weights               { per-signal points, §6 }
Gates                 { FavoriteBlocks, SeedingBlocks, MinIdleDays, MinAgeDays,
                        AbandonmentGraceDays, ExcludedLibraryIds, ExcludedTags }
Series                { SeriesMinAgeDays, SeriesIdleDays, AllowAiringSeries }
Limits                { MaxItemsPerRun, MaxGigabytesPerRun, DryRunDefault = true }
Shelf                 { Enabled, ShelfDays, PublishCollection }
Scoring               { ConfidencePriorStrength, FinishedThreshold = 0.85 }
Cleanup               { CleanupMode: DeleteItem | AwaitScan, BypassRecycleBinOnPressure = false }
PlaybackReportingPath (auto-detected, overridable)
```

---

## 12. Milestones

Each milestone ends at something verifiable, and destructive capability arrives last.

| | Scope | Done when |
|---|---|---|
| **M0** | Scaffold: `Template` → `Prunarr` across sln/csproj/namespaces, new GUID, `build.yaml` (name, guid, targetAbi, framework), resolve the net8/net9/ABI inconsistency against the live server, CI green, test project | Plugin loads on the live server and shows an empty config page |
| **M1** | Read path: collectors, snapshot records, Playback Reporting reader, scorer, store, scheduled task, `GET /Candidates`. Movies + seasons. No *arr, no deletion | The ranked list is inspectable over the API and the numbers are defensible against a hand-check of 10 titles |
| **M2** | *arr matching: instance config, provider-ID join, unmanaged bucket, multi-instance, hardlink stat, plan builder, **dry-run rendering only**. Verify every *arr endpoint and parameter against the live instances | A rendered plan's HTTP calls can be replayed by hand with curl and do the right thing |
| **M3** | Executor: ordering, re-verify, blast radius, shelf, audit log. Frontier pruning execution | First real deletion, recovered from the Recycle Bin as a test |
| **M4** | Frontend bundle as embedded resource: ranked table, score explanation, plan review, unmanaged view, reclaim-now/later split | The API is no longer the primary interface |

**Frontend sequencing decision:** API first, plain config page through M1–M3, real SPA in M4. The
ranked review table *is* the product and deserves a real frontend, but shipping the scoring engine
behind a half-built UI delays the only part that's hard to get right. The API contract is the thing
that has to be stable early; the UI can follow it.

---

## 13. Risks

| Risk | Mitigation |
|---|---|
| **ABI churn across Jellyfin 10.x** (jellyfin#13191) | Pin exact versions, small coupled surface, per-ABI release lane, expect a rebuild per minor |
| **Playback Reporting schema drift** | Read-only, defensive column mapping, graceful degradation to `IUserDataManager`-only with a visible banner |
| ***arr v3 parameter drift** | M2 verifies against live instances; dry-run renders literal calls so drift is visible before it's destructive |
| **Hardlink detection is P/Invoke and Unix-only** | `Unknown` is a first-class state, flagged not hidden; torrent-client API as v2 fallback |
| **Recycle Bin defers reclamation** | Two separate numbers in the UI, never summed |
| **API keys in plaintext config XML** | No secret store exists in Jellyfin; mask on read via the API, document the file-permission expectation |
| **Scan cost on very large libraries** | Measure in M1; `IHostedService` is the escape hatch |
| **The scoring model is wrong in ways we can't see yet** | Explainable-by-construction scores, configurable weights, an audit log that records the breakdown at execution time so bad calls are diagnosable after the fact |

---

## 14. Deferred

| Item | Why deferred |
|---|---|
| **Downgrade candidates** (bitrate overkill → re-grab at lower quality) | Different action, different risk profile, shares nothing with the delete executor. The *signal* is computed in v1 and flagged in the UI; the action waits for v2. |
| JustWatch "streaming elsewhere" | External dependency, rate limits, no local data |
| Jellyseerr requester cross-reference | Needs a fourth integration; the `NeverPlayedSinceAdded` signal already finds most of the pile |
| Torrent-client API for seeding state | P/Invoke `stat` covers the deployment target |
| "Leaving soon" as a real Jellyfin collection | v1.1 — cheap, but wants the shelf state machine settled first |

---

## 15. Decisions taken in this document

Recorded because they were open going in, and all four are reversible:

1. **Weighted sum + gates**, not tiered rules — tiered rules are the thing we're replacing.
2. **Own SQLite**, not JSON — the UI needs queries, and the working set is per-item × per-user.
3. **API first, SPA in M4** — the API contract must stabilize early; the UI follows it.
4. **Downgrade deferred to v2** — signal in v1, action later.

## 16. To verify against the live server before implementing

Asserted from memory in this document; check each in M0/M1 rather than trusting it:

- `BaseItem.Size` is populated from the library scan for the target ABI (the no-filesystem-walk claim
  rests entirely on this).
- `ILibraryManager.DeleteItem` signature and the exact `DeleteOptions` flag for "don't touch the file".
- `Policies.RequiresElevation` — the constant lives in a Jellyfin.Server namespace, so the literal
  string `"RequiresElevation"` is likely the correct form for a plugin.
- The `Microsoft.Data.Sqlite` version the server already loads.
- `playback_reporting.db` path and `PlaybackActivity` column names on the installed version.
- Every *arr endpoint and query parameter in §7.3.
