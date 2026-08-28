#!/usr/bin/env python3
"""Pull everything the scoring model needs into prototype/data/ as raw JSON.

Throwaway. Not shipped with the plugin — this exists to answer issue #21,
"does the scoring model actually produce a ranking Mia would act on".

Radarr and Sonarr sit behind Authentik and 302 regardless of API key, so this
expects `kubectl -n media port-forward` to be running (see run.sh).
"""

import json
import os
import sys
import urllib.error
import urllib.request
from pathlib import Path

DATA = Path(__file__).parent / "data"

JF = os.environ["JF_URL"].rstrip("/")
JFK = os.environ["JF_KEY"]
RA = os.environ["RA_URL"].rstrip("/")
RAK = os.environ["RA_KEY"]
SO = os.environ["SO_URL"].rstrip("/")
SOK = os.environ["SO_KEY"]


def get(url, headers, tries=3):
    for attempt in range(tries):
        try:
            req = urllib.request.Request(url, headers=headers)
            with urllib.request.urlopen(req, timeout=120) as r:
                return json.loads(r.read())
        except (urllib.error.URLError, TimeoutError, json.JSONDecodeError):
            if attempt == tries - 1:
                raise
    return None


def jf(path):
    return get(f"{JF}{path}", {"X-Emby-Token": JFK})


def paged(path, page=1000):
    """Jellyfin resets the connection on very large single responses."""
    out, start = [], 0
    while True:
        batch = jf(f"{path}&StartIndex={start}&Limit={page}")["Items"]
        out += batch
        if len(batch) < page:
            return out
        start += page


def arr(base, key, path):
    return get(f"{base}/api/v3{path}", {"X-Api-Key": key})


def pbr_query(sql):
    """Playback Reporting exposes arbitrary SQL over HTTP, which is how we read
    PlaybackActivity without touching the server's filesystem."""
    body = json.dumps({"CustomQueryString": sql, "ReplaceUserId": False}).encode()
    req = urllib.request.Request(
        f"{JF}/user_usage_stats/submit_custom_query",
        data=body,
        headers={"X-Emby-Token": JFK, "Content-Type": "application/json"},
    )
    with urllib.request.urlopen(req, timeout=120) as r:
        return json.loads(r.read())


def dump(name, obj):
    DATA.mkdir(exist_ok=True)
    (DATA / f"{name}.json").write_text(json.dumps(obj))
    n = len(obj) if isinstance(obj, list) else "—"
    print(f"  {name:22} {n}")


def main():
    print("jellyfin")
    users = jf("/Users")
    dump("users", users)

    # Library items. ProviderIds carry the *arr join key. Sizes deliberately come
    # from *arr (issue #7), so MediaSources is omitted — it dominates the payload
    # and large responses get reset mid-stream.
    fields = "ProviderIds,DateCreated,RunTimeTicks,ParentIndexNumber,IndexNumber,SeriesId"
    for kind in ("Movie", "Series", "Season", "Episode"):
        dump(f"jf_{kind.lower()}s", paged(f"/Items?Recursive=true&IncludeItemTypes={kind}&Fields={fields}"))

    # Per-user watch state. Fetching every item for every user is 16 x 7735 rows of
    # mostly-empty UserData; filtering to items that actually carry a signal keeps it
    # small. Anything absent means "this user never touched it", which is itself the
    # signal we want.
    print("jellyfin per-user state")
    per_user = {}
    for u in users:
        uid, name = u["Id"], u["Name"]
        acc = {}
        for filt in ("IsPlayed", "IsResumable", "IsFavorite"):
            got = paged(
                f"/Users/{uid}/Items?Recursive=true&IncludeItemTypes=Movie,Episode,Series"
                f"&Filters={filt}&Fields=UserDataPlayCount,UserDataLastPlayedDate"
            )
            for it in got:
                ud = it.get("UserData") or {}
                acc[it["Id"]] = {
                    "played": ud.get("Played", False),
                    "playCount": ud.get("PlayCount", 0),
                    "lastPlayed": ud.get("LastPlayedDate"),
                    "positionTicks": ud.get("PlaybackPositionTicks", 0),
                    "favorite": ud.get("IsFavorite", False),
                }
        per_user[uid] = acc
        print(f"  {name:24} {len(acc):5} items with state")
    dump("jf_userstate", per_user)

    print("playback reporting")
    dump("pbr_activity", pbr_query(
        "SELECT DateCreated, UserId, ItemId, ItemType, PlayDuration FROM PlaybackActivity"
    ))

    print("radarr")
    dump("ra_movies", arr(RA, RAK, "/movie"))

    print("sonarr")
    series = arr(SO, SOK, "/series")
    dump("so_series", series)
    eps, files = [], []
    for i, s in enumerate(series):
        if i % 50 == 0:
            print(f"  episodes {i}/{len(series)}", file=sys.stderr)
        eps += arr(SO, SOK, f"/episode?seriesId={s['id']}")
        files += arr(SO, SOK, f"/episodefile?seriesId={s['id']}")
    dump("so_episodes", eps)
    dump("so_episodefiles", files)


if __name__ == "__main__":
    main()
