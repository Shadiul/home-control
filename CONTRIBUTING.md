# Contributing to Home Control

Thanks for helping. Bug reports, fixes, design ideas and support for more devices are all welcome.

## Getting started

You need Windows 10 or 11 (x64) and the [.NET 10 SDK](https://dotnet.microsoft.com/download). Visual Studio isn't
needed.

```
native\build.ps1                # release build -> %LOCALAPPDATA%\Temp\HomeControlBuild\publish
```

Run `HomeControl.exe` from that folder. `installer\package.ps1` also makes the installer and the portable zip, and needs
[Inno Setup](https://jrsoftware.org/isinfo.php) 6.6 or later.

You don't need any devices to work on the app:

- `HomeControl.exe --demo` runs with a simulated light and two simulated air conditioners. Nothing is sent over the
  network and your own settings aren't touched.
- `HomeControl.exe --demo --devices many` adds devices of an imaginary brand that can do more and less than the real
  ones: lights without colour or brightness, an air conditioner with other modes and speeds, a plug, an air purifier and
  a sensor. Use it to check that a screen fits any device. `--devices none` starts with an empty home.
- `HomeControl.exe --demo --screenshots <folder>` renders every page and quick panel tab, in light and dark themes,
  without showing a window. Please attach before/after screenshots to pull requests that change the UI.
- `probe\` is a console program for trying protocol code against a real device (`Probe.exe find` lists what every driver
  finds on your network; `Probe.exe gree` finds, pairs and reads Gree air conditioners;
  `Probe.exe update` shows what the update check finds).

`dotnet test tests` runs the tests. They need no devices or network.

Every push and pull request is built and tested on GitHub (see `.github/workflows/build.yml`); the run's page has the
installer and the portable zip.

## How the code is laid out

- `native/Core/`: settings, protocols and the device engine, with no UI code.
  - `Devices/` is the engine: `IDeviceDriver.cs` (what a driver is), `Feature.cs` (what a device can do),
    `DeviceSession.cs` (one device's live state) and `DeviceHub.cs` (all of them). The drivers are there too, and so
    are the scenes (`Scenes.cs`), which work out their changes from what each device can do.
  - Protocols. Tuya: `TuyaLight.cs`, `TuyaLink.cs`, `TuyaProtocol.cs`, `TuyaCloud.cs`. Gree: `Gree.cs`.
- `native/Pages/`, `native/Shell/` (tray, quick panel, startup), `native/Controls/`, `native/Art/` (drawings). Screens
  work from `App.Devices` and each device's features, and never from its brand. `Controls/FeatureCards.cs` makes a
  control for any feature, and `Controls/DeviceParts.cs` has the icons, colours and tabs the screens share.
- `native/Core/Updates.cs` finds, downloads and checks new releases; `native/UpdateService.cs` is how the screens use it.
- `native/MusicSync.cs`: which light follows the music, and putting it back afterwards.
- `native/Music/`: audio capture, analysis and the music sync engine.

## Adding support for a device

Each brand has a **driver**, and the app never needs to know which one it's talking to:

1. Write an `IDeviceDriver`: how to find the brand's devices, how to pair with one, and what to save for it.
2. Write its `IDeviceLink`: what the device can do (a list of `Feature`s), how to read it and how to change it. Use
   the keys in `Keys` wherever one fits, so the app knows what they mean.
   Set `OnlyInModes` and `TurnsOff` on a feature that depends on the mode or excludes another.
3. Fill in `About` and `SearchTips`, which the **Add device** guide shows.
4. If the user has to enter something, such as a key, set `Needs` on what you find and list the fields in `Details`: the
   guide and Settings ask for them. A `Lookup` can fetch them from the user's account with the brand, and
   `PairingChangesId` lets a device that was paired again be recognised.
5. Add the driver to `Drivers.All`.

`GreeDriver.cs` is the shortest example to start from. There's no screen to write: the guide, Home, the pages, the quick
panel and the tray menu are made from the driver and its features. Standard keys get the drawn controls (the bulb, the temperature dial, the
mode cards), and any other feature gets a plain switch, slider, list, colour button or reading under More options.
Devices that are neither lights nor air conditioners (`Kinds.Other`) get a page of those. Temperatures are in °C.

Whatever the device:

1. Add a `probe` command that finds the device and reads it, so others with the same device can test without the app.
2. Add tests for anything that translates values, as `tests/MapTests.cs` does. They run without the device.
3. Say in the pull request exactly which models and firmware you tested.

### Safety rules for device code

People will run this against hardware they paid for, so:

- Only use what the device's own app does in normal use. Never write to firmware, flash or configuration memory,
  and never send commands you've only guessed.
- Read before you write, and change only what the user asked for. If you have to take control of something (a mode
  the phone app normally runs), give it back when the app stops, errors or quits.
- Keep everything on the local network unless the device has no local control. No telemetry, no third-party servers. (The daily
  update check only asks GitHub for the newest release, and can be turned off.)
- Keys and passwords stay in the user's settings file (`%APPDATA%\Home Control\config.json`). Never log them, put
  them in error messages or commit them. Use the demo or made-up values in tests, docs and screenshots.

## Pull requests

- One change per pull request, with a short description of what changed and how you tested it.
- Keep the UI text short and plain, in the style the app already uses.
- Match the code style around you. Comments say why, not what.
- By contributing, you agree that your work is released under the [MIT licence](LICENSE).
