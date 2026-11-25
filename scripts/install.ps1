# Builds the `corpus` command from this checkout and installs it as a global .NET tool.
# Run it again to upgrade. Needs the .NET 10 SDK.
#
#   pwsh scripts/install.ps1
#
# Set CORPUS_TOOL_PATH to install into that folder instead of globally.
$ErrorActionPreference = 'Stop'

$repo = Split-Path -Parent $PSScriptRoot
$out = Join-Path $repo 'artifacts/tool'
# A timestamped prerelease version, so every run counts as an upgrade.
$version = "0.0.0-local.$((Get-Date).ToUniversalTime().ToString('yyyyMMddHHmmss'))"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Error 'dotnet not found. Install the .NET 10 SDK: https://dotnet.microsoft.com/download'
}

Write-Host "Building corpus $version..."
New-Item -ItemType Directory -Force -Path $out | Out-Null
Get-ChildItem -Path $out -Filter 'SwilleyLabs.Corpus.*.nupkg' | Remove-Item
dotnet pack (Join-Path $repo 'src/Corpus.Cli/Corpus.Cli.csproj') -c Release -o $out "-p:Version=$version" --nologo -v quiet
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if ($env:CORPUS_TOOL_PATH) {
    $target = @('--tool-path', $env:CORPUS_TOOL_PATH)
    $toolsDir = $env:CORPUS_TOOL_PATH
} else {
    $target = @('--global')
    $toolsDir = Join-Path $HOME '.dotnet/tools'
}

# `update` installs the tool if it isn't installed yet; --allow-downgrade lets a local
# build replace a newer published version.
dotnet tool update @target --add-source $out SwilleyLabs.Corpus --version $version --allow-downgrade
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$pathEntries = $env:PATH -split [IO.Path]::PathSeparator
if ($pathEntries -notcontains $toolsDir) {
    Write-Host ''
    Write-Host "note: $toolsDir isn't on your PATH. Open a new terminal, or add it to your PATH."
}

Write-Host ''
Write-Host 'Installed. Check it with: corpus --version'
