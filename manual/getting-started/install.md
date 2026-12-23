# Installing

TTWC runs on Windows 10 or 11 (64-bit).

1. Go to the [Releases page](https://github.com/mm5agm/Ten_Tec_Web_Control/releases) and download **Ten_Tec_Web_Control_Setup.exe** from the newest release.
2. Run it. Windows asks for permission because it installs into Program Files. Windows may also warn that the program is from an unknown publisher: choose **More info**, then **Run anyway**.
3. The installer puts **Ten-Tec Web Control** on the desktop and in the Start menu.

It installs to `C:\Program Files\MM5AGM\Ten-Tec Web Control`. Uninstall it from **Settings > Apps** like any other program.

## Where your settings are kept

`%LOCALAPPDATA%\MM5AGM\Ten-Tec Web Control\settings.json`

This holds the serial port and every receive setting (frequency, mode, filter, levels). Uninstalling does not remove it.

The view and display colour you choose are kept by your web browser, not in this file. See [Choose a view](../how-to/choose-a-view.md).

## Building it yourself

With the [.NET 10 SDK](https://dotnet.microsoft.com/download) installed:

```
dotnet run --project src/TenTecWebControl
```
