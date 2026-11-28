param(
    [Parameter(Mandatory)]
    [string]$BuildDirectory,
    [Parameter(Mandatory)]
    [string]$LogPath,
    [ValidatePattern('^[a-f0-9]{12}$')]
    [string]$ExpectedCommit,
    [string]$CaptureDirectory,
    [switch]$ValidateEvidenceOnly
)

$ErrorActionPreference = 'Stop'

$buildRoot = (Resolve-Path -LiteralPath $BuildDirectory).Path
$player = Join-Path $buildRoot 'ScadrykSmoke.exe'
$manifest = Join-Path $buildRoot 'SCADRYK_BUILD_INFO.txt'
$appInfoPath = Join-Path $buildRoot 'ScadrykSmoke_Data/app.info'
$requiredFiles = if ($ValidateEvidenceOnly) { @($manifest) } else { @($player, $manifest, $appInfoPath) }
foreach ($file in $requiredFiles) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Arquivo da build de teste ausente: $file" }
}
$buildInfo = @(Get-Content -LiteralPath $manifest)
$revision = @($buildInfo -cmatch '^Commit: [0-9a-f]{12}$')
if ($revision.Count -ne 1) {
    throw "A build de teste precisa identificar um único commit: $manifest"
}
if ($ExpectedCommit -and $buildInfo -cnotcontains "Commit: $ExpectedCommit") {
    throw "A build de teste não corresponde ao commit esperado: $ExpectedCommit"
}
$buildInfo | Write-Host

$absoluteLog = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($LogPath)
$absoluteCaptures = if ($CaptureDirectory) { $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($CaptureDirectory) }
if (-not $ValidateEvidenceOnly) {
    $appInfo = @(Get-Content -LiteralPath $appInfoPath)
    if ($appInfo.Count -lt 2 -or $appInfo[1] -cne 'ScadrykUnity QA') {
        throw 'Use uma build com o perfil ScadrykUnity QA para separar os dados da campanha.'
    }
    if (Test-Path -LiteralPath $absoluteLog) { throw "Escolha um caminho para um log novo: $absoluteLog" }
    $arguments = @('-scadryk-smoke', '-logFile', ('"{0}"' -f $absoluteLog))
    $windowStyle = 'Hidden'
    if ($absoluteCaptures) {
        if (Test-Path -LiteralPath $absoluteCaptures) { throw "Escolha uma pasta nova para as capturas: $absoluteCaptures" }
        [void][IO.Directory]::CreateDirectory($absoluteCaptures)
        $arguments += @('-scadryk-captures', ('"{0}"' -f $absoluteCaptures))
        $windowStyle = 'Normal'
    } else {
        $arguments += @('-batchmode', '-nographics')
    }
    $process = Start-Process -FilePath $player -WorkingDirectory $buildRoot -ArgumentList $arguments -WindowStyle $windowStyle -PassThru
    try {
        if (-not $process.WaitForExit(600000)) {
            if (-not $process.HasExited) { Stop-Process -InputObject $process -Force }
            throw "O teste excedeu 10 minutos. Consulte o log: $absoluteLog"
        }
        if ($process.ExitCode -ne 0) {
            if (Test-Path -LiteralPath $absoluteLog -PathType Leaf) { Get-Content -LiteralPath $absoluteLog -Tail 100 }
            throw "A campanha não passou no teste automatizado (código $($process.ExitCode)). Consulte: $absoluteLog"
        }
    }
    finally {
        $process.Dispose()
    }
}

if (-not (Test-Path -LiteralPath $absoluteLog -PathType Leaf)) { throw "O teste não gerou log: $absoluteLog" }
Get-Content -LiteralPath $absoluteLog -Tail 100
$milestones = @(Select-String -LiteralPath $absoluteLog -Pattern '^\s*SCADRYK_SMOKE: (?:sala [1-9]/9 concluída|poder [1-3] causou dano e aplicou seu efeito tático|SUCCESS.+|FAIL.+)\s*$')
$expected = @(
    foreach ($room in 1..9) {
        if ($room % 3 -eq 0) { "SCADRYK_SMOKE: poder $($room / 3) causou dano e aplicou seu efeito tático" }
        "SCADRYK_SMOKE: sala $room/9 concluída"
    }
    'SCADRYK_SMOKE: SUCCESS nove salas, três poderes, Arauto e vitória'
)
$observed = @($milestones | ForEach-Object { $_.Line.Trim() })
if (($observed -join "`n") -cne ($expected -join "`n")) {
    throw "O log não contém, em ordem, as nove salas, os três poderes e a vitória sem falhas: $absoluteLog"
}
if ($absoluteCaptures) {
    $names = @(1..9 | ForEach-Object { 'sala-{0:00}.png' -f $_ }) + @('10-arauto.png', '11-desfecho.png')
    foreach ($name in $names) {
        $imagePath = Join-Path $absoluteCaptures $name
        if (-not (Test-Path -LiteralPath $imagePath -PathType Leaf) -or (Get-Item -LiteralPath $imagePath).Length -lt 45) {
            throw "A execução terminou sem a captura esperada: $imagePath"
        }
        $stream = [IO.File]::OpenRead($imagePath)
        try {
            $reader = [IO.BinaryReader]::new($stream)
            $header = [BitConverter]::ToString($reader.ReadBytes(16))
            $stream.Seek(-12, [IO.SeekOrigin]::End) | Out-Null
            $footer = [BitConverter]::ToString($reader.ReadBytes(12))
            if ($header -cne '89-50-4E-47-0D-0A-1A-0A-00-00-00-0D-49-48-44-52' -or
                $footer -cne '00-00-00-00-49-45-4E-44-AE-42-60-82') {
                throw "A captura não contém um PNG completo: $imagePath"
            }
        }
        finally { $stream.Dispose() }
    }
    Write-Host "Capturas da campanha: $absoluteCaptures"
}
Write-Host 'Evidência conferida: nove salas, três poderes e vitória.'
