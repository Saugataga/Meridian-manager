<#
.SYNOPSIS
  Builds a Meridian release folder: artifacts/Meridian-<version>/
    MeridianManager.exe (+ its files)      the desktop app
    payload/Meridian.dll, 0Harmony.dll     the loader, installed into <game>/Meridian by the Manager
    payload/mods/meridian.heavendefier/    the bundled trainer mod

.DESCRIPTION
  Never deploys into a game folder: every build runs with -p:DeployToGame=false.
  Building the loader and the mod still needs the game's DLLs to compile against
  (GameDir in GamePath.user.props, or pass -GameDir).

.EXAMPLE
  pwsh build/package.ps1
  pwsh build/package.ps1 -Runtime linux-x64
#>
param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [string]$GameDir = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

[xml]$props = Get-Content (Join-Path $root "Directory.Build.props")
$version = ($props.Project.PropertyGroup | Where-Object { $_.MeridianVersion } | Select-Object -First 1).MeridianVersion
if (-not $version) { throw "MeridianVersion not found in Directory.Build.props" }

$out = Join-Path $root "artifacts/Meridian-$version"
$payload = Join-Path $out "payload"
$staging = Join-Path $root "artifacts/obj"

$common = @("-c", $Configuration, "-p:DeployToGame=false", "-nologo")
if ($GameDir) { $common += "-p:GameDir=$GameDir" }

function Invoke-Dotnet([string[]]$arguments) {
    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($arguments -join ' ') failed ($LASTEXITCODE)" }
}

if (Test-Path $out) { Remove-Item -Recurse -Force $out }
if (Test-Path $staging) { Remove-Item -Recurse -Force $staging }
New-Item -ItemType Directory -Force (Join-Path $payload "mods/meridian.heavendefier") | Out-Null

Write-Host "Meridian $version -> $out"

# 1. The Manager: one self-contained exe, so players need nothing installed (no .NET runtime).
#    Native libraries (Skia, HarfBuzz) are bundled into the exe and extracted on first run.
Invoke-Dotnet (@("publish", (Join-Path $root "tools/Meridian.Manager/Meridian.Manager.csproj"),
    "-r", $Runtime, "--self-contained", "true", "-o", $out,
    "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true",
    "-p:EnableCompressionInSingleFile=true", "-p:DebugType=none") + $common)

# 2. The loader and Harmony.
$loaderOut = Join-Path $staging "meridian"
Invoke-Dotnet (@("build", (Join-Path $root "src/Meridian/Meridian.csproj"), "-o", $loaderOut) + $common)
Copy-Item (Join-Path $loaderOut "Meridian.dll"), (Join-Path $loaderOut "0Harmony.dll") $payload

# 3. Heaven Defier.
$modOut = Join-Path $staging "heavendefier"
Invoke-Dotnet (@("build", (Join-Path $root "mods/HeavenDefier/HeavenDefier.csproj"), "-o", $modOut) + $common)
Copy-Item (Join-Path $modOut "HeavenDefier.dll"), (Join-Path $root "mods/HeavenDefier/manifest.json") (Join-Path $payload "mods/meridian.heavendefier")

Remove-Item -Recurse -Force $staging
# The patcher is linked into the Manager; its own runtime file is not needed beside the single exe.
Get-ChildItem $out -Filter "*.runtimeconfig.json" | Remove-Item -Force
Get-ChildItem -Recurse $payload | ForEach-Object { Write-Host ("  payload/" + $_.FullName.Substring($payload.Length + 1)) }

# The file to share: Meridian-<version>.zip, holding the Meridian-<version> folder.
$zip = Join-Path $root "artifacts/Meridian-$version.zip"
if (Test-Path $zip) { Remove-Item -Force $zip }
Compress-Archive -Path $out -DestinationPath $zip
Write-Host ("Done: {0} ({1:N1} MB)" -f $zip, ((Get-Item $zip).Length / 1MB))
