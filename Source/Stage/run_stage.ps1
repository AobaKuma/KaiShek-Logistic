<#
  Starts RimWorld as a photo stage for the Workshop pictures: an isolated save-data folder, Exosuit Framework and
  RimWorld Animation Studio (Workshop 3814460236) enabled, your own mod list and saves untouched. Leaves the game running; see README.md.
#>
param([Parameter(Mandatory)][string]$Data, [int]$Width = 1680, [int]$Height = 945, [string[]]$Extra = @(), [switch]$NoBuild)

$ErrorActionPreference = 'Stop'
$game = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..\..')).Path
$userConfig = Join-Path ([Environment]::GetFolderPath('UserProfile')) 'AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Config'
if (Get-Process -Name RimWorld -ErrorAction SilentlyContinue) { throw 'RimWorld is running. Close it first.' }
if (-not $NoBuild) {
    dotnet build (Join-Path $PSScriptRoot 'ROCA_Stage.csproj') -c Release -nologo -v q "-p:BaseIntermediateOutputPath=$Data\obj\"
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
}
New-Item -ItemType Directory -Force (Join-Path $Data 'Config'), (Join-Path $Data 'Stage\in') | Out-Null
Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $Data 'Stage\ready'), (Join-Path $Data 'Stage\in\quit')

[xml]$p = Get-Content -Raw -Encoding UTF8 (Join-Path $userConfig 'Prefs.xml')
foreach ($pair in @(@('screenWidth', "$Width"), @('screenHeight', "$Height"), @('fullscreen', 'False'), @('devMode', 'False'), @('volumeMaster', '0'), @('runInBackground', 'True'))) {
    $node = $p.PrefsData.SelectSingleNode($pair[0])
    if ($node -eq $null) { $node = $p.PrefsData.AppendChild($p.CreateElement($pair[0])) }
    $node.InnerText = $pair[1]
}
$p.Save((Join-Path $Data 'Config\Prefs.xml'))

$version = ([xml](Get-Content -Raw -Encoding UTF8 (Join-Path $userConfig 'ModsConfig.xml'))).ModsConfigData.version
$dlcs = 'ludeon.rimworld.royalty', 'ludeon.rimworld.ideology', 'ludeon.rimworld.biotech', 'ludeon.rimworld.anomaly', 'ludeon.rimworld.odyssey'
$mods = @('brrainz.harmony', 'ludeon.rimworld') + $dlcs + $Extra + @('aoba.framework', 'aoba.exosuit.framework', 'aoba.roca.armory', 'animationstudio.rimworld.editor', 'aoba.roca.armory.stage')
$xml = @('<?xml version="1.0" encoding="utf-8"?>', '<ModsConfigData>', "  <version>$version</version>", '  <activeMods>') + ($mods | ForEach-Object { "    <li>$_</li>" }) + @('  </activeMods>', '  <knownExpansions>') + ($dlcs | ForEach-Object { "    <li>$_</li>" }) + @('  </knownExpansions>', '</ModsConfigData>')
[IO.File]::WriteAllLines((Join-Path $Data 'Config\ModsConfig.xml'), $xml, (New-Object Text.UTF8Encoding($false)))

$process = Start-Process -FilePath (Join-Path $game 'RimWorld.exe') -WorkingDirectory $game -ArgumentList @('-quicktest', '-rocastage', "`"-savedatafolder=$Data`"", '-logfile', "`"$Data\Player.log`"") -PassThru
Write-Host "RimWorld $($process.Id)"
$process.WaitForExit()
