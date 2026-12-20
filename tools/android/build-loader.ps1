<#
.SYNOPSIS
  Builds the Meridian Loader Android app (src/Meridian.LoaderApp): a signed release APK.

.DESCRIPTION
  Uses a user-local toolchain in -Tools (see tools/android/README.md for how it was installed):
    <Tools>\dotnet        .NET SDK 10 with the android workload
    <Tools>\android-sdk   Android SDK platform 36 + build-tools (InstallAndroidDependencies)
    <Tools>\jdk\<jdk-21>  JDK 21
  NuGet packages go to <Tools>\nuget, so nothing lands on C:.

  The build itself builds Meridian, Heaven Defier and the patcher from this repository, fixes
  Harmony for Android and bundles them as the app's payload (see the MeridianPayload target in
  Meridian.LoaderApp.csproj). Signs with the dev keystore (created by make-apk.ps1) and copies the
  APK to -Out.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools/android/build-loader.ps1
#>
param(
    [string]$Tools = "E:\aiconverse\meridian-android\tools",
    [string]$KeyStore = "E:\aiconverse\meridian-android\meridian-dev.keystore",
    [string]$KeyAlias = "meridian-dev",
    [string]$PassFile = "E:\aiconverse\meridian-android\meridian-dev.keystore.password.txt",
    [string]$Out = "E:\aiconverse\meridian-android\MeridianLoader.apk"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$jdk = Get-ChildItem (Join-Path $Tools "jdk") -Directory | Sort-Object Name -Descending | Select-Object -First 1 -ExpandProperty FullName
if (-not $jdk) { throw "No JDK in $Tools\jdk" }

$env:DOTNET_ROOT = Join-Path $Tools "dotnet"
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
$env:DOTNET_CLI_HOME = Join-Path $Tools "dotnet-home"
$env:NUGET_PACKAGES = Join-Path $Tools "nuget"
$env:DOTNET_MULTILEVEL_LOOKUP = "0"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
$env:JAVA_HOME = $jdk
# apksigner reads successive lines when one password file is given twice: pass it through the environment.
$env:MERIDIAN_KS_PASS = (Get-Content $PassFile -TotalCount 1).Trim()

$dotnet = Join-Path $env:DOTNET_ROOT "dotnet.exe"
& $dotnet publish (Join-Path $root "src\Meridian.LoaderApp\Meridian.LoaderApp.csproj") -c Release -f net10.0-android -nologo `
    "-p:AndroidSdkDirectory=$(Join-Path $Tools 'android-sdk')" "-p:JavaSdkDirectory=$jdk" `
    -p:AndroidKeyStore=true "-p:AndroidSigningKeyStore=$KeyStore" "-p:AndroidSigningKeyAlias=$KeyAlias" `
    -p:AndroidSigningStorePass=env:MERIDIAN_KS_PASS -p:AndroidSigningKeyPass=env:MERIDIAN_KS_PASS
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

$apk = Join-Path $root "src\Meridian.LoaderApp\bin\Release\net10.0-android\android-arm64\publish\io.github.saugataga.meridianloader-Signed.apk"
Copy-Item $apk $Out -Force
Write-Host ("Done: {0} ({1:N1} MB)" -f $Out, ((Get-Item $Out).Length / 1MB))
