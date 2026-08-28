#!/usr/bin/env python3
"""Run the decided scoring model against the real library and print the ranking.

FROZEN ARTIFACT: the live implementation is Jellyfin.Plugin.Prunarr/Scoring/.
When the model changes there, port the change here before re-running, or the
"validated against the real library" claim silently stops being true.

Throwaway prototype for issue #21. Implements the model as settled in issues
#2, #4, #5, #6, #10, #11 — deliberately no deviations, so that what comes out
is a verdict on those decisions rather than on this script's improvisations.
"""

import json
import math
from collections import defaultdict
from datetime import datetime, timezone
from pathlib import Path

DATA = Path(__file__).parent / "data"
NOW = datetime.now(timezone.utc)

HALF_LIFE_DAYS = 365.0          # issue #5
FILM_STALE_DAYS = 30            # issue #5 — abandonment window, films
SERIES_STALE_DAYS = 90          # issue #5 — abandonment window, series
SHRINK_K = 3.0                  # issue #11 — prior strength
FINISHED_FRAC = 0.85            # only used for drop-off depth, not for "finished"

# Delete-direction signals. Pressure is their weighted sum over the weights that
# actually apply to a candidate kind (issue #10).
WEIGHTS = {
    "size": 30,
    "never_watched": 10,     # issue #22: absence of evidence is its own small signal
    "staleness": 20,         # only fires when at least one play exists
    "frontier_distance": 12,
    "abandonment": 12,
    "shallow_dropoff": 8,
    "low_survival": 8,       # only fires when someone actually started the show
    "reacquirable": 5,
}
# Keep signals multiply pressure down rather than subtracting (issue #10).
KEEP_MULTIPLIERS = {"favourited": 0.30}   # rewatch dropped per issue #18

CLAUSES = {
    "size": "large for this library",
    "never_watched": "never watched here \u2014 server is young" ,
    "staleness": "untouched {stale}",
    "frontier_distance": "nobody reached it",
    "abandonment": "{aband} of {starters} gave up",
    "shallow_dropoff": "viewers bailed early",
    "low_survival": "nobody got far into it",
    "reacquirable": "easy to re-download",
}


def load(name):
    return json.loads((DATA / f"{name}.json").read_text())


def parse(ts):
    if not ts:
        return None
    ts = ts.replace("Z", "+00:00")
    if "." in ts:                                   # trim sub-second to 6 digits
        head, _, tail = ts.partition(".")
        digits = "".join(c for c in tail if c.isdigit())[:6]
        rest = tail[len(digits):] if tail[len(digits):].startswith("+") else "+00:00"
        ts = f"{head}.{digits}{rest}"
    elif "+" not in ts:
        ts += "+00:00"
    try:
        return datetime.fromisoformat(ts)
    except ValueError:
        return None


def age_days(dt):
    return (NOW - dt).total_seconds() / 86400 if dt else None


def frecency(dt):
    """Issue #5: 12-month half-life. A watch last week counts 1.0, a year ago 0.5."""
    d = age_days(dt)
    return 0.0 if d is None else 0.5 ** (d / HALF_LIFE_DAYS)


def rel_size(size, median):
    """Issue #11: size needs a reference scale; the library median is it.
    0.5 at median, asymptotic to 1.0 for the very large."""
    return size / (size + median) if size and median else 0.0


def shrink(observed, n, prior):
    """Issue #11: one formula, prior comes from the level above."""
    return (n * observed + SHRINK_K * prior) / (n + SHRINK_K) if (n + SHRINK_K) else prior


def main():
    users = {u["Id"]: u["Name"] for u in load("users")}
    userstate = load("jf_userstate")
    pbr = load("pbr_activity")["results"]
    jf_series = load("jf_seriess")
    jf_eps = load("jf_episodes")
    jf_movies = load("jf_movies")
    ra_movies = load("ra_movies")
    so_series = load("so_series")
    so_files = load("so_episodefiles")

    # ---- history depth (issue #11): a global ramp, not a cold-start cliff -------
    dates = [d for d in (parse(r[0]) for r in pbr) if d]
    history_days = (max(dates) - min(dates)).total_seconds() / 86400 if dates else 0
    history_depth = min(1.0, history_days / 365.0)

    # ---- indexes ---------------------------------------------------------------
    ra_by_tmdb = {m["tmdbId"]: m for m in ra_movies if m.get("hasFile")}
    so_by_tvdb = {s["tvdbId"]: s for s in so_series}
    season_bytes = defaultdict(int)
    for f in so_files:
        season_bytes[(f["seriesId"], f["seasonNumber"])] += f.get("size") or 0

    ep_by_id = {e["Id"]: e for e in jf_eps}
    eps_by_series = defaultdict(list)
    for e in jf_eps:
        if e.get("ParentIndexNumber") and e.get("IndexNumber"):
            eps_by_series[e.get("SeriesId")].append(e)
    for lst in eps_by_series.values():                       # aired order
        lst.sort(key=lambda e: (e["ParentIndexNumber"], e["IndexNumber"]))

    # PlayDuration per (user, item) and the user's own finish rate for critic weight
    duration = defaultdict(int)
    for ts, uid, iid, _type, dur in pbr:
        duration[(uid, iid)] += int(dur or 0)

    # ---- critic weight (issue #4/#5): symmetric, from each user's finish rate ---
    finish_rate = {}
    for uid, state in userstate.items():
        started = [s for s in state.values() if s["played"] or s["positionTicks"]]
        if not started:
            continue
        finish_rate[uid] = sum(1 for s in started if s["played"]) / len(started)
    mean_finish = (sum(finish_rate.values()) / len(finish_rate)) if finish_rate else 0.5

    def critic(uid, event_is_finish):
        """Out-of-character behaviour carries the information. A reliable finisher
        bailing is damning; a serial sampler finishing is a rave."""
        fr = finish_rate.get(uid, mean_finish)
        return (fr if not event_is_finish else 1 - fr) * 2

    # ---- per-item audience rollup ---------------------------------------------
    def audience(item_ids, stale_days):
        """Returns totals and proportions over the users who touched these items."""
        starters, finishers, abandoners, mass, depths, last = set(), set(), set(), 0.0, [], None
        aband_weight = fin_weight = 0.0
        for uid, state in userstate.items():
            hit = False
            for iid in item_ids:
                s = state.get(iid)
                if not s:
                    continue
                hit = True
                lp = parse(s["lastPlayed"])
                if lp and (last is None or lp > last):
                    last = lp
                w = frecency(lp)
                mass += w
                if s["played"]:                              # issue #5: flag, full stop
                    finishers.add(uid)
                    fin_weight += w * critic(uid, True)
                elif s["positionTicks"]:
                    d = age_days(lp)
                    if d is not None and d > stale_days:
                        abandoners.add(uid)
                        aband_weight += w * critic(uid, False)
                        rt = (ep_by_id.get(iid) or {}).get("RunTimeTicks")
                        if rt:
                            depths.append(min(1.0, s["positionTicks"] / rt))
            if hit:
                starters.add(uid)
        return {
            "starters": len(starters), "finishers": len(finishers),
            "abandoners": len(abandoners), "mass": mass, "last": last,
            "aband_weight": aband_weight, "fin_weight": fin_weight,
            "depth": sorted(depths)[len(depths) // 2] if depths else None,
        }

    # ---------------------------------------------------------------------------
    candidates = []

    movie_sizes = sorted(m["sizeOnDisk"] for m in ra_by_tmdb.values() if m.get("sizeOnDisk"))
    movie_median = movie_sizes[len(movie_sizes) // 2] if movie_sizes else 1

    seen_tmdb = set()
    for jm in jf_movies:
        tmdb = (jm.get("ProviderIds") or {}).get("Tmdb")
        ra = ra_by_tmdb.get(int(tmdb)) if tmdb and str(tmdb).isdigit() else None
        if not ra:
            continue                                          # unmanaged — issue #7
        if ra["id"] in seen_tmdb:                             # key on the *arr record — issue #2
            continue
        seen_tmdb.add(ra["id"])
        a = audience([jm["Id"]], FILM_STALE_DAYS)
        fav = any(userstate[u].get(jm["Id"], {}).get("favorite") for u in userstate)
        rew = False  # rewatch dropped per issue #18
        votes = ((ra.get("ratings") or {}).get("tmdb") or {}).get("votes") or 0
        candidates.append({
            "kind": "Movie", "title": jm["Name"], "bytes": ra["sizeOnDisk"], "a": a,
            "sig": {
                "size": rel_size(ra["sizeOnDisk"], movie_median),
                # issue #22: "never watched" and "watched long ago" are different facts
                "never_watched": (history_depth if a["starters"] == 0 else 0.0),
                "staleness": (1 - frecency(a["last"])) if a["starters"] else None,
                "abandonment": min(1.0, a["aband_weight"]) * history_depth,
                "shallow_dropoff": (1 - a["depth"]) * history_depth if a["depth"] is not None else None,
                "reacquirable": votes / (votes + 2000) if votes else None,
            },
            "keep": {"favourited": fav},
        })

    # ---- series-shaped candidates ---------------------------------------------
    all_season_bytes = sorted(v for v in season_bytes.values() if v)
    season_median = all_season_bytes[len(all_season_bytes) // 2] if all_season_bytes else 1

    for js in jf_series:
        tvdb = (js.get("ProviderIds") or {}).get("Tvdb")
        so = so_by_tvdb.get(int(tvdb)) if tvdb and str(tvdb).isdigit() else None
        if not so:
            continue
        eps = eps_by_series.get(js["Id"]) or []
        if not eps:
            continue
        order = {e["Id"]: i for i, e in enumerate(eps)}       # absolute aired index

        # furthest index reached per user, and whether they're still active
        furthest, active = {}, {}
        for uid, state in userstate.items():
            best, latest = None, None
            for e in eps:
                s = state.get(e["Id"])
                if not s or not (s["played"] or s["positionTicks"]):
                    continue
                i = order[e["Id"]]
                if best is None or i > best:
                    best = i
                lp = parse(s["lastPlayed"])
                if lp and (latest is None or lp > latest):
                    latest = lp
            if best is not None:
                furthest[uid] = best
                d = age_days(latest)
                active[uid] = d is not None and d <= SERIES_STALE_DAYS

        series_a = audience([e["Id"] for e in eps], SERIES_STALE_DAYS)
        total_bytes = (so.get("statistics") or {}).get("sizeOnDisk") or 0
        fav = any(userstate[u].get(js["Id"], {}).get("favorite") for u in userstate)
        rew = False  # rewatch dropped per issue #18
        votes = (so.get("ratings") or {}).get("votes") or 0

        survival = (max(furthest.values()) + 1) / len(eps) if furthest else 0.0
        base = {
            "never_watched": (history_depth if not furthest else 0.0) or None,
            "staleness": (1 - frecency(series_a["last"])) if furthest else None,
            "abandonment": min(1.0, series_a["aband_weight"]) * history_depth,
            "shallow_dropoff": ((1 - series_a["depth"]) * history_depth
                                if series_a["depth"] is not None else None),
            "low_survival": ((1 - survival) * history_depth) if furthest else None,
            "reacquirable": votes / (votes + 2000) if votes else None,
        }

        # Whole-series candidate: the cut covers everything (issue #2)
        everyone_done = furthest and all(
            i >= len(eps) - 1 for i in furthest.values()) and not any(active.values())
        if (not furthest) or everyone_done:
            candidates.append({
                "kind": "Series", "title": js["Name"], "bytes": total_bytes,
                "a": series_a,
                "sig": dict(base, size=rel_size(total_bytes, season_median * 3)),
                "keep": {"favourited": fav},
            })
            continue

        # Leading cut: one Season candidate per season past the frontier (issue #2)
        frontier = max(furthest.values())
        frontier_season = eps[frontier]["ParentIndexNumber"]
        seasons = sorted({e["ParentIndexNumber"] for e in eps
                          if e["ParentIndexNumber"] and e["ParentIndexNumber"] > frontier_season})
        for sn in seasons:
            b = season_bytes.get((so["id"], sn), 0)
            if not b:
                continue
            candidates.append({
                "kind": "Season", "title": f"{js['Name']} — S{sn}", "bytes": b,
                "a": series_a,
                "sig": dict(base,
                            size=rel_size(b, season_median),
                            frontier_distance=min(1.0, (sn - frontier_season) / 5)),
                "keep": {"favourited": fav},
            })

        # Trailing cut: behind the least-advanced *active* viewer (issue #2)
        act = [furthest[u] for u, on in active.items() if on]
        if act:
            bound = min(act)
            behind = [e for e in eps[:bound] if e.get("ParentIndexNumber")]
            b = sum(season_bytes.get((so["id"], sn), 0) * 0 for sn in [])  # per-episode below
            files_by_key = defaultdict(int)
            for f in so_files:
                files_by_key[(f["seriesId"], f["seasonNumber"])] += 0
            b = int(total_bytes * (len(behind) / len(eps))) if eps else 0
            if b:
                candidates.append({
                    "kind": "EpisodeRange",
                    "title": f"{js['Name']} — behind viewer (first {len(behind)} eps)",
                    "bytes": b, "a": series_a,
                    "sig": dict(base, size=rel_size(b, season_median)),
                    "keep": {"favourited": fav},
                })

    # ---- score (issue #10) -----------------------------------------------------
    for c in candidates:
        applicable = {k: v for k, v in c["sig"].items() if v is not None}
        max_pressure = sum(WEIGHTS[k] for k in applicable) or 1
        contrib = {k: WEIGHTS[k] * v for k, v in applicable.items()}
        pressure = sum(contrib.values()) / max_pressure * 100
        mult = 1.0
        for k, on in c["keep"].items():
            if on:
                mult *= KEEP_MULTIPLIERS[k]
        c["contrib"] = contrib
        c["pressure"] = pressure
        c["score"] = pressure * mult
        c["mult"] = mult

        top = sorted(contrib.items(), key=lambda kv: -kv[1])[:2]
        stale = c["a"]["last"]
        parts = []
        for k, _ in top:
            parts.append(CLAUSES[k].format(
                stale=(f"{int(age_days(stale))}d" if stale else "ever"),
                aband=c["a"]["abandoners"], starters=c["a"]["starters"]))
        c["why"] = ", and ".join(parts)

    candidates.sort(key=lambda c: -c["score"])
    return candidates, history_days, history_depth, users, userstate


if __name__ == "__main__":
    cands, hd, hdepth, users, userstate = main()
    tb = lambda n: f"{n/2**40:.2f} TiB" if n > 2**40 else f"{n/2**30:.1f} GB"
    print(f"history: {hd:.0f} days  →  history_depth multiplier {hdepth:.2f}")
    print(f"candidates: {len(cands)}   total {tb(sum(c['bytes'] for c in cands))}\n")
    by_kind = defaultdict(int)
    for c in cands:
        by_kind[c["kind"]] += 1
    print("  by kind:", dict(by_kind), "\n")
    print(f"{'#':>3} {'score':>5} {'kind':<12} {'title':<52} {'size':>9}  why")
    print("-" * 130)
    for i, c in enumerate(cands[:50], 1):
        m = "" if c["mult"] == 1 else f"  ×{c['mult']:.2f}"
        print(f"{i:>3} {c['score']:5.1f} {c['kind']:<12} {c['title'][:50]:<52} {tb(c['bytes']):>9}  {c['why']}{m}")
