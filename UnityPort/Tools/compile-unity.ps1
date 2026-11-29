param(
    [string]$UnityEditorPath,
    [string]$MapCaptureDirectory
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($UnityEditorPath)) {
    $editorCandidates = @(
        'C:\Outros Arquivos\Unity\Editors\6000.6.9f1\Editor\Unity.exe',
        'C:\Program Files\Unity\Hub\Editor\6000.6.9f1\Editor\Unity.exe'
    )
    $UnityEditorPath = $editorCandidates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
}

if ([string]::IsNullOrWhiteSpace($UnityEditorPath) -or -not (Test-Path -LiteralPath $UnityEditorPath -PathType Leaf)) {
    throw "Unity Editor 6000.6.9f1 não encontrado. Instale essa versão ou informe o caminho com -UnityEditorPath."
}

$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
& (Join-Path $PSScriptRoot 'Validate-Resources.ps1')
$logPath = Join-Path $env:TEMP ('Scadryk-Unity-Compile-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.log')

$editorArguments = @(
    '-batchmode',
    '-quit',
    '-projectPath', ('"{0}"' -f $projectRoot),
    '-executeMethod', 'ScadrykGameDirector.ValidateCampaignRulesInEditor',
    '-logFile', ('"{0}"' -f $logPath)
)
if ($MapCaptureDirectory) {
    $capturePath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($MapCaptureDirectory)
    $editorArguments += @('-scadryk-map-captures', ('"{0}"' -f $capturePath))
}
$unityProcess = Start-Process -FilePath $UnityEditorPath -ArgumentList $editorArguments -WindowStyle Hidden -Wait -PassThru
$unityExitCode = $unityProcess.ExitCode
$licenseError = Select-String -LiteralPath $logPath -Pattern 'No valid Unity Editor license found|Please activate your license' -ErrorAction SilentlyContinue
if ($licenseError) {
    throw "Unity não tem uma licença ativa. Entre no Unity Hub e ative uma licença Personal ou válida. Consulte: $logPath"
}
$compilerErrors = Select-String -LiteralPath $logPath -Pattern '\berror CS\d+:' -ErrorAction SilentlyContinue
if ($unityExitCode -ne 0 -or $compilerErrors) {
    throw "Compilação do Unity falhou (código $unityExitCode). Consulte o log: $logPath"
}
if (!(Select-String -LiteralPath $logPath -Pattern '^SCADRYK_EDITOR_QA: PASS$' -Quiet)) {
    throw "A validação de campanha do Editor não registrou conclusão. Consulte o log: $logPath"
}

Write-Host "Scripts e projeto importados pelo Editor sem abrir a cena em Play Mode."
Select-String -LiteralPath $logPath -Pattern '^SCADRYK_EDITOR_QA: OK ' |
    ForEach-Object { Write-Host $_.Line }
Write-Host "Log: $logPath"
