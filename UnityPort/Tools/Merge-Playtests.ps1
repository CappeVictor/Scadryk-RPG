[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$InputDirectory,
    [Parameter(Mandatory)]
    [ValidatePattern('^[a-f0-9]{12}$')]
    [string]$ExpectedCommit,
    [Parameter(Mandatory)]
    [string]$OutputPath
)

$ErrorActionPreference = 'Stop'
$folders = @(Get-ChildItem -LiteralPath $InputDirectory -Directory)
if ($folders.Count -eq 0) { throw 'A pasta precisa conter uma subpasta por sessão.' }
$outputFile = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
if (Test-Path -LiteralPath $outputFile) { throw "Escolha um caminho novo para o relatório: $outputFile" }

$sessionsName = 'scadryk-sessions-v11.csv'
$attacksName = 'scadryk-attack-clarity-v2.csv'
$legacyAttacksName = 'scadryk-attack-clarity-v1.csv'
$legacyAttacksHeader = 'session_id,utc,phase,room,attack_patterns'
$ratingsName = 'PLAYTEST-RATINGS.csv'
$headers = @{
    $sessionsName = 'session_id,utc,phase,room,seconds,deaths,unclear_attacks,crescent,salt,tide,enemies_left,completed,current_entries,current_seconds,input_mode,seals_revealed,shallow_water_seconds,resonance_activations,salt_crosswind_seconds,crescent_available_seconds,salt_available_seconds,tide_available_seconds,hits_taken'
    $attacksName = "$legacyAttacksHeader,evidence,room_seconds"
    $ratingsName = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../PLAYTEST-RATINGS.csv') -TotalCount 1
}
$combined = @{}
foreach ($file in $headers.Keys) { $combined[$file] = [Collections.Generic.List[object]]::new() }

foreach ($folder in $folders) {
    $sessionId = $folder.Name
    if ($sessionId -cnotmatch '^[a-f0-9]{32}$') { throw "Subpasta sem session_id válido: $sessionId" }
    $manifestPath = Join-Path $folder.FullName 'SCADRYK_BUILD_INFO.txt'
    $manifest = @(Get-Content -LiteralPath $manifestPath)
    $commitLines = @($manifest | Where-Object { $_ -clike 'Commit: *' })
    if ($commitLines.Count -ne 1 -or $commitLines[0] -cne "Commit: $ExpectedCommit" -or
        $manifest -cnotcontains 'Source tree: clean' -or $manifest -cnotcontains 'Changed paths before build: 0') {
        throw "A sessão $sessionId precisa do manifesto limpo da revisão $ExpectedCommit."
    }
    foreach ($file in @($sessionsName, $attacksName, $ratingsName)) {
        $path = Join-Path $folder.FullName $file
        $legacyAttacks = $file -eq $attacksName -and -not (Test-Path -LiteralPath $path -PathType Leaf)
        if ($legacyAttacks) { $path = Join-Path $folder.FullName $legacyAttacksName }
        if ($file -ne $sessionsName -and -not (Test-Path -LiteralPath $path -PathType Leaf)) { continue }
        $expectedHeader = if ($legacyAttacks) { $legacyAttacksHeader } else { $headers[$file] }
        if ((Get-Content -LiteralPath $path -TotalCount 1) -cne $expectedHeader) {
            throw "Cabeçalho incompatível em $(Split-Path -Leaf $path) na sessão $sessionId."
        }
        $rows = @(Import-Csv -LiteralPath $path | Where-Object { $_.session_id -ceq $sessionId })
        if ($legacyAttacks) {
            $rows = @($rows | Select-Object session_id, utc, phase, room, attack_patterns,
                @{ Name = 'evidence'; Expression = { 'legacy' } }, room_seconds)
        }
        if ($file -eq $sessionsName -and $rows.Count -eq 0) { throw "Nenhuma linha de jogo para a sessão $sessionId." }
        if ($file -eq $sessionsName -and @($rows | Group-Object -Property phase, room | Where-Object { $_.Count -gt 1 }).Count -gt 0) {
            throw "Sala duplicada na sessão $sessionId."
        }
        foreach ($row in $rows) { $combined[$file].Add($row) }
    }
}

$tempRoot = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('Scadryk-merge-' + [guid]::NewGuid().ToString('N')))).FullName
try {
    foreach ($file in $headers.Keys) {
        $lines = @($headers[$file])
        if ($combined[$file].Count -gt 0) {
            $lines += $combined[$file] | ConvertTo-Csv -NoTypeInformation | Select-Object -Skip 1
        }
        [IO.File]::WriteAllLines((Join-Path $tempRoot $file), [string[]]$lines)
    }
    $parameters = @{
        SessionsPath = Join-Path $tempRoot $sessionsName
        AttackClarityPath = Join-Path $tempRoot $attacksName
        RatingsPath = Join-Path $tempRoot $ratingsName
        OutputPath = $outputFile
    }
    Write-Output "Revisão $ExpectedCommit | $($folders.Count) sessão(ões)"
    & (Join-Path $PSScriptRoot 'Summarize-Playtests.ps1') @parameters
}
finally {
    foreach ($file in $headers.Keys) {
        $path = Join-Path $tempRoot $file
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path }
    }
    Remove-Item -LiteralPath $tempRoot
}
