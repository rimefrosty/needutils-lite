# Generates the embedded monster drop table from rAthena's own databases:
#   Core/Meter/drops.tsv  ->  <monster id>\t<monster>\t<item id>\t<item>\t<rate in 1/10000>
#
# Run it again whenever you want to refresh the data:
#   powershell -ExecutionPolicy Bypass -File tools\generate-rathena-data.ps1
[CmdletBinding()]
param(
    [string]$OutDir,
    [string]$SourceDir,
    [string]$Branch = "master"
)

$ErrorActionPreference = "Stop"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

if (-not $OutDir) { $OutDir = Join-Path (Split-Path -Parent $PSScriptRoot) "Core\Meter" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$work = Join-Path ([System.IO.Path]::GetTempPath()) "rathena-db"
New-Item -ItemType Directory -Force -Path $work | Out-Null

function Get-Database([string]$name) {
    if ($SourceDir) {
        $existing = Join-Path $SourceDir "$name.yml"
        if (Test-Path $existing) { return $existing }
    }

    $target = Join-Path $work "$name.yml"
    if (-not (Test-Path $target)) {
        Write-Host "downloading $name.yml from rAthena ($Branch)"
        $uri = "https://raw.githubusercontent.com/rathena/rathena/$Branch/db/re/$name.yml"
        Invoke-WebRequest -UseBasicParsing -Uri $uri -OutFile $target
    }
    return $target
}

# --- item ids ------------------------------------------------------------------------------------
# rAthena splits the item database across three files; the Aegis name is what mob drops reference.
$items = @{}
$itemCount = 0

foreach ($name in @("item_db_equip", "item_db_usable", "item_db_etc")) {
    $path = Get-Database $name
    $id = 0
    $aegis = $null

    foreach ($line in [System.IO.File]::ReadLines($path)) {
        if ($line -match '^  - Id:\s*(\d+)') {
            $id = [int]$Matches[1]
            $aegis = $null
            continue
        }

        if ($line -match '^    AegisName:\s*(\S+)') {
            $aegis = $Matches[1].Trim("'").Trim('"')
            continue
        }

        if ($aegis -and $line -match '^    Name:\s*(.+?)\s*$') {
            $items[$aegis] = [pscustomobject]@{
                Id   = $id
                Name = $Matches[1].Trim().Trim("'").Trim('"')
            }
            $aegis = $null
            $itemCount++
        }
    }
}

Write-Host "items indexed: $itemCount"

# --- monster drops -------------------------------------------------------------------------------
$mobPath = Get-Database "mob_db"
$drops = New-Object System.Text.StringBuilder
$mobId = 0
$monster = $null
$inDrops = $false
$pendingItem = $null
$dropCount = 0
$seen = New-Object 'System.Collections.Generic.HashSet[string]'

foreach ($line in [System.IO.File]::ReadLines($mobPath)) {
    if ($line -match '^  - Id:\s*(\d+)') {
        $mobId = [int]$Matches[1]
        $monster = $null
        $inDrops = $false
        $pendingItem = $null
        continue
    }

    if (-not $monster -and $line -match '^    Name:\s*(.+?)\s*$') {
        $monster = $Matches[1].Trim().Trim("'").Trim('"')
        continue
    }

    if ($line -match '^    Drops:\s*$') {
        $inDrops = $true
        continue
    }

    if ($inDrops) {
        if ($line -match '^      - Item:\s*(\S+)') {
            $pendingItem = $Matches[1].Trim("'").Trim('"')
            continue
        }

        if ($pendingItem -and $line -match '^        Rate:\s*(\d+)') {
            $rate = [int]$Matches[1]
            if ($rate -gt 0 -and $monster -and $mobId -gt 0) {
                $itemId = 0
                $itemName = ($pendingItem -replace '_', ' ').Trim()
                if ($items.ContainsKey($pendingItem)) {
                    $itemId = $items[$pendingItem].Id
                    $itemName = $items[$pendingItem].Name
                }

                $key = "$mobId`t$itemId"
                if ($seen.Add($key)) {
                    [void]$drops.AppendLine("$mobId`t$monster`t$itemId`t$itemName`t$rate")
                    $dropCount++
                }
            }
            $pendingItem = $null
            continue
        }

        if ($line -match '^    \S' -or $line -match '^  \S') {
            $inDrops = $false
            $pendingItem = $null
        }
    }
}

$outPath = Join-Path $OutDir "drops.tsv"
[System.IO.File]::WriteAllText($outPath, $drops.ToString(), (New-Object System.Text.UTF8Encoding($false)))
Write-Host ("wrote {0} ({1:N0} bytes), {2} drop lines" -f $outPath, (Get-Item $outPath).Length, $dropCount)
