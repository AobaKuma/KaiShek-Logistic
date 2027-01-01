<#
  Runs the in-game UI test of Relics Of Combined Armageddon (ROCA_Scenario) and screenshots every UI the mod adds.

  Builds ROCA.dll and the harness (into <RimWorld>\Mods\_ROCA_AutoTest), then starts RimWorld with its own
  save-data folder (Source\AutoTest\bin\run) so your real mod list, saves and settings are not touched. The game
  starts the scenario by itself, opens each UI, captures it, writes the report and quits.

  Report:      Source\AutoTest\bin\run\ROCA_AutoTest_Report.txt
  Screenshots: Source\AutoTest\bin\run\Screenshots\*.png
  Usage:  powershell -ExecutionPolicy Bypass -File Source\AutoTest\run_autotest.ps1 [-Seed abc] [-TimeoutMinutes 20] [-Width 1600 -Height 900] [-CombatExtended] [-NoIdeology] [-NoBiotech] [-Dmse] [-Exosuit] [-MuzzleFlash] [-Only storage,outpost]
  A second run beside the first: start the first one, and once its game is up, -NoBuild -Run run2 (own folder bin\run2).
  -Only picks test groups: core (all UI sections and quests), card (rank on the character card), unit, supply, exchange (merit for infantry and stored cargo), mortar, airdefense, antiarmor, atgm (every anti-tank missile in flight), age (service age limit), blackbox (M12 and the crashed transports), services (garrison, medical, chemical and maintenance companies), aviation (airborne special service and airlift support squadrons), freight (supply deliveries by liaison transport, loading dock), armor (needs -Exosuit for the full test), modules (Avenger modules, needs -Exosuit), drone (the Avenger without a pilot, needs -Exosuit), attach, warehouse (storage terms and the warehouse room), storagelevels (the storage order of each cooperation level), storage, outpost, rewards, training (also part of core), synthroid, mechs, carrier (loitering munitions of the machine gun carrier), walkerguns (main guns of the armoured walker), walkersmoke (its smoke grenades), type59 (Type 59 pictures and its roof machine gun), pawnkinds, uniform, pouch, guns, transport (liaison transport beside the imperial shuttle), canteen (canteen transport and its visit as a trader), radio, coverall, flight, helmets (M1, PASGT, NVG pouch), crates (storage crates), containers (the unlock button of the supply containers), hazards (danger labels and liquid cargo), signs (fire division sign), floors (PU floor), progression (research tree and carrying over old saves), bossgroup (decoy station, boss groups and intelligence), credit (time in rank credit and the in-service course), campaign (cooperation levels, situation line, M10, older saves), factions (the mod's factions in new worlds and older saves), norimco (who NORIMCO is hostile to, before and after joining the command), pilot (M11 pilot rescue), stinger, mask, nvg, ce (needs -CombatExtended), bunk (four-berth bunk bed), locker, statues (statue and bust), bronze (living bronze, Anomaly), casualties, firstaid (combat first aid), muzzleflash (needs -MuzzleFlash; add -Exosuit for the T82), translations. Default: all.
#>
param(
    [string]$Seed = "rocaautotest",
    [int]$TimeoutMinutes = 20,
    [int]$Width = 1600,
    [int]$Height = 900,
    [switch]$CombatExtended,
    [switch]$NoIdeology,
    [switch]$NoBiotech,
    [switch]$Dmse,
    [switch]$Exosuit,
    [switch]$MuzzleFlash,
    [string]$Only = "",
    [string]$Language = "",
    [string]$Run = "run",
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$game = (Resolve-Path (Join-Path $here '..\..\..\..')).Path
$exe = Join-Path $game 'RimWorld.exe'
$data = Join-Path $here "bin\$Run"
$report = Join-Path $data 'ROCA_AutoTest_Report.txt'
$userConfig = Join-Path ([Environment]::GetFolderPath('UserProfile')) 'AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Config'

if (-not $NoBuild) {
if (Get-Process -Name RimWorld -ErrorAction SilentlyContinue) {
    throw 'RimWorld is running. Close it first: the game locks the mod assemblies.'
}

Write-Host 'Building ROCA.dll...'
dotnet build (Join-Path $here '..\ROCALogistic\ROCALogistic.csproj') -c Release -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Mod build failed.' }
Write-Host 'Building the harness...'
dotnet build (Join-Path $here 'ROCA_AutoTest.csproj') -c Release -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Harness build failed.' }
}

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
    if ($Language) { $d.SelectSingleNode('langFolderName').InnerText = (Get-ChildItem (Join-Path $game 'Data\Core\Languages') | Where-Object { $_.Name -like "$Language*" } | Select-Object -First 1).BaseName }
    $p.Save($prefsOut)
}

$version = '1.7'
$userMods = Join-Path $userConfig 'ModsConfig.xml'
if (Test-Path $userMods) { $version = ([xml](Get-Content -Raw -Encoding UTF8 $userMods)).ModsConfigData.version }

$dlcs = @('ludeon.rimworld.royalty', 'ludeon.rimworld.ideology', 'ludeon.rimworld.biotech', 'ludeon.rimworld.anomaly', 'ludeon.rimworld.odyssey')
if ($NoIdeology) { $dlcs = $dlcs | Where-Object { $_ -ne 'ludeon.rimworld.ideology' } }
if ($NoBiotech) { $dlcs = $dlcs | Where-Object { $_ -ne 'ludeon.rimworld.biotech' } }
$mods = @('brrainz.harmony', 'ludeon.rimworld') + $dlcs
if ($CombatExtended) { $mods += 'ceteam.combatextended' }
$mods += 'aoba.framework'
if ($Dmse) { $mods += @('aoba.deadmanswitch.core', 'aoba.deadmanswitch.expedition') }
if ($Exosuit) { $mods += 'aoba.exosuit.framework' }
if ($MuzzleFlash) { $mods += 'issaczhuang.muzzleflash' }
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
