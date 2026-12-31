param(
    [switch]$Test,
    [switch]$UiBuild,
    [switch]$Installer,
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$msbuild = @(
    "${env:ProgramFiles(x86)}\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe",
    "${env:ProgramFiles}\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe",
    "${env:ProgramFiles}\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe",
    "${env:ProgramFiles}\Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\MSBuild.exe"
) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1

if (-not $msbuild) {
    throw "MSBuild tidak dijumpai. Pasang Visual Studio Build Tools 2022 dengan workload .NET desktop build."
}

Write-Host "MSBuild: $msbuild"
& $msbuild (Join-Path $root "src\AnimeGamesLauncher.csproj") /t:Rebuild "/p:Configuration=$Configuration" /v:minimal /nologo
if ($LASTEXITCODE -ne 0) { throw "Build gagal (kod $LASTEXITCODE)." }

$exe = Join-Path $root "dist\AnimeGamesLauncher.exe"
if (-not (Test-Path -LiteralPath $exe)) { throw "Output tidak dijumpai: $exe" }
Write-Host "Siap: $exe ($([math]::Round((Get-Item -LiteralPath $exe).Length / 1KB)) KB)"

if ($UiBuild) {
    # Second copy without requireAdministrator so UI automation scripts can drive it from a normal prompt.
    & $msbuild (Join-Path $root "src\AnimeGamesLauncher.csproj") /t:Rebuild "/p:Configuration=$Configuration" `
        "/p:ApplicationManifest=..\tools\app.uitest.manifest" "/p:OutputPath=..\tests\ui-build\" "/p:IntermediateOutputPath=obj-uitest\" /v:minimal /nologo
    if ($LASTEXITCODE -ne 0) { throw "Build UI ujian gagal (kod $LASTEXITCODE)." }
    Write-Host "Ujian UI: $(Join-Path $root 'tests\ui-build\AnimeGamesLauncher.exe')"
}

if ($Installer) {
    $makensis = @(
        "${env:ProgramFiles(x86)}\NSIS\makensis.exe",
        "${env:ProgramFiles}\NSIS\makensis.exe"
    ) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $makensis) { throw "NSIS (makensis.exe) tidak dijumpai. Pasang NSIS 3 dahulu." }
    $info = Get-Content -LiteralPath (Join-Path $root "src\Properties\AssemblyInfo.cs") -Raw
    $m = [regex]::Match($info, 'AssemblyVersion\("(\d+)\.(\d+)\.(\d+)\.(\d+)"\)')
    if (-not $m.Success) { throw "Versi AssemblyInfo tidak dapat dibaca." }
    $ver3 = "$($m.Groups[1].Value).$($m.Groups[2].Value).$($m.Groups[3].Value)"
    $ver4 = "$ver3.$($m.Groups[4].Value)"
    Write-Host "NSIS: $makensis"
    & $makensis "/DAPP_VERSION=$ver3" "/DAPP_VERSION_4=$ver4" (Join-Path $root "installer\AnimeGamesLauncher.nsi")
    if ($LASTEXITCODE -ne 0) { throw "Pembinaan pemasang gagal (kod $LASTEXITCODE)." }
    $setup = Join-Path $root "dist\AnimeGamesLauncher-Setup-$ver3.exe"
    if (-not (Test-Path -LiteralPath $setup)) { throw "Pemasang tidak dijumpai: $setup" }
    Write-Host "Pemasang: $setup ($([math]::Round((Get-Item -LiteralPath $setup).Length / 1KB)) KB)"
}

if ($Test) {
    $csc = Join-Path (Split-Path -Parent $msbuild) "Roslyn\csc.exe"
    $coreSources = Get-ChildItem (Join-Path $root "src\Core") -Filter *.cs | ForEach-Object { $_.FullName }
    $testExe = Join-Path $root "tests\CoreTests.exe"
    & $csc /nologo /langversion:7.3 /optimize+ /target:exe "/out:$testExe" `
        /r:System.dll /r:System.Core.dll @coreSources (Join-Path $root "tests\CoreTests.cs")
    if ($LASTEXITCODE -ne 0) { throw "Kompilasi ujian gagal." }
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw "Ujian teras gagal." }
}
