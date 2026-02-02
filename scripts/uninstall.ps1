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
    Write-Error "Run this script as Administrator."
    exit 1
}

if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue)
{
    sc.exe stop $ServiceName | Out-Null
    Start-Sleep -Seconds 2
    sc.exe delete $ServiceName | Out-Null
    Start-Sleep -Seconds 2
}

Get-Process -Name InfoWallpaper -ErrorAction SilentlyContinue | ForEach-Object {
    try { $_.Kill() } catch { }
}

if (Test-Path $InstallDir)
{
    Remove-Item -Recurse -Force -Path $InstallDir
}

Write-Host "Uninstalled $ServiceName and removed $InstallDir"
