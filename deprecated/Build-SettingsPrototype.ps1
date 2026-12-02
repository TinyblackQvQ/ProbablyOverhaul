param([string] $Configuration = 'Release')

$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot 'experiments/settings-prototype'
dotnet build (Join-Path $PSScriptRoot 'experiments/SettingsPrototype.csproj') -c $Configuration --nologo -m:1 -nr:false -p:UseSharedCompilation=false -v:quiet
if ($LASTEXITCODE -ne 0) { throw 'Settings prototype build failed.' }

$output = Join-Path $PSScriptRoot "dist/bin/SettingsPrototype/$Configuration/netstandard2.1"
$package = Join-Path $PSScriptRoot 'dist/packages/ProbablyOverhaulSettingsPrototype'
$manifestFile = Join-Path $source 'manifest.xml'
[xml] $manifest = Get-Content -LiteralPath $manifestFile -Raw
$listed = @($manifest.Manifest.Assemblies.Assembly)
New-Item -ItemType Directory -Path $package -Force | Out-Null
foreach ($assembly in $listed) {
    Copy-Item -LiteralPath (Join-Path $output $assembly) -Destination $package -Force
}
Copy-Item -LiteralPath $manifestFile -Destination $package -Force
$extra = Get-ChildItem -LiteralPath $package -File -Filter '*.dll' | Where-Object Name -NotIn $listed
if ($extra) { throw "Package contains unlisted DLLs: $($extra.Name -join ', ')" }
Write-Output "Package: $package"
