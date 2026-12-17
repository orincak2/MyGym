[CmdletBinding()]
param([Parameter(Mandatory)][string]$DatasetPath)
$ErrorActionPreference = 'Stop'
$dataset = @{}
Get-Content -Raw -Encoding utf8 -LiteralPath (Join-Path $DatasetPath 'data/exercises.json') |
    ConvertFrom-Json | ForEach-Object { $dataset.Add($_.id, $_) }
$inputs = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*-sk.tsv' | Sort-Object Name
$seen = [System.Collections.Generic.HashSet[string]]::new()
$records = [System.Collections.Generic.List[object]]::new()
$options = [System.Collections.Generic.List[object]]::new()
$media = [System.Collections.Generic.List[object]]::new()
foreach ($inputFile in $inputs) {
    foreach ($row in Get-Content -Encoding utf8 -LiteralPath $inputFile.FullName) {
        if ([string]::IsNullOrWhiteSpace($row)) { continue }
        $source, $name, $muscle, $movement, $scheme, $side, $setup, $group, $focus, $instructions = $row.Split('|', 10)
        if (!$dataset.ContainsKey($source) -or !$seen.Add($source) -or !$instructions -or !$group -or !$focus -or !$setup -or $setup -eq '-') {
            throw "Chybný preklad alebo duplicita pri zdroji $source"
        }
        $item = $dataset[$source]
        $id = '6ae14fea-82ea-4ea3-9000-' + $source.PadLeft(12, '0')
        $steps = @($instructions -split '(?<=[.!?])\s+(?=[A-ZÁČĎÉÍĽŇÓŠŤÚÝŽ])')
        if ($steps.Count -notin 4,5 -or $steps.Where({ [string]::IsNullOrWhiteSpace($_) }).Count) {
            throw "Cvik $source potrebuje štyri alebo päť krátkych krokov."
        }
        $records.Add([ordered]@{
            id = $id
            sourceId = $source
            name = $name
            description = $instructions
            original = $item.instructions.en
            steps = $steps
            muscle = $muscle
            movement = $movement
            sourceEquipment = $item.equipment
            scheme = [Array]::IndexOf(@('ExternalLoad','Bodyweight','Assisted','Duration','Cardio'), $scheme)
            defaultSide = [Array]::IndexOf(@('Both','Left','Right','SharedDumbbells'), $side)
            curated = $inputFile.Name -eq 'source-sk.tsv'
            mediaKey = "gymvisual-$source"
            targetGroup = $group
            focus = @($focus.Split(','))
        })
        $options.Add([ordered]@{ exerciseId = $id; components = @($setup -split '\+' | Where-Object { $_ -ne 'free' }) })
        $media.Add([ordered]@{ key = "gymvisual-$source"; sourceId = $source; attribution = '© Gym visual — https://gymvisual.com/'; rightsStatus = 'awaiting-app-permission'; relativePath = $null; sha256 = $null; width = 180; height = 180 })
    }
}
if ($records.Count -eq 0 -or @($records | Where-Object { $_.scheme -lt 0 -or $_.defaultSide -lt 0 -or !$_.original }).Count) {
    throw 'Záznamy neprešli obsahovou validáciou'
}
$out = Join-Path $PSScriptRoot '../MyGym.Infrastructure/Content'
New-Item -Path $out -ItemType Directory -Force | Out-Null
function Write-Json([string]$Name, [object]$Value) {
    $json = (ConvertTo-Json -Depth 8 -InputObject $Value).Replace([string][char]13 + [char]10, [string][char]10)
    [System.IO.File]::WriteAllText((Join-Path $out $Name), $json + [char]10)
}
Write-Json 'exercises.sk.json' $records.ToArray()
Write-Json 'execution-options.json' $options.ToArray()
Write-Json 'media-manifest.json' $media.ToArray()
$hashes = [ordered]@{}
foreach ($file in 'exercises.sk.json','execution-options.json','media-manifest.json') {
    $hashes[$file] = (Get-FileHash -LiteralPath (Join-Path $out $file) -Algorithm SHA256).Hash.ToLowerInvariant()
}
Write-Json 'manifest.json' ([ordered]@{
    contentVersion = 3
    sourceCommit = '7455efae41b330c265e7cd4b78dfa848e7ce5ebd'
    total = $records.Count
    curated = @($records | Where-Object curated).Count
    hashes = $hashes
})
Copy-Item -LiteralPath (Join-Path $DatasetPath 'LICENSE') -Destination (Join-Path $PSScriptRoot 'EXERCISES-DATASET-LICENSE.txt')
Copy-Item -LiteralPath (Join-Path $DatasetPath 'NOTICE.md') -Destination (Join-Path $PSScriptRoot 'EXERCISES-DATASET-NOTICE.md')
Write-Output "Katalóg: $($records.Count), jadro: $(@($records | Where-Object curated).Count)"
