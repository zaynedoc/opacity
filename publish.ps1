param(
    [string] $Destination = (Join-Path $PSScriptRoot 'publish'),
    [string] $SignTool,
    [string] $SigningLibrary,
    [string] $SigningMetadata
)
$ErrorActionPreference = 'Stop'
dotnet publish (Join-Path $PSScriptRoot 'App') -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=embedded -o $Destination
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
$exe = Join-Path $Destination 'Opacity.exe'
if ($SignTool -or $SigningLibrary -or $SigningMetadata) {
    if (!$SignTool -or !$SigningLibrary -or !$SigningMetadata) { throw 'Provide all three signing parameters.' }
    & $SignTool sign /fd SHA256 /tr http://timestamp.acs.microsoft.com /td SHA256 /dlib $SigningLibrary /dmdf $SigningMetadata $exe
    if ($LASTEXITCODE -ne 0) { throw 'Signing failed' }
    & $SignTool verify /pa $exe
    if ($LASTEXITCODE -ne 0) { throw 'Signature check failed' }
} else { Write-Warning 'Unsigned developer build' }
Get-FileHash -Algorithm SHA256 -LiteralPath $exe
