#requires -Version 7.4
param(
    [Parameter(Mandatory)] [string] $Executable,
    [string] $Destination = (Join-Path $PSScriptRoot 'publish')
)
$ErrorActionPreference = 'Stop'
$exe = (Get-Item -LiteralPath $Executable).FullName
$version = ([xml](Get-Content -Raw -LiteralPath "$PSScriptRoot\App\Opacity.csproj")).Project.PropertyGroup.Version
$name = "Opacity-$version"
$folder = Join-Path $Destination $name
$zip = "$folder.zip"
foreach ($path in $folder, $zip, "$zip.sha256") {
    if (Test-Path -LiteralPath $path) { throw "Choose a new output location. Already exists at $path" }
}
$signature = Get-AuthenticodeSignature -LiteralPath $exe
if ($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate) {
    throw 'Expected a signed, timestamped executable.'
}
$info = (Get-Item -LiteralPath $exe).VersionInfo
if ($info.ProductName -ne 'Opacity Wrap' -or $info.ProductVersion.Split('+')[0] -ne $version) {
    throw "Expected Opacity Wrap $version."
}
$hash = (Get-FileHash -LiteralPath $exe).Hash.ToLowerInvariant()
$scratch = [IO.Directory]::CreateTempSubdirectory('opacity-release-').FullName
Write-Host "Test profiles and failure logs in $scratch"
$fixtures = Join-Path $scratch 'fixtures'
$tests = Join-Path $PSScriptRoot 'Tests'

function Invoke-OpacityDiagnostic($Profile, $Mode, $Log, [string[]] $Markers, $ExpectedExit = 0) {
    $root = Join-Path $fixtures $Profile
    $environment = @{
        OPACITY_PROFILE = $root
        OPACITY_CAPTURE_PLAYLIST = 'Sample'
        OPACITY_TEST_ARCHIVE = $null
        WMPL_WRAP_DATA = Join-Path $scratch 'unused'
    }
    $process = Start-Process -FilePath $exe -ArgumentList $Mode -Environment $environment -WorkingDirectory $scratch -WindowStyle Hidden -PassThru
    if (!$process.WaitForExit(120000)) {
        $process.Kill()
        throw "$Mode timed out for $Profile"
    }
    $logPath = Join-Path $root $Log
    if ($process.ExitCode -ne $ExpectedExit -or (Test-Path -LiteralPath "$root\failure.log")) {
        throw "$Mode exited $($process.ExitCode) for $Profile. Check $logPath"
    }
    $lines = Get-Content -LiteralPath $logPath
    foreach ($marker in $Markers) {
        if (!($lines -like "$marker*")) { throw "Missing '$marker' in $logPath" }
    }
    Write-Host "PASS $Profile $Mode"
}

dotnet build "$PSScriptRoot\Opacity.slnx" -c Release
if ($LASTEXITCODE) { throw 'Build failed.' }
dotnet run --project $tests -c Release --no-build -- --prepare-release $fixtures
if ($LASTEXITCODE) { throw 'Fixture creation failed.' }
$offline = Join-Path $scratch 'offline'
if (Get-Command ffmpeg -CommandType Application -ErrorAction SilentlyContinue) {
    New-Item -ItemType Directory -Path "$offline\audio" -Force | Out-Null
    foreach ($ext in 'mp3', 'flac') {
        ffmpeg -nostdin -loglevel error -i "$fixtures\player\audio\first.wav" "$offline\audio\test.$ext"
        if ($LASTEXITCODE) { throw "$ext test audio generation failed." }
    }
} else { Write-Warning 'FFmpeg unavailable. Skipping optional MP3 and FLAC tag-write tests.' }
$cache = $env:OPACITY_TEST_MB
try {
    $env:OPACITY_TEST_MB = $null
    dotnet run --project $tests -c Release --no-build -- $offline
    if ($LASTEXITCODE) { throw 'Offline checks failed.' }
} finally { $env:OPACITY_TEST_MB = $cache }

# A missing-fixture run must fail. This guards against WPF masking the diagnostic exit code.
Invoke-OpacityDiagnostic 'invalid' '--check-player' 'result.txt' 'System.InvalidOperationException: Expected two silent fixtures.' 1
Invoke-OpacityDiagnostic 'player' '--check-player' 'result.txt' 'PASS pause, transition and two completions'
Invoke-OpacityDiagnostic 'player' '--check-repeat' 'repeat.txt' 'PASS playlist Shuffle'
Invoke-OpacityDiagnostic 'close' '--check-close' 'close.txt' @('PASS playing before close', 'PASS window closed')
$widths = @('1920 OK', '1000 OK', '1280 OK')
Invoke-OpacityDiagnostic 'empty' '--capture' 'checks.txt' ($widths + '0 tracks, 0 plays')
Invoke-OpacityDiagnostic 'library' '--capture' 'checks.txt' ($widths + @(
    '5000 tracks, 15000 plays', 'PASS 15000 listens, 5000 dated, 10000 baseline',
    'PASS CD selection', 'PASS playlist order persisted', 'Same bilingual match: True'
))
Get-Content -LiteralPath "$fixtures\library\checks.txt" -TotalCount 3

# Only copy the verified binary and explicit public support files.
$stage = New-Item -ItemType Directory -Path "$scratch\$name"
Copy-Item -LiteralPath $exe -Destination "$stage\Opacity.exe"
if ((Get-FileHash -LiteralPath "$stage\Opacity.exe").Hash -ne $hash) { throw 'Binary changed during validation.' }
Set-Content -LiteralPath "$stage\Opacity.exe.sha256" -Value "$hash  Opacity.exe" -Encoding ascii
Copy-Item -LiteralPath "$PSScriptRoot\README.md", "$PSScriptRoot\App\Assets\OFL.txt",
    "$PSScriptRoot\Licenses\gpl-3.0.txt", "$PSScriptRoot\Licenses\lgpl-3.0.txt" -Destination $stage
New-Item -ItemType Directory -Path $Destination -Force | Out-Null
Compress-Archive -LiteralPath $stage.FullName -DestinationPath $zip
Set-Content -LiteralPath "$zip.sha256" -Value "$((Get-FileHash -LiteralPath $zip).Hash.ToLowerInvariant())  $name.zip" -Encoding ascii
Copy-Item -LiteralPath $stage.FullName -Destination $folder -Recurse
Write-Host "Verified $($info.ProductVersion) and packaged $zip"

# Remove only this run's temporary files after success. Keep failures for diagnosis.
$resolved = (Get-Item -LiteralPath $scratch).FullName
if ($resolved -eq $scratch -and (Split-Path $resolved -Parent) -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and
    (Split-Path $resolved -Leaf) -like 'opacity-release-*') {
    Remove-Item -LiteralPath $resolved -Recurse -Force -ErrorAction Continue
}
