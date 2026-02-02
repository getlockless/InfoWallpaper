param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release"
)

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$rootDir = Split-Path -Parent $scriptDir
$overlayProj = Join-Path $rootDir "src\OverlayApp\OverlayApp.csproj"
$serviceProj = Join-Path $rootDir "src\WatchdogService\WatchdogService.csproj"
$distDir = Join-Path $rootDir "dist"

$msbuild = Get-Command msbuild -ErrorAction SilentlyContinue
if (-not $msbuild)
{
    $fwMsbuild = "C:\\Windows\\Microsoft.NET\\Framework\\v4.0.30319\\MSBuild.exe"
    $fw64Msbuild = "C:\\Windows\\Microsoft.NET\\Framework64\\v4.0.30319\\MSBuild.exe"

    if (Test-Path $fw64Msbuild)
    {
        $msbuild = @{ Source = $fw64Msbuild }
    }
    elseif (Test-Path $fwMsbuild)
    {
        $msbuild = @{ Source = $fwMsbuild }
    }
}

if (-not $msbuild)
{
    Write-Error "msbuild not found. Install Build Tools for Visual Studio or ensure .NET Framework 4.0 MSBuild is available."
    exit 1
}

& $msbuild.Source $overlayProj /p:Configuration=$Configuration /p:Platform=AnyCPU /t:Build
if ($LASTEXITCODE -ne 0)
{
    exit $LASTEXITCODE
}

& $msbuild.Source $serviceProj /p:Configuration=$Configuration /p:Platform=AnyCPU /t:Build
if ($LASTEXITCODE -ne 0)
{
    exit $LASTEXITCODE
}

New-Item -ItemType Directory -Force -Path $distDir | Out-Null

$overlayOut = Join-Path $rootDir ("src\OverlayApp\bin\{0}" -f $Configuration)
$serviceOut = Join-Path $rootDir ("src\WatchdogService\bin\{0}" -f $Configuration)

Get-ChildItem $overlayOut -Filter "InfoWallpaper.*" | Copy-Item -Destination $distDir -Force
Get-ChildItem $serviceOut -Filter "InfoWallpaperWD.*" | Copy-Item -Destination $distDir -Force

Write-Host "Build OK. Files copied to $distDir"
