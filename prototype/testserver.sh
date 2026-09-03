#!/usr/bin/env bash
# Throwaway Jellyfin 10.11.8 with the Prunarr test build injected, mocks embedded
# as the config page. Needs docker and the .NET 9 SDK. State lives in a temp dir;
# rerunning starts fresh. Stop with: docker rm -f prunarr-test
set -euo pipefail
cd "$(dirname "$0")/.."

[ -z "$(git status --porcelain)" ] || { echo "working tree not clean, refusing to patch test-only files"; exit 1; }

STATE="$(mktemp -d)/prunarr-jf"
PUBLISH="$(mktemp -d)/publish"
mkdir -p "$STATE/config/plugins/Prunarr" "$STATE/cache"

# Test-only: embed the three mocks and a tabbed iframe config page, build, revert.
cp prototype/mocks/a-ledger.html Jellyfin.Plugin.Prunarr/Configuration/mock-a.html
cp prototype/mocks/b-shelfward.html Jellyfin.Plugin.Prunarr/Configuration/mock-b.html
cp prototype/mocks/c-verdicts.html Jellyfin.Plugin.Prunarr/Configuration/mock-c.html
python3 - <<'PY'
import pathlib
p = pathlib.Path('Jellyfin.Plugin.Prunarr/Jellyfin.Plugin.Prunarr.csproj')
p.write_text(p.read_text().replace(
    '<EmbeddedResource Include="Configuration\\configPage.html" />',
    '<EmbeddedResource Include="Configuration\\configPage.html" />\n'
    '    <EmbeddedResource Include="Configuration\\mock-a.html" />\n'
    '    <EmbeddedResource Include="Configuration\\mock-b.html" />\n'
    '    <EmbeddedResource Include="Configuration\\mock-c.html" />'))
p = pathlib.Path('Jellyfin.Plugin.Prunarr/Plugin.cs')
s = p.read_text()
anchor = '''                EmbeddedResourcePath = string.Format(CultureInfo.InvariantCulture, "{0}.Configuration.configPage.html", GetType().Namespace)
            }
        ];'''
pages = '''                EmbeddedResourcePath = string.Format(CultureInfo.InvariantCulture, "{0}.Configuration.configPage.html", GetType().Namespace)
            },
'''
for m in ('a', 'b', 'c'):
    pages += f'''            new PluginPageInfo
            {{
                Name = "mock-{m}",
                EmbeddedResourcePath = string.Format(CultureInfo.InvariantCulture, "{{0}}.Configuration.mock-{m}.html", GetType().Namespace)
            }},
'''
p.write_text(s.replace(anchor, pages.rstrip().rstrip(',') + '\n        ];'))
PY
cat > Jellyfin.Plugin.Prunarr/Configuration/configPage.html <<'HTML'
<!DOCTYPE html>
<html lang="en">
<head><meta charset="utf-8"><title>Prunarr</title></head>
<body>
<div id="PrunarrConfigPage" data-role="page" class="page type-interior pluginConfigurationPage">
  <div data-role="content"><div class="content-primary" style="max-width:none">
    <h2 style="margin:0 0 4px">Prunarr, design mocks</h2>
    <p style="opacity:.7;margin:0 0 14px">Test build. Three directions for the review screen, rendered inside the dashboard.</p>
    <div style="margin-bottom:12px">
      <button is="emby-button" type="button" class="raised" onclick="prunarrShow('mock-a')"><span>A · Ledger</span></button>
      <button is="emby-button" type="button" class="raised" onclick="prunarrShow('mock-b')"><span>B · Shelfward</span></button>
      <button is="emby-button" type="button" class="raised" onclick="prunarrShow('mock-c')"><span>C · Verdicts</span></button>
    </div>
    <iframe id="prunarrMock" style="width:100%;height:78vh;border:1px solid #333;border-radius:8px;background:#101015"></iframe>
    <script>
      function prunarrShow(name){ document.querySelector('#prunarrMock').src = 'configurationpage?name=' + name; }
      document.querySelector('#PrunarrConfigPage').addEventListener('pageshow', function(){ prunarrShow('mock-b'); });
    </script>
  </div></div>
</div>
</body>
</html>
HTML

dotnet publish Jellyfin.Plugin.Prunarr/Jellyfin.Plugin.Prunarr.csproj -c Release -o "$PUBLISH"
git checkout -- Jellyfin.Plugin.Prunarr/Configuration/configPage.html Jellyfin.Plugin.Prunarr/Jellyfin.Plugin.Prunarr.csproj Jellyfin.Plugin.Prunarr/Plugin.cs
rm -f Jellyfin.Plugin.Prunarr/Configuration/mock-*.html

cp "$PUBLISH/Jellyfin.Plugin.Prunarr.dll" "$STATE/config/plugins/Prunarr/"
docker rm -f prunarr-test 2>/dev/null || true
docker run -d --name prunarr-test -p 8097:8096 \
  -v "$STATE/config:/config" -v "$STATE/cache:/cache" jellyfin/jellyfin:10.11.8

J=http://127.0.0.1:8097
for _ in $(seq 1 45); do curl -sf -m 2 "$J/System/Info/Public" >/dev/null && break || sleep 2; done
H='Content-Type: application/json'
A='Authorization: MediaBrowser Client="setup", Device="cli", DeviceId="setup", Version="1"'
curl -sf -X POST "$J/Startup/Configuration" -H "$H" -H "$A" -d '{"UICulture":"en-US","MetadataCountryCode":"US","PreferredMetadataLanguage":"en"}'
curl -sf "$J/Startup/User" -H "$A" >/dev/null
curl -sf -X POST "$J/Startup/User" -H "$H" -H "$A" -d '{"Name":"mia","Password":"prunarr"}'
curl -sf -X POST "$J/Startup/RemoteAccess" -H "$H" -H "$A" -d '{"EnableRemoteAccess":true,"EnableAutomaticPortMapping":false}'
curl -sf -X POST "$J/Startup/Complete" -H "$A"

echo
echo "Ready: http://localhost:8097  (mia / prunarr)"
echo "Dashboard -> My Plugins -> Prunarr shows the mock switcher."
