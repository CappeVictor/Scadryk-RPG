[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$summaryScript = Join-Path $PSScriptRoot 'Summarize-Playtests.ps1'
$fixtureRoot = Join-Path ([IO.Path]::GetTempPath()) ('Scadryk-playtest-tests-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixtureRoot | Out-Null

function Assert-Condition([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

function Invoke-Summary([string]$RatingsFile, [string]$SessionId, [string]$SessionsFile = 'sessions.csv') {
    $warnings = @()
    $parameters = @{
        SessionsPath = Join-Path $fixtureRoot $SessionsFile
        RatingsPath = Join-Path $fixtureRoot $RatingsFile
        WarningVariable = 'warnings'
    }
    if (-not [string]::IsNullOrWhiteSpace($SessionId)) { $parameters.SessionId = $SessionId }
    $captured = (& $summaryScript @parameters 2>&1 | Out-String)
    if ($LASTEXITCODE -and $LASTEXITCODE -ne 0) { throw "O resumo falhou: $captured" }
    return [pscustomobject]@{ Output = $captured; Warnings = @($warnings) }
}

try {
    $sessionHeader = 'session_id,phase,room,seconds,deaths,unclear_attacks,crescent,salt,tide,enemies_left,completed,current_entries,current_seconds,input_mode,seals_revealed,shallow_water_seconds,resonance_activations,salt_crosswind_seconds,crescent_available_seconds,salt_available_seconds,tide_available_seconds,hits_taken'
    $sessionRows = @(
        'beginner,1,1,60,0,0,0,0,0,0,true,0,0,keyboard,0,0,0,7,0,0,0,2',
        'beginner,2,1,60,0,0,2,0,0,0,true,0,0,keyboard,0,0,0,0,60,0,0,1',
        'beginner,3,1,60,0,0,1,2,0,0,true,0,0,keyboard,0,0,0,0,60,60,0,0',
        'beginner,3,3,60,0,0,1,2,3,0,true,0,0,keyboard,0,0,0,0,60,60,30,3',
        'intermediate1,1,1,60,0,0,0,0,0,0,true,0,0,keyboard,0,0,0,0,0,0,0,0',
        'intermediate2,1,2,60,0,0,0,0,0,0,true,0,0,keyboard,0,0,0,4,0,0,0,0'
    )
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'sessions.csv'), ($sessionHeader + "`n" + ($sessionRows -join "`n") + "`n"), [Text.UTF8Encoding]::new($false))
    $emptySessionIdPath = Join-Path $fixtureRoot 'empty-session-id.csv'
    [IO.File]::WriteAllText($emptySessionIdPath, ($sessionHeader + "`n" + ',1,1,60,0,0,0,0,0,0,true,0,0,keyboard,0,0,0,7,0,0,0,0' + "`n"), [Text.UTF8Encoding]::new($false))

    $ratingHeader = 'session_id,experience,objectives,optional_secret,attack_readability,controls,power_use,combo_readability,environmental_mechanics,audio_mix,memory_readability,memory_audio,secret_audio,portal_readability,death_fairness,accessibility_options,reduced_flashes,reduced_shake,high_contrast_warnings,text_scaling,visual_warnings_without_audio'
    $ratingRows = @(
        'beginner,iniciante,4,4,4,4,4,4,4,4,4,4,4,4,4,4,3,4,5,4,5',
        'intermediate1,intermediária,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4',
        'intermediate2,intermediária,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4'
    )
    $ratingsPath = Join-Path $fixtureRoot 'ratings.csv'
    [IO.File]::WriteAllText($ratingsPath, ($ratingHeader + "`n" + ($ratingRows -join "`n") + "`n"), [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'empty-ratings.csv'), ($ratingHeader + "`n"), [Text.UTF8Encoding]::new($false))
    $orphanRatingsPath = Join-Path $fixtureRoot 'orphan-ratings.csv'
    $orphanRating = 'unknown-session,experiente,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4'
    [IO.File]::WriteAllText($orphanRatingsPath, ($ratingHeader + "`n" + ($ratingRows -join "`n") + "`n" + $orphanRating + "`n"), [Text.UTF8Encoding]::new($false))

    $partial = Invoke-Summary 'ratings.csv'
    Assert-Condition ($partial.Output.Contains('Cobertura das avaliações')) 'A tabela de cobertura não foi impressa.'
    Assert-Condition ($partial.Output.Contains('accessibility_options') -and $partial.Output.Contains('reduced_flashes')) 'As avaliações de acessibilidade não foram incluídas nas médias.'
    Assert-Condition (($partial.Warnings.Count -eq 2) -and (($partial.Warnings -join "`n") -match "iniciante.*faltam 1") -and (($partial.Warnings -join "`n") -match "experiente.*faltam 2")) 'As lacunas das amostras parciais não foram avisadas corretamente.'
    $emptySessionIdRejected = $false
    try { Invoke-Summary 'ratings.csv' '' 'empty-session-id.csv' | Out-Null }
    catch { $emptySessionIdRejected = $_.Exception.Message -match 'linha\(s\) sem session_id' }
    Assert-Condition $emptySessionIdRejected 'Uma sessão sem ID foi agrupada como tentativa válida.'
    $orphan = Invoke-Summary 'orphan-ratings.csv'
    Assert-Condition (($orphan.Warnings.Count -eq 3) -and (($orphan.Warnings -join "`n") -match "unknown-session.*não corresponde a nenhuma sessão") -and
        (($orphan.Warnings -join "`n") -match "experiente.*faltam 2")) 'Uma ficha órfã foi descartada sem aviso ou alterou a cobertura das sessões válidas.'
    $filtered = Invoke-Summary 'ratings.csv' 'beginner'
    Assert-Condition (($filtered.Warnings.Count -eq 3) -and $filtered.Output.Contains('beginner') -and
        -not $filtered.Output.Contains('intermediate1') -and -not $filtered.Output.Contains('intermediate2') -and
        -not (($filtered.Warnings -join "`n") -match 'não corresponde a nenhuma sessão')) 'Filtrar uma sessão classificou as fichas de outras sessões conhecidas como órfãs ou manteve linhas fora do filtro.'
    $filteredOrphan = Invoke-Summary 'orphan-ratings.csv' 'beginner'
    $filteredOrphanWarnings = $filteredOrphan.Warnings -join "`n"
    Assert-Condition (($filteredOrphan.Warnings.Count -eq 4) -and
        (($filteredOrphanWarnings -match 'não corresponde a nenhuma sessão').Count -eq 1) -and
        -not $filteredOrphanWarnings.Contains('intermediate1') -and -not $filteredOrphanWarnings.Contains('intermediate2') -and
        $filteredOrphan.Output.Contains('beginner') -and -not $filteredOrphan.Output.Contains('intermediate1')) 'O filtro de sessão não distinguiu fichas órfãs de fichas pertencentes a outras sessões carregadas.'
    $v11SummaryPath = Join-Path $fixtureRoot 'v11-summary.csv'
    & $summaryScript -SessionsPath (Join-Path $fixtureRoot 'sessions.csv') -OutputPath $v11SummaryPath | Out-Null
    $v11Rows = @(Import-Csv -LiteralPath $v11SummaryPath)
    $beginnerOpeningRow = $v11Rows | Where-Object { $_.session_id -eq 'beginner' -and $_.phase -eq '1' -and $_.room -eq '1' }
    Assert-Condition ($beginnerOpeningRow.salt_crosswind_seconds -eq '7' -and $beginnerOpeningRow.hits_taken -eq '2') 'O resumo v11 perdeu a exposição à corrente de sal ou os golpes recebidos.'
    $beginnerPowerRows = @($v11Rows | Where-Object session_id -eq 'beginner')
    $lockedCrescentRoom = $beginnerPowerRows | Where-Object { $_.phase -eq '1' -and $_.room -eq '1' }
    $crescentRoom = $beginnerPowerRows | Where-Object { $_.phase -eq '2' -and $_.room -eq '1' }
    $saltRoom = $beginnerPowerRows | Where-Object { $_.phase -eq '3' -and $_.room -eq '1' }
    $tideRoom = $beginnerPowerRows | Where-Object { $_.phase -eq '3' -and $_.room -eq '3' }
    Assert-Condition ([string]::IsNullOrWhiteSpace($lockedCrescentRoom.crescent_uses_per_active_minute) -and
        [double]$crescentRoom.crescent_uses_per_active_minute -eq 2 -and
        [double]$saltRoom.salt_uses_per_active_minute -eq 2 -and
        [double]$tideRoom.tide_uses_per_active_minute -eq 6 -and
        [double]$tideRoom.tide_available_seconds -eq 30) 'A frequência por sala incluiu poder bloqueado ou usou o tempo anterior ao desbloqueio.'
    $rateSummary = & $summaryScript -SessionsPath (Join-Path $fixtureRoot 'sessions.csv') 2>&1 | Out-String
    Assert-Condition ($rateSummary.Contains('beginner: Crescente 1.33/min; Estouro 2/min; Rompante 6/min') -and $rateSummary.Contains('hits_taken')) 'O resumo por sessão omitiu frequência normalizada pelos segundos reais ou contagem de golpes recebidos.'

    $balanceSessions = Join-Path $fixtureRoot 'balance.csv'
    $balanceAttacks = Join-Path $fixtureRoot 'balance-attacks.csv'
    $balanceDetails = Join-Path $fixtureRoot 'balance-details.csv'
    [IO.File]::WriteAllLines($balanceSessions, @(
        $sessionHeader,
        'first,1,3,40,1,2,2,0,0,0,true,0,0,keyboard,0,0,0,0,20,0,0,2',
        'second,1,3,80,2,1,1,0,0,0,true,0,0,keyboard,0,0,0,0,10,0,0,4',
        'third,1,3,500,0,0,0,0,0,1,false,0,0,keyboard,0,0,0,0,0,0,0,1'
    ))
    [IO.File]::WriteAllLines($balanceAttacks, @(
        'session_id,utc,phase,room,attack_patterns',
        'first,2026-11-28T00:00:00Z,1,3,Raízes | Pulso',
        'first,2026-11-28T00:00:05Z,1,3,Raízes',
        'second,2026-11-28T00:00:08Z,1,3,Raízes',
        'orphan,2026-11-28T00:00:10Z,1,3,Evento órfão'
    ))
    $balance = & $summaryScript -SessionsPath $balanceSessions -AttackClarityPath $balanceAttacks -OutputPath $balanceDetails | Out-String
    $firstBalanceRow = Import-Csv -LiteralPath $balanceDetails | Where-Object session_id -eq 'first'
    Assert-Condition ($firstBalanceRow.crescent_uses_per_active_minute -eq '6') 'O primeiro guardião omitiu o poder usado após o desbloqueio.'
    Assert-Condition ($balance -match '(?m)^Bosque alagado 3\s+3\s+2\s+60(?:[,.]00)?\s+3(?:[,.]00)?\s+7(?:[,.]00)?\s+3(?:[,.]00)?\s+6(?:[,.]00)?\s*$') 'A mediana incluiu uma tentativa incompleta ou o resumo da sala perdeu contagens e frequência.'
    Assert-Condition ($balance -match '(?m)^\s*1\s+3\s+Raízes\s+registro anterior\s+3\s+2\s*$' -and
        $balance -match '(?m)^\s*1\s+3\s+Pulso\s+registro anterior\s+1\s+1\s*$' -and -not $balance.Contains('Evento órfão')) 'As marcações simultâneas, sessões distintas ou eventos órfãos foram contabilizados incorretamente.'

    $v10Header = ($sessionHeader -split ',') | Where-Object { $_ -ne 'hits_taken' }
    $v10Rows = @($sessionRows | ForEach-Object { (($_ -split ',') | Select-Object -First 21) -join ',' })
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'v10.csv'), (($v10Header -join ',') + "`n" + ($v10Rows -join "`n") + "`n"), [Text.UTF8Encoding]::new($false))
    $v10LegacySummaryPath = Join-Path $fixtureRoot 'v10-legacy-summary.csv'
    & $summaryScript -SessionsPath (Join-Path $fixtureRoot 'v10.csv') -OutputPath $v10LegacySummaryPath | Out-Null
    $v10LegacyRows = @(Import-Csv -LiteralPath $v10LegacySummaryPath)
    $v10LegacyBeginner = $v10LegacyRows | Where-Object { $_.session_id -eq 'beginner' -and $_.phase -eq '1' -and $_.room -eq '1' }
    Assert-Condition ($v10LegacyBeginner.hits_taken -eq '0') 'CSV v10 sem golpes recebidos não usou o fallback seguro.'

    $v9Header = $v10Header | Where-Object { $_ -notin @('crescent_available_seconds', 'salt_available_seconds', 'tide_available_seconds') }
    $v9Rows = @($v10Rows | ForEach-Object { (($_ -split ',') | Select-Object -First 18) -join ',' })
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'v9.csv'), (($v9Header -join ',') + "`n" + ($v9Rows -join "`n") + "`n"), [Text.UTF8Encoding]::new($false))
    $v9SummaryPath = Join-Path $fixtureRoot 'v9-summary.csv'
    & $summaryScript -SessionsPath (Join-Path $fixtureRoot 'v9.csv') -OutputPath $v9SummaryPath | Out-Null
    $v9RowsOut = @(Import-Csv -LiteralPath $v9SummaryPath)
    $v9TideRoom = $v9RowsOut | Where-Object { $_.session_id -eq 'beginner' -and $_.phase -eq '3' -and $_.room -eq '3' }
    Assert-Condition ([double]$v9TideRoom.tide_uses_per_active_minute -eq 3) 'CSV v9 não preservou a estimativa histórica de disponibilidade por sala.'

    $legacyHeader = $v9Header | Where-Object { $_ -ne 'salt_crosswind_seconds' }
    $legacyRows = @($v9Rows | ForEach-Object { (($_ -split ',') | Select-Object -First 17) -join ',' })
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'legacy-v8.csv'), (($legacyHeader -join ',') + "`n" + ($legacyRows -join "`n") + "`n"), [Text.UTF8Encoding]::new($false))
    $legacySummaryPath = Join-Path $fixtureRoot 'legacy-summary.csv'
    & $summaryScript -SessionsPath (Join-Path $fixtureRoot 'legacy-v8.csv') -OutputPath $legacySummaryPath | Out-Null
    $legacyRowsOut = @(Import-Csv -LiteralPath $legacySummaryPath)
    $legacyBeginnerOpeningRow = $legacyRowsOut | Where-Object { $_.session_id -eq 'beginner' -and $_.phase -eq '1' -and $_.room -eq '1' }
    Assert-Condition ($legacyBeginnerOpeningRow.salt_crosswind_seconds -eq '0') 'CSV v8 legado não recebeu zero seguro para a nova métrica.'

    $empty = Invoke-Summary 'empty-ratings.csv'
    Assert-Condition ($empty.Output.Contains('Cobertura das avaliações') -and $empty.Warnings.Count -eq 3) 'O CSV sem respostas não mostrou os três grupos pendentes.'

    [IO.File]::WriteAllText($ratingsPath, ($ratingHeader + "`n" + ($ratingRows[0] + "`n" + $ratingRows[0]) + "`n"), [Text.UTF8Encoding]::new($false))
    $duplicateRejected = $false
    try { & $summaryScript -SessionsPath (Join-Path $fixtureRoot 'sessions.csv') -RatingsPath $ratingsPath *> $null }
    catch { $duplicateRejected = $_.Exception.Message -match 'Mais de uma ficha' }
    Assert-Condition $duplicateRejected 'Fichas duplicadas para a mesma sessão não foram rejeitadas.'

    $invalidRow = 'beginner,iniciante,9,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4'
    [IO.File]::WriteAllText($ratingsPath, ($ratingHeader + "`n" + $invalidRow + "`n"), [Text.UTF8Encoding]::new($false))
    $invalidRatingRejected = $false
    try { & $summaryScript -SessionsPath (Join-Path $fixtureRoot 'sessions.csv') -RatingsPath $ratingsPath *> $null }
    catch { $invalidRatingRejected = $_.Exception.Message -match 'precisa ser de 1 a 5' }
    Assert-Condition $invalidRatingRejected 'A nota fora da escala de 1 a 5 não foi rejeitada.'

    $mergeScript = Join-Path $PSScriptRoot 'Merge-Playtests.ps1'
    $returnRoot = Join-Path $fixtureRoot 'returns'
    $firstId = '11111111111111111111111111111111'
    $secondId = '22222222222222222222222222222222'
    $firstReturn = [IO.Directory]::CreateDirectory((Join-Path $returnRoot $firstId)).FullName
    $secondReturn = [IO.Directory]::CreateDirectory((Join-Path $returnRoot $secondId)).FullName
    $commit = 'abcdef123456'
    $manifest = @("Commit: $commit", 'Source tree: clean', 'Changed paths before build: 0')
    $firstSessionRow = $sessionRows[0].Replace('beginner,', "$firstId,2026-11-28T13:00:00Z,")
    $secondSessionRow = $sessionRows[4].Replace('intermediate1,', "$secondId,2026-11-28T13:00:00Z,")
    $returnHeader = $sessionHeader.Replace('session_id,', 'session_id,utc,')
    foreach ($returnFolder in @($firstReturn, $secondReturn)) {
        Set-Content -LiteralPath (Join-Path $returnFolder 'SCADRYK_BUILD_INFO.txt') -Value $manifest
        Set-Content -LiteralPath (Join-Path $returnFolder 'scadryk-sessions-v11.csv') -Value @($returnHeader, $firstSessionRow, $secondSessionRow)
    }
    Set-Content -LiteralPath (Join-Path $firstReturn 'scadryk-attack-clarity-v1.csv') -Value @(
        'session_id,utc,phase,room,attack_patterns',
        "$firstId,2026-11-28T13:00:00Z,1,1,`"raízes, perto da margem`"")
    Set-Content -LiteralPath (Join-Path $secondReturn 'scadryk-attack-clarity-v2.csv') -Value @(
        'session_id,utc,phase,room,attack_patterns,evidence,room_seconds',
        "$secondId,2026-11-28T13:00:00Z,1,1,Raízes,hit,8.40",
        "$secondId,2026-11-28T13:00:02Z,1,1,Raízes,active,10.40")
    Set-Content -LiteralPath (Join-Path $firstReturn 'PLAYTEST-RATINGS.csv') -Value @(
        $ratingHeader, $ratingRows[0].Replace('beginner,', "$firstId,"))
    $mergedPath = Join-Path $fixtureRoot 'merged.csv'
    $mergeText = & $mergeScript -InputDirectory $returnRoot -ExpectedCommit $commit -OutputPath $mergedPath | Out-String
    $mergedRows = @(Import-Csv -LiteralPath $mergedPath)
    Assert-Condition ($mergedRows.Count -eq 2 -and $firstId -in $mergedRows.session_id -and $secondId -in $mergedRows.session_id -and
        'raízes, perto da margem' -in $mergedRows.attack_patterns -and $mergeText.Contains('Cobertura das avaliações') -and
        $mergeText.Contains('registro anterior') -and $mergeText.Contains('golpe recebido') -and $mergeText.Contains('aviso ou projétil ativo')) 'A coleta perdeu a origem ou duplicou registros de participantes.'

    $wrongBuildPath = Join-Path $fixtureRoot 'wrong-build.csv'
    Set-Content -LiteralPath (Join-Path $secondReturn 'SCADRYK_BUILD_INFO.txt') -Value @('Commit: 999999999999', 'Source tree: clean', 'Changed paths before build: 0')
    $wrongBuildRejected = $false
    try { & $mergeScript -InputDirectory $returnRoot -ExpectedCommit $commit -OutputPath $wrongBuildPath | Out-Null }
    catch { $wrongBuildRejected = $_.Exception.Message -like '*precisa do manifesto limpo*' }
    Assert-Condition ($wrongBuildRejected -and -not (Test-Path -LiteralPath $wrongBuildPath)) 'A coleta aceitou uma revisão diferente.'

    Set-Content -LiteralPath (Join-Path $secondReturn 'SCADRYK_BUILD_INFO.txt') -Value $manifest
    Set-Content -LiteralPath (Join-Path $secondReturn 'scadryk-sessions-v11.csv') -Value @($returnHeader, $secondSessionRow, $secondSessionRow)
    $duplicateRoomRejected = $false
    try { & $mergeScript -InputDirectory $returnRoot -ExpectedCommit $commit -OutputPath $wrongBuildPath | Out-Null }
    catch { $duplicateRoomRejected = $_.Exception.Message -like '*Sala duplicada*' }
    Assert-Condition $duplicateRoomRejected 'A coleta aceitou a mesma sala duas vezes na sessão.'

    Write-Output 'PASS: balanceamento por sala, padrões de ataque, CSVs v11/v10/v9/v8 e coleta de duas máquinas.'
}
finally {
    foreach ($name in @('sessions.csv', 'empty-session-id.csv', 'ratings.csv', 'empty-ratings.csv', 'orphan-ratings.csv', 'v11-summary.csv', 'v10.csv', 'v10-legacy-summary.csv', 'v9.csv', 'v9-summary.csv', 'legacy-v8.csv', 'legacy-summary.csv', 'merged.csv', 'wrong-build.csv', 'balance.csv', 'balance-attacks.csv', 'balance-details.csv')) {
        $path = Join-Path $fixtureRoot $name
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path }
    }
    foreach ($folder in @($firstReturn, $secondReturn)) {
        if (-not $folder) { continue }
        foreach ($name in @('SCADRYK_BUILD_INFO.txt', 'scadryk-sessions-v11.csv', 'scadryk-attack-clarity-v1.csv', 'scadryk-attack-clarity-v2.csv', 'PLAYTEST-RATINGS.csv')) {
            $path = Join-Path $folder $name
            if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path }
        }
        [IO.Directory]::Delete($folder)
    }
    if ($returnRoot -and (Test-Path -LiteralPath $returnRoot -PathType Container)) { [IO.Directory]::Delete($returnRoot) }
    if (Test-Path -LiteralPath $fixtureRoot -PathType Container) { Remove-Item -LiteralPath $fixtureRoot }
}
