# Contributing to Home Control

Thanks for helping. Bug reports, fixes, design ideas and support for more devices are all welcome.

## Getting started

You need Windows 10 or 11 (x64) and the [.NET 10 SDK](https://dotnet.microsoft.com/download). Visual Studio isn't
needed.

```
cd native
.\build.ps1                     # release build -> %LOCALAPPDATA%\Temp\HomeControlBuild\publish
.\install.ps1                   # install it (Start menu, Settings > Apps)
```

You don't need any devices to work on the app:

- `HomeControl.exe --demo` runs with a simulated light and two simulated air conditioners. Nothing is sent over the
  network and your own settings aren't touched.
- `HomeControl.exe --demo --screenshots <folder>` renders every page and quick panel tab, in light and dark themes,
  without showing a window. Please attach before/after screenshots to pull requests that change the UI.
- `probe\` is a console program for trying protocol code against a real device (`Probe.exe gree` finds, pairs and
  reads Gree air conditioners).

`dotnet test tests` runs the tests. They need no devices or network.

Every push and pull request is built and tested on GitHub (see `.github/workflows/build.yml`); the run's page has the zip.

## How the code is laid out

- `native/Core/`: settings, protocols and the device engine, with no UI code.
  - `Devices/` is the engine: `IDeviceDriver.cs` (what a driver is), `Feature.cs` (what a device can do),
    `DeviceSession.cs` (one device's live state) and `DeviceHub.cs` (all of them). The drivers are there too.
  - Protocols. Tuya: `TuyaLight.cs`, `TuyaLink.cs`, `TuyaProtocol.cs`, `TuyaCloud.cs`. Gree: `Gree.cs`.
- `native/LightSession.cs` and `native/AcHub.cs`: the engine's light and air conditioners, as today's pages use them.
- `native/Pages/`, `native/Shell/` (tray, quick panel, startup), `native/Controls/`, `native/Art/` (drawings).
- `native/Music/`: audio capture, analysis and the music sync engine.

## Adding support for a device

Each brand has a **driver**, and the app never needs to know which one it's talking to:

1. Write an `IDeviceDriver`: how to find the brand's devices, how to pair with one, and what to save for it.
2. Write its `IDeviceLink`: what the device can do (a list of `Feature`s), how to read it and how to change it. Use
   the keys in `Keys` wherever one fits, so the app knows what they mean.
3. Add the driver to `Drivers.All`.

`GreeDriver.cs` is the shortest example to start from. Lights and air conditioners that use the standard keys show up
on today's pages. Those pages are still made for one light and for Gree's options, and other kinds of device have no
page yet: screens that build themselves from any device's features are the next step.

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
- Keep everything on the local network unless the device has no local control. No telemetry, no third-party servers.
- Keys and passwords stay in the user's settings file (`%APPDATA%\Home Control\config.json`). Never log them, put
  them in error messages or commit them. Use the demo or made-up values in tests, docs and screenshots.

## Pull requests

- One change per pull request, with a short description of what changed and how you tested it.
- Keep the UI text short and plain, in the style the app already uses.
- Match the code style around you. Comments say why, not what.
- By contributing, you agree that your work is released under the [MIT licence](LICENSE).
