param(
    [Parameter(Mandatory = $true)][string]$Version,
    [Parameter(Mandatory = $true)][string]$ManagedDir,
    [string]$OutputDir = "",
    [string]$Root = "",
    [string]$StageDir = ""
)

$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

$semVerPattern = '^\d+\.\d+\.\d+(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$'
if ($Version -notmatch $semVerPattern) {
    throw "Invalid SemVer 2.0.0 version (omit leading 'v'): $Version"
}

if ([string]::IsNullOrWhiteSpace($Root)) {
    $Root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
}
$rootPath = (Resolve-Path -LiteralPath $Root).Path
$managedPath = (Resolve-Path -LiteralPath $ManagedDir).Path

if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $rootPath 'dist/releases'
}
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$outPath = (Resolve-Path -LiteralPath $OutputDir).Path

$fileVersion = $Version -replace '\+', '-'
$ownStaging = [string]::IsNullOrWhiteSpace($StageDir)
if ($ownStaging) {
    $StageDir = Join-Path $rootPath "dist/staging/release/$fileVersion"
}
if (Test-Path -LiteralPath $StageDir) {
    Remove-Item -LiteralPath $StageDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $StageDir | Out-Null

$playerDir = Join-Path $StageDir 'ProbablyOverhaul'
$sdkDir = Join-Path $StageDir 'ProbablyOverhaul-SDK'
$genOutDir = (Join-Path $StageDir '_generator') + [IO.Path]::DirectorySeparatorChar
New-Item -ItemType Directory -Force -Path $playerDir, $sdkDir, $genOutDir | Out-Null

function Invoke-DotNet {
    param([string[]]$Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet failed (exit=$LASTEXITCODE): dotnet $($Arguments -join ' ')"
    }
}

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

function New-PortableZip {
    param(
        [string]$SourceDir,
        [string]$RootEntryName,
        [string]$DestinationZip
    )
    if (Test-Path -LiteralPath $DestinationZip) {
        Remove-Item -LiteralPath $DestinationZip -Force
    }
    $sourceFull = (Resolve-Path -LiteralPath $SourceDir).Path.TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    $zip = [IO.Compression.ZipFile]::Open($DestinationZip, [IO.Compression.ZipArchiveMode]::Create)
    try {
        $files = Get-ChildItem -LiteralPath $sourceFull -Recurse -File | Sort-Object FullName
        foreach ($file in $files) {
            $relative = $file.FullName.Substring($sourceFull.Length + 1).Replace('\', '/')
            $entryName = "$RootEntryName/$relative"
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $entryName, [IO.Compression.CompressionLevel]::Optimal)
        }
    }
    finally {
        $zip.Dispose()
    }
}

$utf8NoBom = [Text.UTF8Encoding]::new($false)

try {
    Push-Location $rootPath
    try {
        Invoke-DotNet @(
            'build', 'mod/ProbablyOverhaul.Mod.csproj',
            '-c', 'Release', '-v', 'minimal',
            "-p:ManagedDir=$managedPath",
            "-p:ModPackageDir=$playerDir"
        )

        $svgFiles = @(Get-ChildItem -LiteralPath $playerDir -Recurse -File -Filter '*.svg')
        if ($svgFiles.Count -gt 0) {
            throw "Unexpected .svg source files staged in player package: $($svgFiles.Name -join ', ')"
        }

        $managedDlls = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($dll in Get-ChildItem -LiteralPath $managedPath -File -Filter '*.dll') {
            [void]$managedDlls.Add($dll.Name)
        }
        $leakedDlls = @(Get-ChildItem -LiteralPath $playerDir -Recurse -File -Filter '*.dll' | Where-Object { $managedDlls.Contains($_.Name) })
        if ($leakedDlls.Count -gt 0) {
            throw "Game Managed DLLs must not be packaged: $($leakedDlls.Name -join ', ')"
        }

        $manifestPath = Join-Path $playerDir 'manifest.xml'
        $manifestText = [IO.File]::ReadAllText($manifestPath, $utf8NoBom)
        $versionMatches = [regex]::Matches($manifestText, '<ModVersion>[^<]*</ModVersion>')
        if ($versionMatches.Count -ne 1) {
            throw "Expected exactly one <ModVersion> element in $manifestPath, found $($versionMatches.Count)."
        }
        $updatedManifest = [regex]::Replace($manifestText, '<ModVersion>[^<]*</ModVersion>', "<ModVersion>$Version</ModVersion>", 1)
        [IO.File]::WriteAllText($manifestPath, $updatedManifest, $utf8NoBom)

        Invoke-DotNet @(
            'build', 'mod/ProbablyOverhaul.Runtime.csproj',
            '-c', 'Release', '-v', 'minimal',
            "-p:ManagedDir=$managedPath",
            '-p:GenerateDocumentationFile=true',
            '-p:NoWarn=CS1591'
        )
        Invoke-DotNet @(
            'build', 'generators/ProbablyOverhaul.ContentGenerator.csproj',
            '-c', 'Release', '-v', 'minimal',
            "-p:OutDir=$genOutDir"
        )

        $runtimeOut = Join-Path $rootPath 'dist/bin/ProbablyOverhaul.Runtime/Release/netstandard2.1'
        foreach ($name in 'ProbablyOverhaul.Runtime.dll', 'ProbablyOverhaul.Runtime.xml') {
            $srcFile = Join-Path $runtimeOut $name
            if (-not (Test-Path -LiteralPath $srcFile)) {
                throw "Missing expected SDK artifact: $srcFile"
            }
            Copy-Item -LiteralPath $srcFile -Destination $sdkDir
        }
        $generatorDll = Join-Path $genOutDir 'ProbablyOverhaul.ContentGenerator.dll'
        if (-not (Test-Path -LiteralPath $generatorDll)) {
            throw "Missing expected SDK artifact: $generatorDll"
        }
        Copy-Item -LiteralPath $generatorDll -Destination $sdkDir
        Copy-Item -LiteralPath (Join-Path $rootPath 'mod/THIRD-PARTY-NOTICES.txt') -Destination $sdkDir
    }
    finally {
        Pop-Location
    }

    $playerZipName = "ProbablyOverhaul-$fileVersion.zip"
    $sdkZipName = "ProbablyOverhaul-SDK-$fileVersion.zip"
    $playerZip = Join-Path $outPath $playerZipName
    $sdkZip = Join-Path $outPath $sdkZipName

    New-PortableZip -SourceDir $playerDir -RootEntryName 'ProbablyOverhaul' -DestinationZip $playerZip
    New-PortableZip -SourceDir $sdkDir -RootEntryName 'ProbablyOverhaul-SDK' -DestinationZip $sdkZip

    $sumLines = foreach ($zipPath in @($playerZip, $sdkZip)) {
        $hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $([IO.Path]::GetFileName($zipPath))"
    }
    $sumsPath = Join-Path $outPath 'SHA256SUMS.txt'
    [IO.File]::WriteAllText($sumsPath, ($sumLines -join "`n") + "`n", $utf8NoBom)

    Write-Host "Packaged release $Version -> $outPath"
    foreach ($line in $sumLines) { Write-Host "  $line" }
}
finally {
    if ($ownStaging -and (Test-Path -LiteralPath $StageDir)) {
        Remove-Item -LiteralPath $StageDir -Recurse -Force
    }
}
