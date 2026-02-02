# InfoWallpaper

Made by getlockless.com

BGInfo-style program to show the computer name, user, and local IPv4 addresses on the desktop.
Version en espanol: `README.es.md`.

## Requirements
- Windows 7 SP1 up to Windows 11 (x86/x64)
- .NET Framework 4.0 or newer
- Administrator permissions to install the watchdog service

## Build
In PowerShell (from the repo root):

```
.\scripts\build.ps1
```

Binaries are copied to `dist`.

## Build installer (x86/x64 EXE)
Requires WiX Toolset v3.11+ installed on the build machine.

```
.\scripts\build-msi.ps1
```

Outputs:
- `dist\InfoWallpaper-setup.exe` (single x86/x64 installer)
- `dist\InfoWallpaper.x86.msi`
- `dist\InfoWallpaper.x64.msi`

Silent install (EXE):
```
InfoWallpaper-setup.exe /quiet /norestart
```

Silent install (MSI):
```
msiexec /i InfoWallpaper.x64.msi /qn
```

Uninstall:
```
msiexec /x InfoWallpaper.x64.msi /qn
```

## Install (silent)
Run as Administrator:

```
.\scripts\install.ps1
```

This installs binaries to `C:\Program Files\InfoWallpaper` and creates the `InfoWallpaperWD` service.

## Uninstall
Run as Administrator:

```
.\scripts\uninstall.ps1
```

## Configuration
- `InfoWallpaper.exe.config`
  - `RefreshMinutes` (default 5)
  - `WindowMargin` (margin in pixels)
  - `RightMargin`, `BottomMargin` (independent right/bottom margin)
  - `ExtraWidthPadding` (extra width to avoid right-edge clipping)
  - `ShadowPadding` (extra padding for shadow)
  - `BaseFontSize`, `MinFontSize`, `MaxFontSize`
  - `AbsoluteMinFontSize` (absolute min so text always fits)
  - `WallpaperOutputPath` (generated wallpaper path; empty = default)
- `InfoWallpaperWD.exe.config`
  - `CheckSeconds` (default 30)

## Notes
- On Windows 11 the wallpaper mode is recommended (default).
- Manual wallpaper changes are detected and re-rendered automatically.
- All active IPv4 addresses are shown and updated on network changes.
- Log: `%LOCALAPPDATA%\InfoWallpaper\overlay.log`

## Contributing
Read `CONTRIBUTING.md` and `CODE_OF_CONDUCT.md`.

## License
MIT. See `LICENSE`.

## Third-party notices
See `THIRD_PARTY_NOTICES.md`.

## Disclaimer
This project is open source and provided "as is", without warranties of any kind.
The author is not responsible for use, modifications, or derived distributions.
