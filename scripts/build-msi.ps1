param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [string]$WixBinPath = ""
)

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$rootDir = Split-Path -Parent $scriptDir
$distDir = Join-Path $rootDir "dist"
$installerDir = Join-Path $rootDir "installer"

& (Join-Path $scriptDir "build.ps1") -Configuration $Configuration
if ($LASTEXITCODE -ne 0)
{
    exit $LASTEXITCODE
}

$required = @("InfoWallpaper.exe", "InfoWallpaper.exe.config", "InfoWallpaperWD.exe", "InfoWallpaperWD.exe.config")
foreach ($file in $required)
{
    if (-not (Test-Path (Join-Path $distDir $file)))
    {
        Write-Error "Missing $file in dist. Build failed."
        exit 1
    }
}

if (-not (Test-Path (Join-Path $distDir "license.rtf")))
{
    $licenseSrc = Join-Path $installerDir "license.rtf"
    if (Test-Path $licenseSrc)
    {
        Copy-Item -Path $licenseSrc -Destination (Join-Path $distDir "license.rtf") -Force
    }
    else
    {
        Write-Error "Missing installer\\license.rtf."
        exit 1
    }
}

$candle = $null
$light = $null

if ($WixBinPath)
{
    $candle = Join-Path $WixBinPath "candle.exe"
    $light = Join-Path $WixBinPath "light.exe"
}
else
{
    $candleCmd = Get-Command candle.exe -ErrorAction SilentlyContinue
    $lightCmd = Get-Command light.exe -ErrorAction SilentlyContinue
    if ($candleCmd -and $lightCmd)
    {
        $candle = $candleCmd.Source
        $light = $lightCmd.Source
    }
    else
    {
        $fallbacks = @(
            "C:\\Program Files (x86)\\WiX Toolset v3.14\\bin",
            "C:\\Program Files\\WiX Toolset v3.14\\bin",
            "C:\\Program Files (x86)\\WiX Toolset v3.11\\bin",
            "C:\\Program Files\\WiX Toolset v3.11\\bin",
            "C:\\Program Files (x86)\\WiX Toolset v3.10\\bin",
            "C:\\Program Files\\WiX Toolset v3.10\\bin",
            "C:\\Program Files (x86)\\WiX Toolset v3.9\\bin",
            "C:\\Program Files\\WiX Toolset v3.9\\bin"
        )
        foreach ($path in $fallbacks)
        {
            if (Test-Path (Join-Path $path "candle.exe"))
            {
                $candle = Join-Path $path "candle.exe"
                $light = Join-Path $path "light.exe"
                break
            }
        }
    }
}

if (-not $candle -or -not $light)
{
    Write-Error "WiX Toolset not found. Install WiX Toolset v3.11 and ensure candle.exe/light.exe are in PATH, or pass -WixBinPath."
    exit 1
}

$wxsX86 = Join-Path $installerDir "InfoWallpaper.x86.wxs"
$wxsX64 = Join-Path $installerDir "InfoWallpaper.x64.wxs"
$wxsBundle = Join-Path $installerDir "InfoWallpaper.Bundle.wxs"

$wixobjX86 = Join-Path $installerDir "InfoWallpaper.x86.wixobj"
$wixobjX64 = Join-Path $installerDir "InfoWallpaper.x64.wixobj"
$wixobjBundle = Join-Path $installerDir "InfoWallpaper.Bundle.wixobj"

$msiX86 = Join-Path $distDir "InfoWallpaper.x86.msi"
$msiX64 = Join-Path $distDir "InfoWallpaper.x64.msi"
$bundleExe = Join-Path $distDir "InfoWallpaper-setup.exe"

& $candle -nologo -arch x86 -dSourceDir="$distDir" -out $wixobjX86 $wxsX86
if ($LASTEXITCODE -ne 0)
{
    exit $LASTEXITCODE
}

& $light -nologo -ext WixUIExtension -out $msiX86 $wixobjX86
if ($LASTEXITCODE -ne 0)
{
    exit $LASTEXITCODE
}

& $candle -nologo -arch x64 -dSourceDir="$distDir" -out $wixobjX64 $wxsX64
if ($LASTEXITCODE -ne 0)
{
    exit $LASTEXITCODE
}

& $light -nologo -ext WixUIExtension -out $msiX64 $wixobjX64
if ($LASTEXITCODE -ne 0)
{
    exit $LASTEXITCODE
}

& $candle -nologo -ext WixBalExtension -dSourceDir="$distDir" -out $wixobjBundle $wxsBundle
if ($LASTEXITCODE -ne 0)
{
    exit $LASTEXITCODE
}

& $light -nologo -ext WixBalExtension -out $bundleExe $wixobjBundle
if ($LASTEXITCODE -ne 0)
{
    exit $LASTEXITCODE
}

Write-Host "Bundle created at $bundleExe"
