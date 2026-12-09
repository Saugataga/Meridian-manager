<#
.SYNOPSIS
  Builds a Meridian APK for Android from the game's original APK: a second app, installed side by
  side with the original, that starts Meridian and shows on screen whether it (and Harmony) work.

.DESCRIPTION
  1. Builds Meridian (with Harmony 2.4.3: its MonoMod has an ARM64 backend), the Example mod,
     Heaven Defier and the patcher. Never deploys to a game folder.
  2. Patches SandboxCultivation.dll from the APK (Meridian.Patcher patch-file).
  3. make_apk.py: puts Meridian.dll, 0Harmony.dll and the mods into the APK's .NET publish folder
     (assets/.godot/mono/publish/<arch>), updates Godot's sparse pack index and the publish
     manifest, renames the package (<package>.meridian) and the app label, drops the old signature.
  4. zipalign (-p: page-aligned .so) and apksigner (v1+v2+v3) with a dev keystore, created on
     first use with the JDK's keytool. Then verifies the result.

  Android build-tools (zipalign, apksigner, aapt2) come from Google's repository:
  https://dl.google.com/android/repository/build-tools_r37_windows.zip, unpacked into
  <OutDir>\tools\build-tools.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools/android/make-apk.ps1
#>
param(
    [string]$Apk = "E:\aiconverse\AscensionSandbox-0.13.91-android.apk",
    [string]$OutDir = "E:\aiconverse\meridian-android",
    [string]$OutName = "AscensionSandbox-0.13.91-meridian.apk",
    [string]$PackageSuffix = ".meridian",
    [string]$Label = "Ascension Sandbox (Meridian)",
    [string]$HarmonyVersion = "2.4.3",
    [string]$BuildTools = "",
    [string]$Python = "python"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $BuildTools) {
    $BuildTools = Get-ChildItem (Join-Path $OutDir "tools\build-tools") -Directory | Sort-Object Name -Descending | Select-Object -First 1 -ExpandProperty FullName
}
$zipalign = Join-Path $BuildTools "zipalign.exe"
$apksigner = Join-Path $BuildTools "apksigner.bat"
$aapt2 = Join-Path $BuildTools "aapt2.exe"
foreach ($tool in $zipalign, $apksigner, $aapt2) {
    if (-not (Test-Path $tool)) { throw "Missing $tool. Download build-tools from https://dl.google.com/android/repository/ into $OutDir\tools\build-tools." }
}

$work = Join-Path $OutDir "work\build"
if (Test-Path $work) { Remove-Item -Recurse -Force $work }
New-Item -ItemType Directory -Force $work | Out-Null

function Invoke-Checked([string]$exe, [string[]]$arguments) {
    & $exe @arguments
    if ($LASTEXITCODE -ne 0) { throw "$exe $($arguments -join ' ') failed ($LASTEXITCODE)" }
}

# --- 1. Build -----------------------------------------------------------------------------------------
$common = @("-c", "Release", "-p:DeployToGame=false", "-p:HarmonyVersion=$HarmonyVersion", "-nologo", "-v", "q")
$bin = Join-Path $work "bin"
Invoke-Checked "dotnet" (@("build", (Join-Path $root "src/Meridian/Meridian.csproj"), "-o", "$bin\meridian") + $common)
Invoke-Checked "dotnet" (@("build", (Join-Path $root "mods/HeavenDefier/HeavenDefier.csproj"), "-o", "$bin\heavendefier") + $common)
Invoke-Checked "dotnet" (@("build", (Join-Path $root "src/Meridian.Patcher/Meridian.Patcher.csproj"), "-o", "$bin\patcher") + $common)

# --- 2. Patch the game assembly -------------------------------------------------------------------------
# The patcher resolves the game's references from the APK's own publish folder.
$ref = Join-Path $work "publish-original"
New-Item -ItemType Directory -Force $ref | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($Apk)
try {
    $publish = $null
    foreach ($entry in $zip.Entries) {
        if ($entry.FullName -match '^(assets/\.godot/mono/publish/[^/]+)/[^/]+\.dll$') {
            $publish = $Matches[1]
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $ref $entry.Name), $true)
        }
    }
} finally { $zip.Dispose() }
if (-not $publish) { throw "No .NET publish folder in $Apk" }
Write-Host "Publish folder: $publish"
$patched = Join-Path $work "SandboxCultivation.dll"
Invoke-Checked "dotnet" @((Join-Path $bin "patcher\Meridian.Patcher.dll"), "patch-file", (Join-Path $ref "SandboxCultivation.dll"), $patched, $ref)

# --- 3. Assemble the APK --------------------------------------------------------------------------------
$unsigned = Join-Path $work "unsigned.apk"
$assets = @(
    "publish/SandboxCultivation.dll=$patched",
    "publish/Meridian.dll=$bin\meridian\Meridian.dll",
    "publish/0Harmony.dll=$bin\meridian\0Harmony.dll",
    "publish/Meridian/mods/meridian.heavendefier/HeavenDefier.dll=$bin\heavendefier\HeavenDefier.dll",
    "publish/Meridian/mods/meridian.heavendefier/manifest.json=$root\mods\HeavenDefier\manifest.json"
)
# A list of the bundled mod files: Meridian reads it rather than listing folders inside the APK.
$modFiles = $assets | Where-Object { $_ -like "publish/Meridian/mods/*" } | ForEach-Object { ($_ -split "=", 2)[0].Substring("publish/Meridian/mods/".Length) }
$indexFile = Join-Path $work "mods.index"
[IO.File]::WriteAllText($indexFile, ($modFiles -join "`n") + "`n")
$assets += "publish/Meridian/mods.index=$indexFile"
$pyArgs = @("-I", (Join-Path $PSScriptRoot "make_apk.py"), "build", "--apk", $Apk, "--out", $unsigned, "--package-suffix", $PackageSuffix, "--label", $Label)
foreach ($a in $assets) { $pyArgs += @("--asset", $a) }
Invoke-Checked $Python $pyArgs

# --- 4. Align and sign ----------------------------------------------------------------------------------
$aligned = Join-Path $work "aligned.apk"
Invoke-Checked $zipalign @("-f", "-p", "4", $unsigned, $aligned)

$keystore = Join-Path $OutDir "meridian-dev.keystore"
$passFile = Join-Path $OutDir "meridian-dev.keystore.password.txt"
$alias = "meridian-dev"
if (-not (Test-Path $keystore)) {
    $bytes = New-Object byte[] 18
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $password = [Convert]::ToBase64String($bytes).Replace("+", "A").Replace("/", "B")
    [IO.File]::WriteAllText($passFile, $password + "`n")
    Invoke-Checked "keytool" @("-genkeypair", "-keystore", $keystore, "-storetype", "PKCS12", "-alias", $alias,
        "-keyalg", "RSA", "-keysize", "3072", "-validity", "10000", "-dname", "CN=Meridian Dev, O=Meridian",
        "-storepass", $password, "-keypass", $password)
    Write-Host "Created $keystore (password in $passFile)"
}

$final = Join-Path $OutDir $OutName
# minSdk is 24, where apksigner would skip v1 by default: ask for all three schemes.
Invoke-Checked $apksigner @("sign", "--ks", $keystore, "--ks-key-alias", $alias, "--ks-pass", "file:$passFile",
    "--v1-signing-enabled", "true", "--v2-signing-enabled", "true", "--v3-signing-enabled", "true", "--out", $final, $aligned)
Remove-Item -Force -ErrorAction SilentlyContinue "$final.idsig"

# --- 5. Verify ------------------------------------------------------------------------------------------
Write-Host "`n== apksigner verify"
Invoke-Checked $apksigner @("verify", "--verbose", "--print-certs", $final)
# apksigner only reports v1 for devices that need it (minSdk < 24); check it explicitly too.
Write-Host "`n== apksigner verify (as for Android 7.0 and older: v1)"
Invoke-Checked $apksigner @("verify", "--min-sdk-version", "21", "--verbose", $final)
Write-Host "`n== zipalign -c -p 4"
Invoke-Checked $zipalign @("-c", "-p", "4", $final)
Write-Host "zipalign: OK"
Write-Host "`n== aapt2 dump badging"
& $aapt2 dump badging $final | Select-Object -First 3
Write-Host "`n== APK contents"
$package = (& $aapt2 dump packagename $final).Trim()
Invoke-Checked $Python @("-I", (Join-Path $PSScriptRoot "make_apk.py"), "verify", "--apk", $final, "--package", $package)

Write-Host ("`nDone: {0} ({1:N1} MB), package {2}" -f $final, ((Get-Item $final).Length / 1MB), $package)
