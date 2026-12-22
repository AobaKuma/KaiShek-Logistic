<#
  Renders the placeholder icons in Source\Art\Icons\*.svg to PNG textures with headless Chrome (or Edge).

    Command_*.svg -> Textures\UI\Commands\ROCA\<name>.png   (rank gizmos)
    Ability_*.svg -> Textures\UI\Abilities\ROCA\<name>.png  (ability gizmos)
    Building_*.svg -> Textures\Things\Building\Misc\ROCA\<name>.png (rendered at 4x)
    Icon_*.svg    -> Textures\UI\Abilities\ROCA\<name>.png          (UBGL fire-mode icons)
    Item_*.svg    -> Textures\Things\Pawn\Humanlike\Apparel\ROCA\<name>\<name>.png   (thing graphic and inventory icon)

  Usage:  powershell -ExecutionPolicy Bypass -File Source\Art\render_icons.ps1 [-Size 128] [-Filter Building_*]
#>
param([int]$Size = 128, [string]$Filter = '*')

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$browser = @(
    "$env:ProgramFiles\Google\Chrome\Application\chrome.exe",
    "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $browser) { throw 'Chrome or Edge is needed to render the SVGs.' }

$targets = @{ 'Command' = 'Textures\UI\Commands\ROCA'; 'Ability' = 'Textures\UI\Abilities\ROCA'; 'Item' = 'Textures\Things\Pawn\Humanlike\Apparel\ROCA'; 'Building' = 'Textures\Things\Building\Misc\ROCA'; 'Icon' = 'Textures\UI\Abilities\ROCA' }
$renderProfile = Join-Path ([IO.Path]::GetTempPath()) 'roca_icon_render'
New-Item -ItemType Directory -Force $renderProfile | Out-Null

foreach ($svg in Get-ChildItem (Join-Path $PSScriptRoot "Icons\$Filter.svg")) {
    $kind, $name = $svg.BaseName -split '_', 2
    if (-not $targets.ContainsKey($kind)) { Write-Warning "Skipping $($svg.Name): unknown prefix."; continue }
    $dir = Join-Path $root $targets[$kind]
    # Item icons are apparel, which gets one folder per item as in vanilla.
    if ($kind -eq 'Item') { $dir = Join-Path $dir $name }
    New-Item -ItemType Directory -Force $dir | Out-Null
    $png = Join-Path $dir "$name.png"
    $url = 'file:///' + ($svg.FullName -replace '\\', '/')
    # The SVGs are drawn on a 128 canvas; zoom scales them to the requested size.
    $zoom = $Size / 128
    if ($kind -eq 'Building') { $zoom *= 4 }
    # UI icons are 256 px, matching Fortified Features Framework. Their editable masters are Krita\*.kra.
    if ($kind -in 'Command', 'Ability', 'Icon') { $zoom *= 2 }
    if (Test-Path $png) { Remove-Item $png }
    # Start-Process, not &: Windows PowerShell turns Chrome's harmless stderr lines into errors.
    $chromeArgs = @('--headless=new', '--disable-gpu', '--hide-scrollbars', "`"--user-data-dir=$renderProfile`"",
        '--default-background-color=00000000', "--force-device-scale-factor=$zoom", '--window-size=128,128',
        "`"--screenshot=$png`"", "`"$url`"")
    Start-Process -FilePath $browser -ArgumentList $chromeArgs -Wait -WindowStyle Hidden -RedirectStandardError (Join-Path $renderProfile 'stderr.txt')
    if (-not (Test-Path $png)) { throw "Rendering $($svg.Name) failed." }
    Write-Host "$($svg.Name) -> $($png.Substring($root.Length + 1))"
}
