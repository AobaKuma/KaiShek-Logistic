<#
  Runs the in-game UI test of Relics Of Combined Armageddon (ROCA_Scenario) and screenshots every UI the mod adds.

  Builds ROCA.dll and the harness (into <RimWorld>\Mods\_ROCA_AutoTest), then starts RimWorld with its own
  save-data folder (Source\AutoTest\bin\run) so your real mod list, saves and settings are not touched. The game
  starts the scenario by itself, opens each UI, captures it, writes the report and quits.

  Report:      Source\AutoTest\bin\run\ROCA_AutoTest_Report.txt
  Screenshots: Source\AutoTest\bin\run\Screenshots\*.png
  Usage:  powershell -ExecutionPolicy Bypass -File Source\AutoTest\run_autotest.ps1 [-Seed abc] [-TimeoutMinutes 20] [-Width 1600 -Height 900] [-CombatExtended] [-NoIdeology] [-Dmse] [-Exosuit] [-Only storage,outpost]
  -Only picks test groups: core (all UI sections and quests), card (rank on the character card), unit, supply, mortar, airdefense, antiarmor, age (service age limit), services (garrison, medical, chemical and maintenance companies), armor (needs -Exosuit for the full test), modules (Avenger modules, needs -Exosuit), attach, storage, outpost, rewards, training (also part of core), synthroid, mechs, pawnkinds, uniform, pouch, guns, radio, coverall, flight, helmets (M1, PASGT, NVG pouch), crates (storage crates), pilot (M11 pilot rescue), stinger, mask, nvg, ce (needs -CombatExtended), locker, casualties, translations. Default: all.
#>
param(
    [string]$Seed = "rocaautotest",
    [int]$TimeoutMinutes = 20,
    [int]$Width = 1600,
    [int]$Height = 900,
    [switch]$CombatExtended,
    [switch]$NoIdeology,
    [switch]$Dmse,
    [switch]$Exosuit,
    [string]$Only = ""
)

$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$game = (Resolve-Path (Join-Path $here '..\..\..\..')).Path
$exe = Join-Path $game 'RimWorld.exe'
$data = Join-Path $here 'bin\run'
$report = Join-Path $data 'ROCA_AutoTest_Report.txt'
$userConfig = Join-Path ([Environment]::GetFolderPath('UserProfile')) 'AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Config'

if (Get-Process -Name RimWorld -ErrorAction SilentlyContinue) {
    throw 'RimWorld is running. Close it first: the game locks the mod assemblies.'
}

Write-Host 'Building ROCA.dll...'
dotnet build (Join-Path $here '..\ROCALogistic\ROCALogistic.csproj') -c Release -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Mod build failed.' }
dotnet build (Join-Path $here '..\ROCA.Exosuit\ROCA.Exosuit.csproj') -c Release -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Walker-frame build failed.' }
if (Test-Path (Join-Path $game 'Mods\CombatExtended\Assemblies\CombatExtended.dll')) {
    dotnet build (Join-Path $here '..\ROCA.Exosuit.CE\ROCA.Exosuit.CE.csproj') -c Release -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'Walker-frame CE build failed.' }
}
Write-Host 'Building the harness...'
dotnet build (Join-Path $here 'ROCA_AutoTest.csproj') -c Release -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Harness build failed.' }

# A fresh profile each run, keeping only the shader and texture caches between runs.
New-Item -ItemType Directory -Force (Join-Path $data 'Config') | Out-Null
foreach ($stale in @('Saves', 'Screenshots', 'Config\ModsConfig.xml', 'ROCA_AutoTest_Report.txt')) {
    $path = Join-Path $data $stale
    if (Test-Path $path) { Remove-Item -Recurse -Force $path }
}

# Your Prefs (language), with a fixed window size and dev mode off so the shots show what players see.
$prefsOut = Join-Path $data 'Config\Prefs.xml'
$prefs = Join-Path $userConfig 'Prefs.xml'
if (Test-Path $prefs) {
    [xml]$p = Get-Content -Raw -Encoding UTF8 $prefs
    $d = $p.PrefsData
    foreach ($pair in @(@('screenWidth', "$Width"), @('screenHeight', "$Height"), @('fullscreen', 'False'), @('devMode', 'False'))) {
        $node = $d.SelectSingleNode($pair[0])
        if ($node -eq $null) { $node = $d.AppendChild($p.CreateElement($pair[0])) }
        $node.InnerText = $pair[1]
    }
    $p.Save($prefsOut)
}

$version = '1.7'
$userMods = Join-Path $userConfig 'ModsConfig.xml'
if (Test-Path $userMods) { $version = ([xml](Get-Content -Raw -Encoding UTF8 $userMods)).ModsConfigData.version }

$dlcs = @('ludeon.rimworld.royalty', 'ludeon.rimworld.ideology', 'ludeon.rimworld.biotech', 'ludeon.rimworld.anomaly', 'ludeon.rimworld.odyssey')
if ($NoIdeology) { $dlcs = $dlcs | Where-Object { $_ -ne 'ludeon.rimworld.ideology' } }
$mods = @('brrainz.harmony', 'ludeon.rimworld') + $dlcs
if ($CombatExtended) { $mods += 'ceteam.combatextended' }
$mods += 'aoba.framework'
if ($Dmse) { $mods += @('aoba.deadmanswitch.core', 'aoba.deadmanswitch.expedition') }
if ($Exosuit) { $mods += 'aoba.exosuit.framework' }
$mods += @('aoba.roca.armory', 'aoba.roca.armory.autotest')

$xml = @('<?xml version="1.0" encoding="utf-8"?>', '<ModsConfigData>', "  <version>$version</version>", '  <activeMods>')
$xml += $mods | ForEach-Object { "    <li>$_</li>" }
$xml += @('  </activeMods>', '  <knownExpansions>')
$xml += $dlcs | ForEach-Object { "    <li>$_</li>" }
$xml += @('  </knownExpansions>', '</ModsConfigData>')
[IO.File]::WriteAllLines((Join-Path $data 'Config\ModsConfig.xml'), $xml, (New-Object Text.UTF8Encoding($false)))

Write-Host "Starting RimWorld (timeout $TimeoutMinutes min)..."
# Quoted: this mod's folder name has a space, and Start-Process joins the arguments with spaces.
$arguments = @('-quicktest', '-rocaautotest', "`"-savedatafolder=$data`"", "`"-rocareport=$report`"", "-rocaseed=$Seed", "-rocatimeout=$TimeoutMinutes")
if ($Only) { $arguments += "-rocaonly=$Only" }
$process = Start-Process -FilePath $exe -WorkingDirectory $game -ArgumentList $arguments -PassThru
if (-not $process.WaitForExit(($TimeoutMinutes + 2) * 60 * 1000)) {
    Write-Warning 'RimWorld did not quit in time; stopping it.'
    Stop-Process -Id $process.Id -Force
}
Write-Host "RimWorld exited with code $($process.ExitCode)."

if (Test-Path $report) {
    Get-Content -Encoding UTF8 $report
} else {
    Write-Warning "No report was written ($report)."
}
