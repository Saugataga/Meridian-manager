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

# Zips a folder (including the folder itself) with standard "/" entry paths; Windows PowerShell's
# Compress-Archive writes "\", which Linux and some unzip tools read as part of the file name.
function New-Zip([string]$folder, [string]$zipPath) {
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $base = Split-Path -Parent $folder
    $zip = [IO.Compression.ZipFile]::Open($zipPath, [IO.Compression.ZipArchiveMode]::Create)
    try {
        Get-ChildItem -Recurse -File $folder | ForEach-Object {
            $name = $_.FullName.Substring($base.Length + 1).Replace([IO.Path]::DirectorySeparatorChar, '/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $_.FullName, $name, [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $zip.Dispose() }
}

if (Test-Path $out) { Remove-Item -Recurse -Force $out }
if (Test-Path $staging) { Remove-Item -Recurse -Force $staging }
New-Item -ItemType Directory -Force (Join-Path $payload "mods/meridian.heavendefier") | Out-Null

Write-Host "Meridian $version -> $out"

# 1. The Manager: one self-contained exe, so players need nothing installed (no .NET runtime).
#    Native libraries (Skia, HarfBuzz) are bundled into the exe and extracted on first run, so the
#    self-updater only ever swaps one file. The bundle is NOT compressed: a compressed bundle looks
#    like a packed (hidden) program to antivirus engines that judge by appearance, and was flagged.
Invoke-Dotnet (@("publish", (Join-Path $root "tools/Meridian.Manager/Meridian.Manager.csproj"),
    "-r", $Runtime, "--self-contained", "true", "-o", $out,
    "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true",
    "-p:EnableCompressionInSingleFile=false", "-p:DebugType=none") + $common)

# 2. The loader and Harmony.
$loaderOut = Join-Path $staging "meridian"
Invoke-Dotnet (@("build", (Join-Path $root "src/Meridian/Meridian.csproj"), "-o", $loaderOut) + $common)
Copy-Item (Join-Path $loaderOut "Meridian.dll"), (Join-Path $loaderOut "0Harmony.dll") $payload

# 3. Heaven Defier.
$modOut = Join-Path $staging "heavendefier"
Invoke-Dotnet (@("build", (Join-Path $root "mods/HeavenDefier/HeavenDefier.csproj"), "-o", $modOut) + $common)
Copy-Item (Join-Path $modOut "HeavenDefier.dll"), (Join-Path $root "mods/HeavenDefier/manifest.json") (Join-Path $payload "mods/meridian.heavendefier")

# 4. The Example mod, as its own zip: install it with the Manager (Mods > Install from .zip) to test mod support.
$exampleOut = Join-Path $staging "example"
$exampleDir = Join-Path $staging "example-zip/meridian.example"
Invoke-Dotnet (@("build", (Join-Path $root "examples/Meridian.Example/Meridian.Example.csproj"), "-o", $exampleOut) + $common)
New-Item -ItemType Directory -Force $exampleDir | Out-Null
Copy-Item (Join-Path $exampleOut "Meridian.Example.dll"), (Join-Path $root "examples/Meridian.Example/manifest.json") $exampleDir
$exampleZip = Join-Path $root "artifacts/meridian.example-$version.zip"
if (Test-Path $exampleZip) { Remove-Item -Force $exampleZip }
New-Zip $exampleDir $exampleZip
Write-Host "Example mod: $exampleZip"

Remove-Item -Recurse -Force $staging
# The patcher is linked into the Manager; its own runtime file is not needed beside the single exe.
Get-ChildItem $out -Filter "*.runtimeconfig.json" | Remove-Item -Force
Get-ChildItem -Recurse $payload | ForEach-Object { Write-Host ("  payload/" + $_.FullName.Substring($payload.Length + 1)) }

# The file to share: Meridian-<version>.zip, holding the Meridian-<version> folder.
$zip = Join-Path $root "artifacts/Meridian-$version.zip"
if (Test-Path $zip) { Remove-Item -Force $zip }
New-Zip $out $zip
Write-Host ("Done: {0} ({1:N1} MB)" -f $zip, ((Get-Item $zip).Length / 1MB))
