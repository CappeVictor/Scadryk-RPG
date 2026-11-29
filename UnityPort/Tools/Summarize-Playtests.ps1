[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$SessionsPath,

    [string]$AttackClarityPath,
    [string]$RatingsPath,
    [string]$SessionId,
    [string]$OutputPath
)

$ErrorActionPreference = 'Stop'
$phaseNames = @('Bosque alagado', 'Bacia de sal', 'Costa das badaladas')
$allowedExperience = @('iniciante', 'intermediária', 'experiente')
$minimumRatingsPerExperience = 2

function Get-UsesPerActiveMinute([double]$Uses, [double]$Seconds, [bool]$Available = $true) {
    if (-not $Available) { return $null }
    if ($Seconds -le 0) { return 0 }
    return [math]::Round($Uses * 60.0 / $Seconds, 2)
}

function Get-UsesPerAvailableMinute($Rows, [string]$UseColumn, [string]$SecondsColumn) {
    $seconds = ($Rows | Measure-Object $SecondsColumn -Sum).Sum
    $uses = ($Rows | Measure-Object $UseColumn -Sum).Sum
    if ($null -eq $seconds -or $seconds -le 0) { return $null }
    return [math]::Round($uses * 60.0 / $seconds, 2)
}

function Get-CompletedMedianSeconds($Rows) {
    $seconds = @($Rows | Where-Object completed | Sort-Object seconds | ForEach-Object { $_.seconds })
    if ($seconds.Count -eq 0) { return $null }
    $upper = [int][math]::Floor($seconds.Count / 2)
    if ($seconds.Count % 2 -ne 0) { return $seconds[$upper] }
    return ($seconds[$upper - 1] + $seconds[$upper]) / 2.0
}

if (-not (Test-Path -LiteralPath $SessionsPath -PathType Leaf)) {
    throw "CSV de sessões não encontrado: $SessionsPath"
}

$sessions = @(Import-Csv -LiteralPath $SessionsPath)
if ($sessions.Count -eq 0) {
    throw 'O CSV de sessões não contém linhas de jogo.'
}
$sessionsWithoutId = @($sessions | Where-Object { [string]::IsNullOrWhiteSpace($_.session_id) })
if ($sessionsWithoutId.Count -gt 0) {
    throw "O CSV de sessões contém $($sessionsWithoutId.Count) linha(s) sem session_id; não é possível separar tentativas com segurança."
}
$knownSessionIds = @($sessions | ForEach-Object { $_.session_id } | Select-Object -Unique)

$requiredSessionColumns = @(
    'session_id', 'phase', 'room', 'seconds', 'deaths', 'unclear_attacks',
    'crescent', 'salt', 'tide', 'enemies_left', 'completed', 'current_entries',
    'current_seconds', 'input_mode', 'seals_revealed', 'shallow_water_seconds',
    'resonance_activations'
)
$sessionColumns = @($sessions[0].PSObject.Properties.Name)
$missingSessionColumns = @($requiredSessionColumns | Where-Object { $_ -notin $sessionColumns })
if ($missingSessionColumns.Count -gt 0) {
    throw "CSV de sessões incompatível. Colunas ausentes: $($missingSessionColumns -join ', ')"
}
$hasSaltCrosswindMetric = 'salt_crosswind_seconds' -in $sessionColumns
$hasPlayerHitsMetric = 'hits_taken' -in $sessionColumns
$powerAvailabilityColumns = @('crescent_available_seconds', 'salt_available_seconds', 'tide_available_seconds')
$powerAvailabilityColumnsPresent = @($powerAvailabilityColumns | Where-Object { $_ -in $sessionColumns }).Count
if ($powerAvailabilityColumnsPresent -ne 0 -and $powerAvailabilityColumnsPresent -ne $powerAvailabilityColumns.Count) {
    throw 'CSV de sessões contém apenas parte das métricas de disponibilidade dos poderes.'
}
$hasPowerAvailabilityMetrics = $powerAvailabilityColumnsPresent -eq $powerAvailabilityColumns.Count

if (-not [string]::IsNullOrWhiteSpace($SessionId)) {
    $sessions = @($sessions | Where-Object { $_.session_id -eq $SessionId })
    if ($sessions.Count -eq 0) { throw "Nenhuma sessão corresponde ao ID '$SessionId'." }
}

$attackEvents = @()
if (-not [string]::IsNullOrWhiteSpace($AttackClarityPath)) {
    if (-not (Test-Path -LiteralPath $AttackClarityPath -PathType Leaf)) {
        throw "CSV de clareza de ataques não encontrado: $AttackClarityPath"
    }
    $attackEvents = @(Import-Csv -LiteralPath $AttackClarityPath)
    if ($attackEvents.Count -gt 0) {
        $requiredAttackColumns = @('session_id', 'phase', 'room', 'attack_patterns')
        $attackColumns = @($attackEvents[0].PSObject.Properties.Name)
        $missingAttackColumns = @($requiredAttackColumns | Where-Object { $_ -notin $attackColumns })
        if ($missingAttackColumns.Count -gt 0) {
            throw "CSV de clareza inválido. Colunas ausentes: $($missingAttackColumns -join ', ')"
        }
    }
}

$ratingColumns = @(
    'objectives', 'optional_secret', 'attack_readability', 'controls', 'power_use',
    'combo_readability', 'environmental_mechanics', 'audio_mix', 'memory_readability',
    'memory_audio', 'secret_audio', 'portal_readability', 'death_fairness', 'accessibility_options',
    'reduced_flashes', 'reduced_shake', 'high_contrast_warnings', 'text_scaling', 'visual_warnings_without_audio'
)
$accessibilityRatingColumns = @(
    'accessibility_options', 'reduced_flashes', 'reduced_shake', 'high_contrast_warnings',
    'text_scaling', 'visual_warnings_without_audio'
)
$ratingDetails = @()
if (-not [string]::IsNullOrWhiteSpace($RatingsPath)) {
    if (-not (Test-Path -LiteralPath $RatingsPath -PathType Leaf)) {
        throw "CSV de avaliações não encontrado: $RatingsPath"
    }
    $requiredRatingColumns = @('session_id', 'experience') + $ratingColumns
    $ratingHeaderLine = Get-Content -LiteralPath $RatingsPath -TotalCount 1
    $ratingHeader = $ratingHeaderLine.TrimStart([char]0xFEFF).Split(',')
    $missingRatingColumns = @($requiredRatingColumns | Where-Object { $_ -notin $ratingHeader })
    if ($missingRatingColumns.Count -gt 0) {
        throw "Cabeçalho de avaliações inválido. Colunas ausentes: $($missingRatingColumns -join ', ')"
    }

    $allRatingRows = @(Import-Csv -LiteralPath $RatingsPath)
    $orphanRatings = @($allRatingRows | Where-Object { $_.session_id -notin $knownSessionIds })
    foreach ($orphan in $orphanRatings) {
        $orphanId = if ([string]::IsNullOrWhiteSpace($orphan.session_id)) { '(vazio)' } else { $orphan.session_id }
        Write-Warning "A ficha '$orphanId' não corresponde a nenhuma sessão do CSV; ela não foi incluída."
    }
    $sessionIds = @($sessions | ForEach-Object { $_.session_id } | Select-Object -Unique)
    $ratingRows = @($allRatingRows | Where-Object { $_.session_id -in $sessionIds })
    foreach ($duplicate in ($ratingRows | Group-Object session_id | Where-Object { $_.Count -gt 1 })) {
        throw "Mais de uma ficha de avaliação foi informada para a sessão '$($duplicate.Name)'."
    }

    $ratingDetails = @(foreach ($row in $ratingRows) {
        if ($row.experience -notin $allowedExperience) {
            throw "Nível inválido na sessão '$($row.session_id)'. Use iniciante, intermediária ou experiente."
        }
        $detail = [ordered]@{ session_id = $row.session_id; experience = $row.experience }
        foreach ($column in $ratingColumns) {
            $value = 0
            if ([string]::IsNullOrWhiteSpace($row.$column)) { $detail[$column] = $null; continue }
            if (-not [int]::TryParse($row.$column, [ref]$value) -or $value -lt 1 -or $value -gt 5) {
                throw "A nota '$column' da sessão '$($row.session_id)' precisa ser de 1 a 5 ou ficar vazia."
            }
            $detail[$column] = $value
        }
        [pscustomobject]$detail
    })
}

$details = foreach ($row in $sessions) {
    $phase = 0
    $room = 0
    if (-not [int]::TryParse($row.phase, [ref]$phase) -or $phase -lt 1 -or $phase -gt $phaseNames.Count) {
        throw "Fase inválida na sessão '$($row.session_id)': '$($row.phase)'."
    }
    if (-not [int]::TryParse($row.room, [ref]$room) -or $room -lt 1 -or $room -gt 3) {
        throw "Sala inválida na sessão '$($row.session_id)': '$($row.room)'."
    }

    $roomEvents = @($attackEvents | Where-Object {
        $_.session_id -eq $row.session_id -and $_.phase -eq $row.phase -and $_.room -eq $row.room
    })
    $patterns = @($roomEvents | ForEach-Object { $_.attack_patterns } | Where-Object { $_ } | Select-Object -Unique)
    $activeSeconds = [int]$row.seconds
    $crescentUses = [int]$row.crescent
    $saltUses = [int]$row.salt
    $tideUses = [int]$row.tide
    $crescentAvailable = $phase -ge 2
    $saltAvailable = $phase -ge 3
    $tideAvailable = $phase -eq 3 -and $room -eq 3
    $crescentAvailableSeconds = if ($hasPowerAvailabilityMetrics) { [double]::Parse($row.crescent_available_seconds, [cultureinfo]::InvariantCulture) } elseif ($crescentAvailable) { $activeSeconds } else { 0 }
    $saltAvailableSeconds = if ($hasPowerAvailabilityMetrics) { [double]::Parse($row.salt_available_seconds, [cultureinfo]::InvariantCulture) } elseif ($saltAvailable) { $activeSeconds } else { 0 }
    $tideAvailableSeconds = if ($hasPowerAvailabilityMetrics) { [double]::Parse($row.tide_available_seconds, [cultureinfo]::InvariantCulture) } elseif ($tideAvailable) { $activeSeconds } else { 0 }
    if ($hasPowerAvailabilityMetrics) {
        $crescentAvailable = $crescentAvailableSeconds -gt 0
        $saltAvailable = $saltAvailableSeconds -gt 0
        $tideAvailable = $tideAvailableSeconds -gt 0
    }
    [pscustomobject]@{
        session_id = $row.session_id
        phase = $phase
        room = $room
        location = "$($phaseNames[$phase - 1]) $room"
        seconds = $activeSeconds
        deaths = [int]$row.deaths
        hits_taken = if ($hasPlayerHitsMetric -and -not [string]::IsNullOrWhiteSpace($row.hits_taken)) { [int]$row.hits_taken } else { 0 }
        unclear_attacks = [int]$row.unclear_attacks
        attack_marks = $roomEvents.Count
        attack_patterns = $patterns -join ' ; '
        crescent = $crescentUses
        crescent_uses_per_active_minute = Get-UsesPerActiveMinute $crescentUses $crescentAvailableSeconds $crescentAvailable
        crescent_available_seconds = $crescentAvailableSeconds
        salt = $saltUses
        salt_uses_per_active_minute = Get-UsesPerActiveMinute $saltUses $saltAvailableSeconds $saltAvailable
        salt_available_seconds = $saltAvailableSeconds
        tide = $tideUses
        tide_uses_per_active_minute = Get-UsesPerActiveMinute $tideUses $tideAvailableSeconds $tideAvailable
        tide_available_seconds = $tideAvailableSeconds
        input_mode = $row.input_mode
        completed = [System.Convert]::ToBoolean($row.completed)
        enemies_left = [int]$row.enemies_left
        current_entries = [int]$row.current_entries
        current_seconds = [int]$row.current_seconds
        salt_crosswind_seconds = if ($hasSaltCrosswindMetric -and -not [string]::IsNullOrWhiteSpace($row.salt_crosswind_seconds)) { [int]$row.salt_crosswind_seconds } else { 0 }
        shallow_water_seconds = [int]$row.shallow_water_seconds
        resonance_activations = [int]$row.resonance_activations
        seals_revealed = [int]$row.seals_revealed
    }
}

$sessionSummary = foreach ($group in ($details | Group-Object session_id)) {
    $items = @($group.Group)
    [pscustomobject]@{
        session_id = $group.Name
        rooms_recorded = $items.Count
        rooms_completed = @($items | Where-Object { $_.completed }).Count
        active_minutes = [math]::Round((($items | Measure-Object seconds -Sum).Sum / 60.0), 1)
        deaths = ($items | Measure-Object deaths -Sum).Sum
        hits_taken = ($items | Measure-Object hits_taken -Sum).Sum
        unclear_attacks = ($items | Measure-Object unclear_attacks -Sum).Sum
        attack_marks = ($items | Measure-Object attack_marks -Sum).Sum
        crescent = ($items | Measure-Object crescent -Sum).Sum
        crescent_uses_per_available_minute = Get-UsesPerAvailableMinute $items 'crescent' 'crescent_available_seconds'
        salt = ($items | Measure-Object salt -Sum).Sum
        salt_uses_per_available_minute = Get-UsesPerAvailableMinute $items 'salt' 'salt_available_seconds'
        tide = ($items | Measure-Object tide -Sum).Sum
        tide_uses_per_available_minute = Get-UsesPerAvailableMinute $items 'tide' 'tide_available_seconds'
        salt_crosswind_seconds = ($items | Measure-Object salt_crosswind_seconds -Sum).Sum
        input_modes = (@($items.input_mode | Where-Object { $_ } | Select-Object -Unique) -join ', ')
    }
}

Write-Output 'Resumo por sessão'
$sessionSummary | Format-Table -AutoSize | Out-String | Write-Output
Write-Output 'Frequência de uso dos poderes (ativações por minuto nas salas em que estavam disponíveis)'
foreach ($summary in $sessionSummary) {
    $crescentRate = ([double]$summary.crescent_uses_per_available_minute).ToString('0.##', [cultureinfo]::InvariantCulture)
    $saltRate = ([double]$summary.salt_uses_per_available_minute).ToString('0.##', [cultureinfo]::InvariantCulture)
    $tideRate = ([double]$summary.tide_uses_per_available_minute).ToString('0.##', [cultureinfo]::InvariantCulture)
    Write-Output ("{0}: Crescente {1}/min; Estouro {2}/min; Rompante {3}/min" -f $summary.session_id, $crescentRate, $saltRate, $tideRate)
}
Write-Output 'Detalhes por sala'
$details | Sort-Object session_id, phase, room |
    Format-Table session_id, location, seconds, deaths, unclear_attacks, attack_marks,
        crescent, crescent_uses_per_active_minute, salt, salt_uses_per_active_minute,
        tide, tide_uses_per_active_minute, current_seconds, salt_crosswind_seconds,
        shallow_water_seconds, completed, input_mode -AutoSize |
    Out-String | Write-Output

$roomSummary = foreach ($group in ($details | Group-Object phase, room)) {
    $items = @($group.Group)
    [pscustomobject]@{
        fase = $items[0].phase
        sala = $items[0].room
        local = $items[0].location
        sessoes = @($items.session_id | Sort-Object -Unique).Count
        concluidas = @($items | Where-Object completed).Count
        mediana_s = Get-CompletedMedianSeconds $items
        mortes = ($items | Measure-Object deaths -Sum).Sum
        golpes = if ($hasPlayerHitsMetric) { ($items | Measure-Object hits_taken -Sum).Sum } else { $null }
        marcacoes = ($items | Measure-Object unclear_attacks -Sum).Sum
        'Crescente/min' = Get-UsesPerAvailableMinute $items 'crescent' 'crescent_available_seconds'
        'Estouro/min' = Get-UsesPerAvailableMinute $items 'salt' 'salt_available_seconds'
        'Rompante/min' = Get-UsesPerAvailableMinute $items 'tide' 'tide_available_seconds'
    }
}
Write-Output 'Balanceamento por sala (mediana das conclusões e usos por minuto disponível)'
$roomSummary | Sort-Object fase, sala |
    Format-Table local, sessoes, concluidas, mediana_s, mortes, golpes, marcacoes, 'Crescente/min', 'Estouro/min', 'Rompante/min' -AutoSize |
    Out-String -Width 160 | Write-Output

$recordedRoomKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($detail in $details) { [void]$recordedRoomKeys.Add("$($detail.session_id)/$($detail.phase)/$($detail.room)") }
$attackEvidenceNames = @{
    hit = 'golpe recebido'; defeat = 'derrota'; active = 'aviso ou projétil ativo'
    recent = 'padrão recente'; unknown = 'indeterminado'; legacy = 'registro anterior'
}
$patternMarks = foreach ($event in $attackEvents) {
    if (-not $recordedRoomKeys.Contains("$($event.session_id)/$($event.phase)/$($event.room)")) { continue }
    $evidence = $attackEvidenceNames[[string]$event.evidence]
    if (!$evidence) { $evidence = 'registro anterior' }
    foreach ($pattern in ($event.attack_patterns -split '\s*\|\s*' | Where-Object { $_ } | Select-Object -Unique)) {
        [pscustomobject]@{ fase = [int]$event.phase; sala = [int]$event.room; padrao = $pattern; origem = $evidence; session_id = $event.session_id }
    }
}
if ($patternMarks) {
    $patternSummary = foreach ($group in ($patternMarks | Group-Object fase, sala, padrao, origem)) {
        [pscustomobject]@{
            fase = $group.Group[0].fase
            sala = $group.Group[0].sala
            padrao = $group.Group[0].padrao
            origem = $group.Group[0].origem
            marcacoes = $group.Count
            sessoes = @($group.Group.session_id | Sort-Object -Unique).Count
        }
    }
    Write-Output 'Padrões associados às marcações de ataque (uma marcação pode ter vários padrões)'
    $patternSummary | Sort-Object @{ Expression = 'marcacoes'; Descending = $true }, fase, sala, padrao |
        Format-Table -AutoSize -Wrap | Out-String -Width 160 | Write-Output
}

if (-not [string]::IsNullOrWhiteSpace($RatingsPath)) {
    $ratingCoverage = foreach ($experience in $allowedExperience) {
        $items = @($ratingDetails | Where-Object { $_.experience -eq $experience })
        [pscustomobject]@{
            experience = $experience
            participants = $items.Count
            minimum = $minimumRatingsPerExperience
            missing = [math]::Max(0, $minimumRatingsPerExperience - $items.Count)
            target_met = $items.Count -ge $minimumRatingsPerExperience
        }
    }
    Write-Output "Cobertura das avaliações (meta: $minimumRatingsPerExperience participantes por experiência)"
    $ratingCoverage | Format-Table -AutoSize | Out-String | Write-Output
    foreach ($row in $ratingCoverage | Where-Object { -not $_.target_met }) {
        Write-Warning "Experiência '$($row.experience)': faltam $($row.missing) avaliação(ões); não compare médias deste grupo como amostra concluída."
    }

    if ($ratingDetails.Count -gt 0) {
        $ratingSummary = foreach ($experience in $allowedExperience) {
            $items = @($ratingDetails | Where-Object { $_.experience -eq $experience })
            if ($items.Count -eq 0) { continue }
            $summary = [ordered]@{ experience = $experience; participants = $items.Count }
            foreach ($column in $ratingColumns) {
                $values = @($items | ForEach-Object { $_.$column } | Where-Object { $null -ne $_ })
                $summary[$column] = if ($values.Count -gt 0) { [math]::Round((($values | Measure-Object -Average).Average), 2) } else { $null }
            }
            [pscustomobject]$summary
        }
        Write-Output 'Médias das avaliações por experiência (escala de 1 a 5; interpretar junto da cobertura)'
        $ratingSummary | Format-Table -AutoSize | Out-String | Write-Output
        Write-Output 'Médias de acessibilidade por experiência (campos não usados ficam vazios)'
        $ratingSummary | Select-Object -Property (@('experience', 'participants') + $accessibilityRatingColumns) |
            Format-Table -AutoSize -Wrap | Out-String -Width 180 | Write-Output
    }
}

if (-not [string]::IsNullOrWhiteSpace($OutputPath)) {
    $resolvedOutputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
    $outputDirectory = Split-Path -Parent $resolvedOutputPath
    if ($outputDirectory -and -not (Test-Path -LiteralPath $outputDirectory -PathType Container)) {
        New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
    }
    $details | Sort-Object session_id, phase, room | Export-Csv -LiteralPath $resolvedOutputPath -NoTypeInformation -Encoding UTF8
    Write-Output "CSV consolidado: $resolvedOutputPath"
}
