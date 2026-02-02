param(
    [string]$InstallDir = (Join-Path $env:ProgramFiles "InfoWallpaper"),
    [string]$ServiceName = "InfoWallpaperWD"
)

function Test-Admin {
    $currentIdentity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($currentIdentity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-Admin))
{
    Write-Host "Elevating to Administrator..."
    $argsList = @()
    if ($PSBoundParameters.ContainsKey("InstallDir")) { $argsList += @("-InstallDir", "`"$InstallDir`"") }
    if ($PSBoundParameters.ContainsKey("ServiceName")) { $argsList += @("-ServiceName", "`"$ServiceName`"") }
    Start-Process -FilePath "powershell.exe" -Verb RunAs -ArgumentList @("-ExecutionPolicy", "Bypass", "-File", "`"$PSCommandPath`"") + $argsList
    exit 0
}

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$rootDir = Split-Path -Parent $scriptDir
$distDir = Join-Path $rootDir "dist"

$overlayExe = Join-Path $distDir "InfoWallpaper.exe"
$serviceExe = Join-Path $distDir "InfoWallpaperWD.exe"

if (-not (Test-Path $overlayExe) -or -not (Test-Path $serviceExe))
{
    Write-Error "Build outputs not found. Run scripts\\build.ps1 first."
    exit 1
}

if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue)
{
    sc.exe stop $ServiceName | Out-Null
    Start-Sleep -Seconds 2
    sc.exe delete $ServiceName | Out-Null
    Start-Sleep -Seconds 2
}

New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
Copy-Item -Path (Join-Path $distDir "*") -Destination $InstallDir -Force

$serviceExePath = Join-Path $InstallDir "InfoWallpaperWD.exe"

Write-Host "Creating service $ServiceName..."
try
{
    New-Service -Name $ServiceName -BinaryPathName ("`"$serviceExePath`"") -DisplayName "InfoWallpaper Watchdog" -StartupType Automatic -ErrorAction Stop
}
catch
{
    Write-Host "New-Service failed, trying sc.exe..."
    & sc.exe create $ServiceName ("binPath= `"$serviceExePath`"") "start= auto" "DisplayName= InfoWallpaper Watchdog"
    if ($LASTEXITCODE -ne 0) { throw "sc create failed with exit code $LASTEXITCODE" }
}

sc.exe description $ServiceName "Keeps InfoWallpaper overlay running for logged-on users." | Out-Null
sc.exe failure $ServiceName reset= 0 actions= restart/5000 | Out-Null
sc.exe start $ServiceName
if ($LASTEXITCODE -ne 0) { throw "sc start failed with exit code $LASTEXITCODE" }

Write-Host "Installed to $InstallDir and started $ServiceName"
sc.exe query $ServiceName
