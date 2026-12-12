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
    WiZ: `Wiz.cs`. `HomeNetwork.cs` and `Mdns.cs` are for any driver.
- `native/Pages/`, `native/Shell/` (tray, quick panel, startup), `native/Controls/`, `native/Art/` (pictures from `native/Assets/Art`, and the live drawing over them; see `art/README.md`). Screens
  work from `App.Devices` and each device's features, and never from its brand. `Controls/FeatureCards.cs` makes a
  control for any feature, and `Controls/DeviceParts.cs` has the icons, colours and tabs the screens share.
- `native/Core/Updates.cs` finds, downloads and checks new releases; `native/UpdateService.cs` is how the screens use it.
- `native/MusicSync.cs`: which light follows the music, and putting it back afterwards.
- `native/Music/`: audio capture, analysis and the music sync engine.

## Adding support for a device

Each brand is a **driver**: one or two files that find its devices and translate its protocol. There's no screen to
write. [docs/adding-a-brand.md](docs/adding-a-brand.md) explains the parts, and
[`tests/ExampleDriver.cs`](tests/ExampleDriver.cs) is a complete one to copy.

Whatever the device:

1. Check that `Probe.exe find` lists it, so others with the same device can test without the app.
2. Test it against a pretend device, as `tests/ExampleDriverTests.cs` does. Tests run without the real one.
3. Say in the pull request exactly which models and firmware you tested.

### Safety rules for device code

People will run this against hardware they paid for, so:

- Only use what the device's own app does in normal use. Never write to firmware, flash or configuration memory,
  and never send commands you've only guessed.
- Read before you write, and change only what the user asked for. If you have to take control of something (a mode
  the phone app normally runs), give it back when the app stops, errors or quits.
- Keep everything on the local network unless the device has no local control. No telemetry, no third-party
  servers. (The daily update check only asks GitHub for the newest release, and can be turned off.)
- Keys and passwords stay in the user's settings file (`%APPDATA%\Home Control\config.json`). Never log them, put
  them in error messages or commit them. Use the demo or made-up values in tests, docs and screenshots.

## Pull requests

- One change per pull request, with a short description of what changed and how you tested it.
- Keep the UI text short and plain, in the style the app already uses.
- Match the code style around you. Comments say why, not what.
- By contributing, you agree that your work is released under the [MIT licence](LICENSE).
