param(
    [Parameter(Mandatory)]
    [string]$BuildDirectory,
    [Parameter(Mandatory)]
    [string]$LogPath,
    [ValidatePattern('^[a-f0-9]{12}$')]
    [string]$ExpectedCommit
)

$ErrorActionPreference = 'Stop'

$buildRoot = (Resolve-Path -LiteralPath $BuildDirectory).Path
$player = Join-Path $buildRoot 'ScadrykSmoke.exe'
$manifest = Join-Path $buildRoot 'SCADRYK_BUILD_INFO.txt'
$appInfoPath = Join-Path $buildRoot 'ScadrykSmoke_Data/app.info'
foreach ($file in @($player, $manifest, $appInfoPath)) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Arquivo da build de teste ausente: $file" }
}
$buildInfo = Get-Content -LiteralPath $manifest
if (-not ($buildInfo -match '^Commit: [0-9a-f]{12}$')) {
    throw "A build de teste não identifica um commit: $manifest"
}
if ($ExpectedCommit -and $buildInfo -cnotcontains "Commit: $ExpectedCommit") {
    throw "A build de teste não corresponde ao commit esperado: $ExpectedCommit"
}
$appInfo = @(Get-Content -LiteralPath $appInfoPath)
if ($appInfo.Count -lt 2 -or $appInfo[1] -cne 'ScadrykUnity QA') {
    throw 'Use uma build com o perfil ScadrykUnity QA para separar os dados da campanha.'
}
$buildInfo | Write-Host

$absoluteLog = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($LogPath)
if (Test-Path -LiteralPath $absoluteLog) { throw "Escolha um caminho para um log novo: $absoluteLog" }
$arguments = @('-batchmode', '-nographics', '-scadryk-smoke', '-logFile', ('"{0}"' -f $absoluteLog))
$process = Start-Process -FilePath $player -WorkingDirectory $buildRoot -ArgumentList $arguments -WindowStyle Hidden -PassThru
try {
    if (-not $process.WaitForExit(600000)) {
        if (-not $process.HasExited) { Stop-Process -InputObject $process -Force }
        throw "O teste excedeu 10 minutos. Consulte o log: $absoluteLog"
    }
    $exitCode = $process.ExitCode
}
finally {
    $process.Dispose()
}

if (-not (Test-Path -LiteralPath $absoluteLog -PathType Leaf)) { throw "O teste não gerou log: $absoluteLog" }
Get-Content -LiteralPath $absoluteLog -Tail 100
$marker = 'SCADRYK_SMOKE: SUCCESS nove salas, três poderes, Arauto e vitória'
if ($exitCode -ne 0 -or -not (Select-String -LiteralPath $absoluteLog -SimpleMatch $marker -Quiet)) {
    throw "A campanha não passou no teste automatizado (código $exitCode). Consulte: $absoluteLog"
}
