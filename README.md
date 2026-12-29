# Getmonitored

Change your monitor's settings from Windows, without its physical buttons.

![The Getmonitored window](screenshot.png)

- Brightness, contrast, sharpness, colour, volume, input and menu language, for whatever your monitor supports
- Quick sliders from the icon near the clock, for external monitors and laptop screens
- Keyboard shortcuts for brightness, including ones with the Windows key
- Brightness by time of day, and dimming while you're away
- Turn a monitor off and on
- Light and dark themes

It talks to external monitors over DDC/CI, so that setting has to be on in the monitor's own menu. Inspired by [Twinkle Tray](https://twinkletray.com).

## Run it

You need Windows 11. Windows 10 may work, but hasn't been tried. Nothing else has to be installed.

```powershell
git clone https://github.com/jaichhabra/Getmonitored.git
.\Getmonitored\Getmonitored.cmd
```

If you download the ZIP instead, right-click it, choose Properties, tick Unblock, and then extract it. Otherwise Windows blocks the script without saying so.

## Build an .exe

```powershell
powershell -ExecutionPolicy RemoteSigned -File .\Getmonitored.ps1 -Build
```

The .exe isn't signed, so Smart App Control blocks it on PCs where that is on. Use `Getmonitored.cmd` there.

## Check the logic

```powershell
powershell -ExecutionPolicy RemoteSigned -File .\Getmonitored.ps1 -Test
```

## Known problems

- With only one screen, "Turn off" may not hold on a monitor the app has not seen turn back on yet. It uses Windows' own screen-off there, and a ViewSonic VX3219-PC-MHD kept switching between off and on with that.
- Switching inputs, the reset buttons and using two real external monitors haven't been tested.
- It has only been tried on one external monitor (that ViewSonic) and one laptop screen.
