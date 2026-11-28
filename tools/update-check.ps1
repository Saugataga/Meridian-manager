<#
.SYNOPSIS
  After a game update: which game methods that Meridian and its mods patch did the update change?

.DESCRIPTION
  Reads the list of patched methods that Meridian writes on every start (<game>/Meridian/logs/patches.txt),
  decompiles each of those methods in the old and the new game with ilspycmd, and writes a report:
  methods that changed (with a diff), methods that disappeared, and methods left as they were.

  A changed method doesn't mean a broken feature, only one worth a look: the hook still loads, but the
  game's behaviour around it may differ. A method that disappeared shows in Meridian's log as a greyed
  feature as well.

  Needs ilspycmd (dotnet tool install -g ilspycmd) and git (for the diffs).

.EXAMPLE
  pwsh tools/update-check.ps1 -OldGame E:\games\as-0.13.70 -NewGame E:\games\as-0.13.73
#>
param(
    [Parameter(Mandatory = $true)][string]$OldGame,
    [Parameter(Mandatory = $true)][string]$NewGame,
    [string]$Patches = "",
    [string]$Out = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

function Get-DataDir([string]$game) {
    $dir = Get-ChildItem $game -Directory -Filter "data_*" | Where-Object { Test-Path (Join-Path $_.FullName "SandboxCultivation.dll") } | Select-Object -First 1
    if (-not $dir) { throw "No data_*/SandboxCultivation.dll in $game" }
    return $dir.FullName
}

function Get-GameVersion([string]$game) {
    # The download folder is named after the version (ascension-sandbox-windows-0.13.73).
    if ((Split-Path -Leaf $game) -match "\d+\.\d+\.\d+") { return $Matches[0] }
    $exe = Join-Path $game "AscensionSandbox.exe"
    $m = Select-String -Path $exe -Pattern "\b0\.\d+\.\d+\b" -Encoding ascii -List -ErrorAction SilentlyContinue
    if ($m) { return $m.Matches[0].Value }
    return (Split-Path -Leaf $game)
}

if (-not (Get-Command ilspycmd -ErrorAction SilentlyContinue)) { throw "ilspycmd not found: dotnet tool install -g ilspycmd" }
$oldData = Get-DataDir $OldGame
$newData = Get-DataDir $NewGame
if (-not $Patches) { $Patches = Join-Path $NewGame "Meridian/logs/patches.txt" }
if (-not (Test-Path $Patches)) { throw "No patch list at $Patches. Start the new game once with Meridian installed: it writes the list." }

$oldVer = Get-GameVersion $OldGame
$newVer = Get-GameVersion $NewGame
if (-not $Out) { $Out = Join-Path $root "artifacts/update-check-$oldVer-to-$newVer.md" }
New-Item -ItemType Directory -Force (Split-Path -Parent $Out) | Out-Null

$work = Join-Path ([IO.Path]::GetTempPath()) ("meridian-update-check-" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Force $work | Out-Null

# patches.txt: "Namespace.Type|Method|Arg,Arg|owner,owner"
$entries = Get-Content $Patches | Where-Object { $_ -and -not $_.StartsWith("#") } | ForEach-Object {
    $f = $_.Split("|")
    [pscustomobject]@{ Type = $f[0]; Method = $f[1]; Args = $f[2]; Owners = $f[3] }
}

function Get-Assembly([string]$type) {
    if ($type.StartsWith("SandboxCultivation")) { return "SandboxCultivation.dll" }
    if ($type.StartsWith("Cultivation.Sim")) { return "Cultivation.Sim.dll" }
    return $null # Godot and others: not the game's own code
}

$decompiled = @{}
function Get-TypeSource([string]$dataDir, [string]$type, [string]$tag) {
    $key = "$tag|$type"
    if ($decompiled.ContainsKey($key)) { return $decompiled[$key] }
    $asm = Get-Assembly $type
    $text = ""
    if ($asm) {
        $prev = $ErrorActionPreference; $ErrorActionPreference = "Continue"
        $text = (& ilspycmd -t $type (Join-Path $dataDir $asm) 2>$null) -join "`n"
        $ErrorActionPreference = $prev
    }
    $decompiled[$key] = $text
    return $text
}

# Every declaration of a method with this name (all overloads), each with its body, in source order.
function Get-MethodSource([string]$source, [string]$name) {
    $lines = $source -split "`n"
    $found = New-Object System.Text.StringBuilder
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        # The return type may hold brackets of its own (a tuple), so allow anything before the name.
        if ($line -notmatch "^\s*(public|private|internal|protected)\b[^=;]*?\s$([regex]::Escape($name))\s*(<[^>]*>)?\(") { continue }
        $depth = 0; $started = $false
        for ($j = $i; $j -lt $lines.Count; $j++) {
            [void]$found.AppendLine($lines[$j])
            $depth += ([regex]::Matches($lines[$j], "\{")).Count - ([regex]::Matches($lines[$j], "\}")).Count
            if ($lines[$j] -match "\{") { $started = $true }
            if (($started -and $depth -le 0) -or (-not $started -and $lines[$j] -match ";\s*$")) { $i = $j; break }
        }
        [void]$found.AppendLine("")
    }
    return $found.ToString()
}

$changed = @(); $missing = @(); $same = @(); $skipped = @()
foreach ($e in $entries) {
    if (-not (Get-Assembly $e.Type)) { $skipped += $e; continue }
    $old = Get-MethodSource (Get-TypeSource $oldData $e.Type "old") $e.Method
    $new = Get-MethodSource (Get-TypeSource $newData $e.Type "new") $e.Method
    if (-not $new.Trim()) { $missing += $e; continue }
    $norm = { param($s) ($s -replace "\s+", " ").Trim() }
    if ((& $norm $old) -eq (& $norm $new)) { $same += $e; continue }
    $a = Join-Path $work "old.cs"; $b = Join-Path $work "new.cs"
    Set-Content $a $old -Encoding utf8; Set-Content $b $new -Encoding utf8
    $prev = $ErrorActionPreference; $ErrorActionPreference = "Continue"
    $diff = (& git diff --no-index --no-color -U2 -- $a $b 2>$null | Select-Object -Skip 4) -join "`n"
    $ErrorActionPreference = $prev
    $changed += [pscustomobject]@{ Entry = $e; Diff = $diff }
}

$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine("# Update check: Ascension Sandbox $oldVer to $newVer")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("$($entries.Count) patched methods: **$($changed.Count) changed**, **$($missing.Count) gone**, $($same.Count) unchanged, $($skipped.Count) not the game's own code.")
[void]$sb.AppendLine("")
if ($missing.Count) {
    [void]$sb.AppendLine("## Gone in $newVer")
    foreach ($e in $missing) { [void]$sb.AppendLine("- ``$($e.Type).$($e.Method)($($e.Args))``, patched by $($e.Owners)") }
    [void]$sb.AppendLine("")
}
if ($changed.Count) {
    [void]$sb.AppendLine("## Changed in $newVer")
    foreach ($c in $changed) {
        $e = $c.Entry
        [void]$sb.AppendLine("### ``$($e.Type).$($e.Method)``")
        [void]$sb.AppendLine("Patched by $($e.Owners).")
        [void]$sb.AppendLine("")
        [void]$sb.AppendLine('```diff')
        [void]$sb.AppendLine($c.Diff)
        [void]$sb.AppendLine('```')
        [void]$sb.AppendLine("")
    }
}
if ($same.Count) {
    [void]$sb.AppendLine("## Unchanged")
    foreach ($e in $same) { [void]$sb.AppendLine("- ``$($e.Type).$($e.Method)``") }
}
Set-Content $Out $sb.ToString() -Encoding utf8
Remove-Item $work -Recurse -Force
Write-Host ("{0} changed, {1} gone, {2} unchanged: {3}" -f $changed.Count, $missing.Count, $same.Count, $Out)
