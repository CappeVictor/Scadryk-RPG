$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$repositoryRoot = Split-Path -Parent $projectRoot
$outputRoot = Join-Path $repositoryRoot 'artifacts/Scadryk'

function Read-BuildRevision([string]$BuildRoot, [string]$PlayerName) {
    foreach ($relative in @("$PlayerName.exe", 'UnityPlayer.dll', "${PlayerName}_Data/Managed/Assembly-CSharp.dll", 'SCADRYK_BUILD_INFO.txt')) {
        $path = Join-Path $BuildRoot $relative
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Arquivo de build ausente: $path" }
    }
    $manifest = Get-Content -LiteralPath (Join-Path $BuildRoot 'SCADRYK_BUILD_INFO.txt')
    $revision = @($manifest | Where-Object { $_ -cmatch '^Commit: [a-f0-9]{12}$' })
    if ($revision.Count -ne 1 -or $manifest -cnotcontains 'Source tree: clean' -or
        $manifest -cnotcontains 'Changed paths before build: 0') {
        throw "Use uma build limpa e identificada: $BuildRoot"
    }
    return $revision[0].Substring('Commit: '.Length)
}

function Write-VerifiedPackage([string]$BuildRoot, [string]$Destination, [hashtable]$Extras) {
    $files = @{}
    foreach ($file in Get-ChildItem -LiteralPath $BuildRoot -File -Recurse) {
        $name = $file.FullName.Substring($BuildRoot.Length + 1).Replace('\', '/')
        if (-not $Extras.ContainsKey($name)) { $files.Add($name, $file.FullName) }
    }
    foreach ($name in $Extras.Keys) { $files.Add($name, $Extras[$name]) }
    $temporary = $Destination + '.' + [guid]::NewGuid().ToString('N') + '.partial'
    try {
        $archive = [IO.Compression.ZipFile]::Open($temporary, [IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($name in ($files.Keys | Sort-Object)) {
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $files[$name],
                    $name, [IO.Compression.CompressionLevel]::Optimal)
            }
        }
        finally { $archive.Dispose() }

        $archive = [IO.Compression.ZipFile]::OpenRead($temporary)
        try {
            if ($archive.Entries.Count -ne $files.Count) { throw "Quantidade de arquivos incorreta: $Destination" }
            foreach ($entry in $archive.Entries) {
                if (-not $files.ContainsKey($entry.FullName)) { throw "Arquivo inesperado: $($entry.FullName)" }
                $stream = $entry.Open()
                try { $archivedHash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
                finally { $stream.Dispose() }
                $sourceHash = (Get-FileHash -LiteralPath $files[$entry.FullName] -Algorithm SHA256).Hash
                if ($archivedHash -cne $sourceHash) { throw "Arquivo divergente: $($entry.FullName)" }
            }
        }
        finally { $archive.Dispose() }
        [IO.File]::Move($temporary, $Destination)
    }
    finally {
        if (Test-Path -LiteralPath $temporary -PathType Leaf) { Remove-Item -LiteralPath $temporary }
    }
    Get-FileHash -LiteralPath $Destination -Algorithm SHA256
}

$playerRoot = Join-Path $projectRoot 'Build'
$smokeRoot = Join-Path $projectRoot 'BuildSmoke'
$revision = Read-BuildRevision $playerRoot 'ScadrykDemo'
if ($revision -cne (Read-BuildRevision $smokeRoot 'ScadrykSmoke')) {
    throw 'As builds de jogo e de QA precisam identificar o mesmo commit.'
}
[void](New-Item -Path $outputRoot -ItemType Directory -Force)
$playerZip = Join-Path $outputRoot "Scadryk-Windows-$revision.zip"
$smokeZip = Join-Path $outputRoot "Scadryk-QA-Windows-$revision.zip"
if ((Test-Path -LiteralPath $playerZip) -or (Test-Path -LiteralPath $smokeZip)) {
    throw "Já existe um pacote para $revision em $outputRoot"
}
Write-VerifiedPackage $playerRoot $playerZip @{ 'LEIA-ME.md' = (Join-Path $PSScriptRoot 'Player-Quickstart.md') }
Write-VerifiedPackage $smokeRoot $smokeZip @{
    'LEIA-ME.md' = (Join-Path $PSScriptRoot 'QA-Quickstart.md')
    'Invoke-CampaignSmoke.ps1' = (Join-Path $PSScriptRoot 'Invoke-CampaignSmoke.ps1')
}
