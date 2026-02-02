# InfoWallpaper

Hecho por getlockless.com

Programa tipo BGInfo para mostrar en el escritorio el nombre del equipo, el usuario y las IPv4 locales.
English version: `README.md`.

## Requisitos
- Windows 7 SP1 hasta Windows 11 (x86/x64)
- .NET Framework 4.0 o superior
- Permisos de administrador para instalar el servicio watchdog

## Compilar
En PowerShell (en la carpeta raiz):

```
.\scripts\build.ps1
```

Los binarios quedaran en `dist`.

## Crear instalador (EXE x86/x64)
Requiere WiX Toolset v3.11 instalado en el equipo de build.

```
.\scripts\build-msi.ps1
```

Se generan:
- `dist\InfoWallpaper-setup.exe` (instalador unico x86/x64)
- `dist\InfoWallpaper.x86.msi`
- `dist\InfoWallpaper.x64.msi`

Instalacion silenciosa (EXE):
```
InfoWallpaper-setup.exe /quiet /norestart
```

Instalacion silenciosa (MSI):
```
msiexec /i InfoWallpaper.x64.msi /qn
```

Desinstalar:
```
msiexec /x InfoWallpaper.x64.msi /qn
```

## Instalar (silencioso)
Ejecutar como Administrador:

```
.\scripts\install.ps1
```

Esto instala los binarios en `C:\Program Files\InfoWallpaper` y crea el servicio `InfoWallpaperWD`.

## Desinstalar
Ejecutar como Administrador:

```
.\scripts\uninstall.ps1
```

## Configuracion
- `InfoWallpaper.exe.config`
  - `RefreshMinutes` (por defecto 5)
  - `WindowMargin` (margen en pixeles)
  - `RightMargin`, `BottomMargin` (margen independiente derecha/abajo)
  - `ExtraWidthPadding` (extra para evitar cortes en el borde derecho)
  - `ShadowPadding` (padding extra por sombra)
  - `BaseFontSize`, `MinFontSize`, `MaxFontSize`
  - `AbsoluteMinFontSize` (minimo absoluto para que el texto siempre quepa)
  - `WallpaperOutputPath` (ruta del wallpaper generado; vacio = por defecto)
- `InfoWallpaperWD.exe.config`
  - `CheckSeconds` (por defecto 30)

## Notas
- En Windows 11 se recomienda el modo wallpaper (por defecto).
- Se detectan cambios manuales del fondo y se vuelve a renderizar automaticamente.
- Se muestran todas las IPv4 activas y se actualiza al cambiar la red.
- Log: `%LOCALAPPDATA%\InfoWallpaper\overlay.log`

## Contribuir
Lee `CONTRIBUTING.md` y `CODE_OF_CONDUCT.md`.

## Licencia
MIT. Ver `LICENSE`.

## Avisos de terceros
Ver `THIRD_PARTY_NOTICES.md`.

## Aviso legal
Este proyecto es de codigo abierto y se ofrece "tal cual", sin garantias de ningun tipo.
El autor no se hace responsable del uso, modificaciones o distribuciones derivadas.
