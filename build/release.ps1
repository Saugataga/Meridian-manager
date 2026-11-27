<#
.SYNOPSIS
  Packages Meridian and publishes it as a GitHub release: tag v<version> on Saugataga/Meridian-manager,
  with artifacts/Meridian-<version>.zip and artifacts/meridian.example-<version>.zip attached.

.DESCRIPTION
  Releases are built locally: the loader and mods compile against the game's DLLs, which CI can't have.
  The version is MeridianVersion in Directory.Build.props; bump it first. Refuses if the tag already exists.
  The Manager's update check reads the latest (non-draft, non-prerelease) release, so a -Draft release is
  invisible to players until you publish it on GitHub.

  Needs the GitHub CLI (gh), signed in with push access to the repository.

.EXAMPLE
  pwsh build/release.ps1 -NotesFile notes/0.2.0.md
  pwsh build/release.ps1 -NotesFile notes/0.2.0.md -Draft
#>
param(
    [Parameter(Mandatory = $true)][string]$NotesFile,
    [switch]$Draft,
    [string]$Repo = "Saugataga/Meridian-manager",
    [string]$GameDir = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

if (-not (Test-Path -LiteralPath $NotesFile -PathType Leaf)) { throw "Notes file not found: $NotesFile" }
$NotesFile = (Resolve-Path -LiteralPath $NotesFile).Path
if (-not (Get-Content -Raw -LiteralPath $NotesFile).Trim()) { throw "Notes file is empty: $NotesFile" }
if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { throw "The GitHub CLI (gh) is not installed or not on PATH." }

[xml]$props = Get-Content (Join-Path $root "Directory.Build.props")
$version = ($props.Project.PropertyGroup | Where-Object { $_.MeridianVersion } | Select-Object -First 1).MeridianVersion
if (-not $version) { throw "MeridianVersion not found in Directory.Build.props" }
$tag = "v$version"

# Runs gh only to read its exit code. Windows PowerShell turns a native command's stderr ("release not
# found") into an error record, which $ErrorActionPreference = "Stop" would make fatal: relax it here.
function Test-Gh([string[]]$arguments) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try { & gh @arguments 2>&1 | Out-Null } finally { $ErrorActionPreference = $previous }
    return $LASTEXITCODE -eq 0
}

# Refuse before building if the tag is already a release (or a draft of one)...
if (Test-Gh @("release", "view", $tag, "--repo", $Repo)) { throw "Release $tag already exists on $Repo. Bump MeridianVersion in Directory.Build.props." }
# ...or a plain tag without a release.
if (Test-Gh @("api", "repos/$Repo/git/ref/tags/$tag")) { throw "Tag $tag already exists on $Repo. Bump MeridianVersion in Directory.Build.props." }

$packageArgs = @{}
if ($GameDir) { $packageArgs.GameDir = $GameDir }
& (Join-Path $PSScriptRoot "package.ps1") @packageArgs

$zip = Join-Path $root "artifacts/Meridian-$version.zip"
$example = Join-Path $root "artifacts/meridian.example-$version.zip"
foreach ($file in $zip, $example) {
    if (-not (Test-Path -LiteralPath $file)) { throw "Missing after packaging: $file" }
}

$ghArgs = @("release", "create", $tag, $zip, $example,
    "--repo", $Repo, "--title", "Meridian $version", "--notes-file", $NotesFile)
if ($Draft) { $ghArgs += "--draft" }

Write-Host "gh $($ghArgs -join ' ')"
$ErrorActionPreference = "Continue" # gh writes progress to stderr; judge it by its exit code
& gh @ghArgs
$exit = $LASTEXITCODE
$ErrorActionPreference = "Stop"
if ($exit -ne 0) { throw "gh release create failed ($exit)" }
Write-Host ("{0} {1} on {2}" -f ($(if ($Draft) { "Drafted" } else { "Published" })), $tag, $Repo)
