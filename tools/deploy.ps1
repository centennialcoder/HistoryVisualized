# Publishes wwwroot, with the generated map data, to Cloudflare Pages. Needs Node.js and one 'npx wrangler login'.
# -Local serves the site on this computer the way Cloudflare does, without publishing.
param(
    [string]$Project = 'historyvisualized',
    [switch]$Local
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$site = Join-Path $root 'src\HistoryVisualized.Web\wwwroot'

# The map data is not in git, so a fresh clone would publish an empty globe.
foreach ($file in 'data\borders\index.json', 'data\ohm\index.json', 'data\cities\places.json', 'data\base\ocean-10m.json', 'data\base\lake-years.json', 'data\base\river-names.json',
    'data\relief\0\0\0.webp', 'data\sources.json') {
    if (-not (Test-Path (Join-Path $site $file))) { throw "Missing $file. Get the map data first (see README.md)." }
}

# Limits of Cloudflare's free plan.
$files = @(Get-ChildItem $site -Recurse -File)
if ($files.Count -gt 20000) { throw "$($files.Count) files; Cloudflare Pages allows 20,000." }
$big = @($files | Where-Object Length -gt 25MB)
if ($big) { throw "Over Cloudflare's 25 MB per file: $($big.Name -join ', ')" }

if (-not (Get-Command npx.cmd -ErrorAction SilentlyContinue)) { throw 'Node.js is not installed. Get the LTS version from https://nodejs.org.' }

Push-Location $root
try {
    if ($Local) { npx.cmd --yes wrangler@4 pages dev $site --port 8788 }
    else { npx.cmd --yes wrangler@4 pages deploy $site --project-name $Project --branch main }
    if ($LASTEXITCODE) { throw "Wrangler failed with exit code $LASTEXITCODE." }
}
finally { Pop-Location }
