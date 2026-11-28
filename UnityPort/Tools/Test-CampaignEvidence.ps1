$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ('Scadryk-evidence-' + [Guid]::NewGuid().ToString('N'))
$captures = Join-Path $root 'capturas'
$manifest = Join-Path $root 'SCADRYK_BUILD_INFO.txt'
$log = Join-Path $root 'campaign.log'
$revision = '0123456789ab'
$names = @(1..9 | ForEach-Object { 'sala-{0:00}.png' -f $_ }) + @('10-arauto.png', '11-desfecho.png')
$launcher = Join-Path $PSScriptRoot 'Invoke-CampaignSmoke.ps1'
$milestones = @(
    'SCADRYK_SMOKE: sala 1/9 concluída'
    'SCADRYK_SMOKE: sala 2/9 concluída'
    'SCADRYK_SMOKE: poder 1 causou dano e aplicou seu efeito tático'
    'SCADRYK_SMOKE: sala 3/9 concluída'
    'SCADRYK_SMOKE: sala 4/9 concluída'
    'SCADRYK_SMOKE: sala 5/9 concluída'
    'SCADRYK_SMOKE: poder 2 causou dano e aplicou seu efeito tático'
    'SCADRYK_SMOKE: sala 6/9 concluída'
    'SCADRYK_SMOKE: sala 7/9 concluída'
    'SCADRYK_SMOKE: sala 8/9 concluída'
    'SCADRYK_SMOKE: poder 3 causou dano e aplicou seu efeito tático'
    'SCADRYK_SMOKE: sala 9/9 concluída'
    'SCADRYK_SMOKE: SUCCESS nove salas, três poderes, Arauto e vitória'
)

function Assert-EvidenceRejected([string]$ErrorText) {
    try {
        & $launcher -BuildDirectory $root -LogPath $log -CaptureDirectory $captures -ExpectedCommit $revision -ValidateEvidenceOnly *> $null
    }
    catch {
        if ($_.Exception.Message.Contains($ErrorText)) { return }
        throw
    }
    throw "O verificador aceitou evidência inválida: $ErrorText"
}

try {
    [void][IO.Directory]::CreateDirectory($captures)
    [IO.File]::WriteAllText($manifest, "Commit: $revision")
    $png = [Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jJm8AAAAASUVORK5CYII=')
    foreach ($name in $names) { [IO.File]::WriteAllBytes((Join-Path $captures $name), $png) }
    [IO.File]::WriteAllLines($log, $milestones)
    & $launcher -BuildDirectory $root -LogPath $log -CaptureDirectory $captures -ExpectedCommit $revision -ValidateEvidenceOnly *> $null
    [IO.File]::WriteAllLines($log, @($milestones | Select-Object -Skip 1))
    Assert-EvidenceRejected 'O log não contém'
    [IO.File]::WriteAllLines($log, $milestones + 'SCADRYK_SMOKE: FAIL checagem sintética')
    Assert-EvidenceRejected 'O log não contém'
    [IO.File]::WriteAllLines($log, $milestones)
    [IO.File]::WriteAllBytes((Join-Path $captures $names[0]), [byte[]]$png[0..48])
    Assert-EvidenceRejected 'PNG completo'
    [IO.File]::WriteAllText($manifest, 'Commit: 999999999999')
    Assert-EvidenceRejected 'não corresponde ao commit'
    Write-Output 'PASS: evidência de campanha, revisão, falhas, marcos e capturas PNG.'
}
finally {
    foreach ($name in $names) {
        $path = Join-Path $captures $name
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path }
    }
    foreach ($path in @($manifest, $log)) {
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path }
    }
    if (Test-Path -LiteralPath $captures -PathType Container) { [IO.Directory]::Delete($captures) }
    if (Test-Path -LiteralPath $root -PathType Container) { [IO.Directory]::Delete($root) }
}
