param(
    [Parameter(Mandatory = $true)]
    [string]$CodexCliPath
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
[xml]$props = Get-Content -LiteralPath (Join-Path $repoRoot 'Directory.Build.props') -Raw
$version = [string]$props.Project.PropertyGroup.Version.'#text'
if ($version -notmatch '^\d+\.\d+\.\d+(?:-[a-zA-Z0-9.]+)?$') { throw 'Invalid package version.' }
$cli = (Resolve-Path -LiteralPath $CodexCliPath).Path
$expectedCliHash = 'BC343BA420DC2E2E9F59E6FC5E5BF0AAE1CD8C771FC319665241FC9C0271FDDB'
if ((Get-FileHash -LiteralPath $cli -Algorithm SHA256).Hash -ne $expectedCliHash) {
    throw 'Official Codex CLI 0.146.0 hash mismatch.'
}
$signature = Get-AuthenticodeSignature -LiteralPath $cli
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notlike '*OpenAI OpCo, LLC*') {
    throw 'Official CLI signature verification failed.'
}

# Fresh staging prevents stale files from entering the release; never delete old evidence.
$packageName = "CodexQuotaSafe-v$version-win-x64"
$runRoot = Join-Path $repoRoot ('artifacts/release/' + $packageName + '-' + [Guid]::NewGuid().ToString('N'))
$publishDir = Join-Path $runRoot 'publish'
$packageDir = Join-Path $runRoot $packageName
New-Item -ItemType Directory -Path $packageDir -Force | Out-Null
Push-Location $repoRoot
try {
    & dotnet publish src/CodexQuotaSafe.App/CodexQuotaSafe.App.csproj -c Release -r win-x64 `
        --self-contained true -p:PublishSingleFile=true -p:PublishTrimmed=false `
        "-p:CodexCliPath=$cli" -o $publishDir
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }

    $allowlist = @(
        'CodexQuotaSafe.exe', 'codex-cli.exe',
        'D3DCompiler_47_cor3.dll', 'PenImc_cor3.dll', 'PresentationNative_cor3.dll',
        'vcruntime140_cor3.dll', 'wpfgfx_cor3.dll',
        'README.md', 'SECURITY.md', 'LICENSE', 'NOTICE.md', 'THIRD-PARTY-NOTICES.md',
        'CODEX-CLI-LICENSE.txt', 'CODEX-CLI-NOTICE.txt', 'DOTNET-LICENSE.txt',
        'DOTNET-RUNTIME-LICENSE.txt', 'DOTNET-WINDOWS-LICENSE.txt',
        'DOTNET-THIRD-PARTY-NOTICES.txt', 'DOTNET-WINDOWS-THIRD-PARTY-NOTICES.txt'
    )
    $unexpected = Get-ChildItem -LiteralPath $publishDir -File | Where-Object {
        $_.Name -notin $allowlist -and $_.Extension -ne '.pdb'
    }
    if ($unexpected) { throw "Unreviewed publish files: $($unexpected.Name -join ', ')" }
    foreach ($name in $allowlist) {
        Copy-Item -LiteralPath (Join-Path $publishDir $name) -Destination $packageDir
    }
    Copy-Item -LiteralPath (Join-Path $repoRoot 'CHANGELOG.md') -Destination $packageDir
    $imageDir = Join-Path $packageDir 'docs/images'
    New-Item -ItemType Directory -Path $imageDir -Force | Out-Null
    foreach ($name in @('codexquotasafe-full.png', 'codexquotasafe-mini.png')) {
        Copy-Item -LiteralPath (Join-Path $repoRoot "docs/images/$name") -Destination $imageDir
    }
    Copy-Item -LiteralPath (Join-Path $repoRoot 'docs/UI-CLOSEOUT-2026-09-15.md') -Destination (Join-Path $packageDir 'docs')

    $manifest = Get-ChildItem -LiteralPath $packageDir -File -Recurse | Sort-Object FullName | ForEach-Object {
        $relative = [IO.Path]::GetRelativePath($packageDir, $_.FullName).Replace('\', '/')
        "$( (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() )  $relative"
    }
    $manifest | Set-Content -LiteralPath (Join-Path $packageDir 'SHA256SUMS.txt') -Encoding ascii

    $zip = Join-Path $runRoot "$packageName.zip"
    Compress-Archive -LiteralPath $packageDir -DestinationPath $zip -CompressionLevel Optimal
    $extractedRoot = Join-Path $runRoot 'extracted'
    Expand-Archive -LiteralPath $zip -DestinationPath $extractedRoot
    $extracted = Join-Path $extractedRoot $packageName
    foreach ($line in $manifest) {
        $hash, $relative = $line -split '  ', 2
        if ((Get-FileHash -LiteralPath (Join-Path $extracted $relative) -Algorithm SHA256).Hash -ne $hash) {
            throw "ZIP readback mismatch: $relative"
        }
    }
    "$( (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant() )  $packageName.zip" |
        Set-Content -LiteralPath (Join-Path $runRoot 'SHA256SUMS.txt') -Encoding ascii
    Write-Output "PACKAGE=$zip"
    Write-Output "CHECKSUMS=$(Join-Path $runRoot 'SHA256SUMS.txt')"
    Write-Output "RUNNABLE=$(Join-Path $extracted 'CodexQuotaSafe.exe')"
}
finally { Pop-Location }
