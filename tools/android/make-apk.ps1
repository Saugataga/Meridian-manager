<#
.SYNOPSIS
  Builds a Meridian APK for Android from the game's original APK on a PC: a second app, installed
  side by side with the original. (Players can do the same on the phone with the Meridian Loader
  app, src/Meridian.LoaderApp, which runs the same code.)

.DESCRIPTION
  1. Builds Meridian, Heaven Defier and the patcher with Harmony 3 (its MonoMod has an ARM64
     backend). Never deploys to a game folder. Fixes that Harmony for Android's .NET (Meridian.Patcher
     fix-harmony: see src/Meridian.ApkPatch/HarmonyFix.cs).
  2. Meridian.Patcher make-apk (src/Meridian.ApkPatch/ApkPatcher.cs) does the rest in one pass:
     patches SandboxCultivation.dll (with the call that starts the loader once the engine is up),
     puts Meridian.dll, 0Harmony.dll and the mods into the APK's .NET publish folder
     (assets/.godot/mono/publish/<arch>), updates Godot's sparse pack index and the publish
     manifest, renames the package (<package>.meridian) and the app label, drops the old signature,
     aligns (as zipalign -p 4) and signs (APK Signature Scheme v2 + v3; the game needs Android 7+,
     so no v1) with a dev keystore, created on first use with the JDK's keytool.
  3. Verifies the result with Google's apksigner, zipalign and aapt2, and make_apk.py verify.

  Android build-tools (zipalign, apksigner, aapt2) come from Google's repository:
  https://dl.google.com/android/repository/build-tools_r37_windows.zip, unpacked into
  <OutDir>\tools\build-tools. They are only used to check the APK.

  tools/android/make_apk.py build is the earlier Python version of step 2, kept for reference;
  make_apk.py verify is still used as an independent check.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools/android/make-apk.ps1 -Apk E:\aiconverse\AscensionSandbox-0.14.11-android.apk
#>
param(
    [string]$Apk = "E:\aiconverse\AscensionSandbox-0.14.11-android.apk",
    [string]$OutDir = "E:\aiconverse\meridian-android",
    # Default: AscensionSandbox-<game version>-meridian.apk
    [string]$OutName = "",
    [string]$PackageSuffix = ".meridian",
    [string]$Label = "Ascension Sandbox (Meridian)",
    [string]$HarmonyVersion = "3.0.0-rc.10",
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
$harmony = Join-Path $work "0Harmony.dll"
Invoke-Checked "dotnet" @((Join-Path $bin "patcher\Meridian.Patcher.dll"), "fix-harmony", "$bin\meridian\0Harmony.dll", $harmony)

# --- 2. Build the APK -----------------------------------------------------------------------------------
$patcher = Join-Path $bin "patcher\Meridian.Patcher.dll"
if (-not $OutName) {
    $version = ((& dotnet $patcher apk-info $Apk) | Where-Object { $_ -match '^Version:\s+(\S+)' } | ForEach-Object { $Matches[1] })
    if (-not $version) { throw "Could not read the game version from $Apk" }
    $OutName = "AscensionSandbox-$version-meridian.apk"
}
$mod = Join-Path $work "mods\meridian.heavendefier"
New-Item -ItemType Directory -Force $mod | Out-Null
Copy-Item "$bin\heavendefier\HeavenDefier.dll", "$root\mods\HeavenDefier\manifest.json" $mod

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
Invoke-Checked "dotnet" @($patcher, "make-apk", $Apk, $final, "--key", $keystore, "--key-pass-file", $passFile,
    "--meridian", "$bin\meridian\Meridian.dll", "--harmony", $harmony, "--mod", $mod,
    "--suffix", $PackageSuffix, "--label", $Label)

# --- 3. Verify ------------------------------------------------------------------------------------------
Write-Host "`n== apksigner verify"
Invoke-Checked $apksigner @("verify", "--verbose", "--print-certs", $final)
Write-Host "`n== zipalign -c -p 4"
Invoke-Checked $zipalign @("-c", "-p", "4", $final)
Write-Host "zipalign: OK"
Write-Host "`n== aapt2 dump badging"
& $aapt2 dump badging $final | Select-Object -First 3
Write-Host "`n== APK contents"
$package = (& $aapt2 dump packagename $final).Trim()
Invoke-Checked $Python @("-I", (Join-Path $PSScriptRoot "make_apk.py"), "verify", "--apk", $final, "--package", $package)

Write-Host ("`nDone: {0} ({1:N1} MB), package {2}" -f $final, ((Get-Item $final).Length / 1MB), $package)
