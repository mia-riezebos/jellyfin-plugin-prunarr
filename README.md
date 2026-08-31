# Prunarr

A Jellyfin plugin that ranks deletion candidates instead of matching a rule and deleting.

Existing cleanup tools (Maintainerr, Jellysweep, Janitorr, Media Cleaner) match a rule and
delete whatever falls out. Prunarr scores every movie, season and series on cost, audience
verdict and re-acquirability, then fills reclaim plans down the ranking. Deletion goes
through Radarr/Sonarr, with a browsable "Leaving Soon" shelf in front of anything
destructive.

## Status

Early development. The design lives as resolved decision tickets on the
[Prunarr v1 map](https://github.com/mia-riezebos/jellyfin-plugin-prunarr/issues/1);
the pure scoring core is implemented and under test, and the scan pipeline, *arr
integration and UI are still to come.

## Building

Requires the .NET 9 SDK. The target server is Jellyfin 10.11.x.

```sh
dotnet build Jellyfin.Plugin.Prunarr.sln
dotnet test Jellyfin.Plugin.Prunarr.sln
```

To try a local build, copy `Jellyfin.Plugin.Prunarr/bin/Debug/net9.0/Jellyfin.Plugin.Prunarr.dll`
into a `Prunarr` folder under your server's `plugins` directory and restart Jellyfin.

## Layout

- `Jellyfin.Plugin.Prunarr/Scoring/` is the pure scoring core: no I/O, no clock, no
  Jellyfin types. Everything Jellyfin-coupled stays out of it so the model is testable
  and survives server ABI bumps.
- `prototype/` is a frozen Python harness that scores a real library, used to validate
  the model before it was ported. See its docstrings before touching it.
- `docs/` holds the pre-map draft spec and agent configuration.

## License

GPLv3, as required for plugins linking Jellyfin's packages.
