<img src="art/icon.png" width="96" alt="">

# Home Control

Control Wi-Fi lights and air conditioners from Windows, over your home network.

| Brand | Devices | Needs | Tried with real ones |
| --- | --- | --- | --- |
| **Tuya** (Smart Life) | lights with protocol 3.5 | a local key, which the app helps you get | yes |
| **Gree** (Gree+, EWPE Smart) | air conditioners | nothing | yes |
| **WiZ** (Philips and others) | lights and plugs | nothing | **not yet** |
| **WLED** | LED strips and lamps | nothing | **not yet** |

WiZ and WLED support is new, and was built from their published protocols without the real devices at hand. If you have
one, please [tell us how it goes](../../issues/new/choose). Yours isn't here? [Adding a brand](docs/adding-a-brand.md)
takes one or two files and no UI work.

**Home Control 2.12** is a native Windows 11 app built with **WinUI 3 and the Windows App SDK** (C#, .NET 10), the
same UI framework Windows 11's own apps use. It talks to the devices directly: the light's encrypted local protocol
(Tuya 3.5), the Tuya Cloud API (optional), the Gree air conditioner protocol and music analysis are all in C#.
Nothing else needs to be installed, and no server or account is needed for the air conditioners.

![Home: the time of day, scenes, and a card for each device](docs/screenshots/home.png)

| Light | Climate |
| --- | --- |
| ![The Light page in color mode](docs/screenshots/light.png) | ![The Climate page: temperature dial and modes](docs/screenshots/climate.png) |
| **Music sync** | **Quick panel** (from the notification area) |
| ![Music sync running in the Spectrum style](docs/screenshots/music-sync.png) | ![The quick panel's air conditioner tab](docs/screenshots/quick-panel.png) |

The screenshots show the app's demo devices.

## Install

1. Download the latest `HomeControl-<version>-setup-x64.exe` from [Releases](../../releases) and run it. It installs for
   your account only, with no admin rights, and your settings are kept across updates.
2. Open **Home Control** from the Start menu and click **Add device**: see [First-time setup](#first-time-setup).

From then on the app updates itself: see [Updates](#updates).

Prefer no installer? Extract `HomeControl-<version>-portable-x64.zip` anywhere and run `HomeControl.exe`.
`SHA256SUMS.txt` has each file's checksum.

The installer isn't code-signed yet, so Windows SmartScreen may warn the first time: choose **More info** → **Run
anyway**. Needs Windows 10 (2004) or later, x64.

## Try it without devices

Run `HomeControl.exe --demo` to try it with a sample light and two air conditioners. They're simulated in memory:
nothing is sent over the network, your settings aren't read or changed, and changes last until you close it. It can
run beside the normal app. Add `--devices many` for a home with ten devices, including lights without color, another
make of air conditioner, a plug and a sensor, or `--devices none` for an empty one.

## Using it

The screens are made from your devices: pages, cards, tabs and menus appear for what you have, and each device shows
only what it can do. Pages are along the top: **Home**, **Light** (or **Lights**), **Climate**, **Other devices**,
**Music sync**, and Settings (the gear on the right).

- **Home:** a banner with the time of day and the house seen from above: its lamp glows with the brightest light, and
  the AC blows air while any unit runs. It also shows the room temperatures and how many devices are connected.
  - **Scenes** set everything at once: **Cool down** (ACs to 24 °C with Turbo), **Movie** (light dim blue,
    running ACs on Quiet), **Sleep** (night light, ACs on Sleep at 27 °C) and **All off**. They reach every light and
    air conditioner, and leave other devices alone, since a plug may be running a fridge.
  - **Device cards:** each one is a dark scene lit by its device. A light's card has a bulb in the light's color
    and two fill sliders: **Brightness** (amber) and **Warmth** (on a warm-to-cool track, which also tints the
    bulb, the card and the house's lamp). Each air conditioner card shows the unit, with air flowing while it
    runs and a ring dial for the target temperature. Any other device shows what it measures, and a slider for the
    main thing you can set. The music sync card has a speaker and a play/stop button
    on a soft violet glow that breathes while sync runs. **Open ›** goes to the device's page.
  - **Add device** finds new devices on your network and walks you through adding one.
- **Color swatches** look the same everywhere: a soft rounded tile holding a round swatch; the picked one gets a
  ring and a glow in its own color.
- **Fill sliders** (Home, Light, Music sync, a device's other options and the quick panel): the whole rounded pill is
  the slider. Drag or click anywhere on it, or use the arrow keys.
- **Light:** the light's name and connection under the title, and the power switch on the right. With several lights,
  there's a tab for each, with **Rename** beside them.
  - **Preview:** a realistic bulb that glows in the light's color, brighter and wider the higher the brightness.
    Click it to turn the light on or off. It's as tall as the controls beside it.
  - **Controls**, in one card lit by the light's color: **White** and **Color** tiles, a thick brightness slider
    that fills in the light's color, then either warmth (a warm-to-cool track) with five presets (Candle, Warm,
    Neutral, Daylight, Cool), or 12 color swatches and a **Custom** rainbow swatch that opens a color picker.
  - **Scenes:** illustrated cards (Bright, Reading, Relax, Night, Movie, Party), each a small room lit the way the
    scene lights it. The one the light currently matches is outlined.
  - **More options:** anything else the light can do, such as WiZ's own scenes and WLED's effects. Changing the
    brightness leaves them running.

  Changes made elsewhere, such as in the Smart Life phone app, show up straight away: the light reports them.
- **Music sync:** the light reacts to whatever the PC plays. **Start** (a violet button) / **Stop** is beside the title.
  - **Stage:** one glowing orb in the style's color, breathing while sync runs, with play/stop in the middle,
    what it's listening to, and a dot showing the light's color at that moment.
  - **Options:** sensitivity, update speed (10 to 25 a second), what to listen to (system audio or any input,
    such as Stereo Mix) and the Pulse color (picking one switches to Pulse).
  - **Style**, as four illustrated cards:
    - **Pulse:** one color breathing with the volume.
    - **Spectrum:** bass shows red, mids green, treble blue.
    - **Beat:** a new color and a flash on every beat.
    - **Party:** colors spin with the energy.
  - **Light:** which one follows the music, when you have several that can.
  - It only works over the home network. **Stop** puts the light back how it was; changing the light on the
    Light page also stops it.
- **Climate:** one tab per air conditioner, with **Rename** beside the tabs.
  - **Temperature:** a big ring dial (16 to 30 °C) with the target and − / + in the middle; drag the ring or use
    the arrow keys. The room temperature and the power switch are underneath.
  - **Mode:** a card per mode (Auto, Cool, Dry, Fan, Heat), each with its own colors and a short description.
  - **Fan and airflow:** three panels, each a picture with its own arc slider:
    - **Fan speed:** a round fan inside a 270° ring (Low at the bottom left, round the top, to High). The rotor
      spins faster, and rings of air circle it, more and faster, at each step. It stands still while the unit is off.
    - **Up and down:** the unit seen from the side on its wall, with the louver flap and the air beam, from
      straight ahead to straight down.
    - **Left and right:** the unit seen from the front, from far left to far right.

    Drag a handle or click a position. **Auto** lets the unit choose; **Swing** sweeps the whole range, and turning
    it off goes back to the last direction you picked. The text under each title says what's set ("Fixed: halfway
    down", "Swinging", "Automatic: the unit chooses").
  - **More options:** Windows Settings-style cards with a switch each: Turbo, Quiet, Sleep, Display light, Health
    (ionizer) and X-Fan. Point at or tap the ⓘ to see what an option does. Turbo and Quiet switch each other
    off, and Turbo only works in Cool and Heat.

  Changes show at once and are confirmed by reading the unit back; the page refreshes every 20 seconds, so
  changes from the remote show up too. Units with other modes, speeds or temperatures show theirs instead.
- **Other devices:** a tab per device that's neither a light nor an air conditioner, with a switch, slider, list or
  reading for each thing it can do.
- **Settings:**
  - **Devices:** a row per device with its address and whether it's connected. Open a row to rename or remove the
    device, and for a Tuya light's ID, IP and local key. **Reconnect** in its row is for a light you've paired again,
    which gives it a new ID and key.
    **Check connections** tests each way of reaching your devices and fixes their IP addresses if they moved.
    **Add device** opens the same guide as on Home.
  - **Connection:** you choose how the app reaches Tuya lights: **Home network only** (the default), **Automatic**
    (home network first, Tuya Cloud when that fails) or **Tuya Cloud only**. Below it are the Tuya details, with
    **Save and get local key**.
  - **App:** theme, "Keep running next to the clock" and "Start with Windows".
  - **Updates:** check for a new version, and whether to look every day.
  - **About:** the version, and a button to open the settings folder.
- **Notification area icon:** a small house in two grays. Double-click it to open the app, or click once for the
  **quick panel** just above the taskbar. It has a tab per device and one for music sync, each with a picture of the
  device lit by its state, its name and status, and a big power button. Below it, on a soft wash of the device's color:
  - **Light:** brightness and warmth sliders, 8 colors and 6 scenes.
  - **Air conditioners:** the target temperature with big − and +, the fan slider with **Auto**, mode tiles in
    their own colors, and Turbo, Quiet, Sleep, Swing up/down, Swing left/right and Display.
  - **Music sync:** sensitivity, the four styles, update speed, the Pulse color and what to listen to. The
    speaker glows while sync runs.

  The footer says whether every device is connected and has buttons to open the app or Settings. The panel
  closes when you click anywhere else. Right-click the icon for a menu: the light's on/off and scenes, music sync, a
  menu per device (on/off, "Cool to 24 °C" for air conditioners, More settings) and Quit. With several lights, each has
  its own menu too.
- Only one copy runs at a time; opening it again brings the window forward.

Uninstall from **Settings > Apps > Installed apps > Home Control**. Your settings are kept.

## Updates

Once a day, Home Control asks GitHub which release is the newest. When there's a newer one, a notice appears on Home, in
Settings and on the notification-area icon's menu. **Update now** downloads it, checks it against the release's published
checksum, installs it and opens the app again; your settings and devices stay as they are. Nothing is installed without
that click.

- The download is deleted after installing, and also when it's canceled or fails.
- Nothing about you or your devices is sent. Turn the daily check off in Settings > Updates.
- The portable copy can't replace itself, so it links to the download instead.

## How it connects

- **Home network (fast, works without internet):** one encrypted connection kept open to the light
  (TCP 6668, Tuya protocol 3.5: AES-GCM with a per-session key). Commands take about 0.15 s.
  If the router gives the light a different IP, **Check connections** finds it and updates the setting.
- **Tuya Cloud (optional):** works from anywhere with internet, slower (about 0.5 to 1 s). It needs an active "IoT
  Core" subscription in your Tuya project; the free trial has to be renewed from time to time.

**Home network only** is the default, and never uses the cloud to control the light. Tuya is contacted only when you
ask for a light's local key. "Automatic" tries the home network first and falls back to the cloud, retrying the
home network after a minute. Settings from before 2.5.1 keep the connection they had.

### Air conditioners

Gree units are controlled over the home network only (UDP port 7000, the protocol the Gree+ and EWPE Smart apps use
locally), so no account is needed. Each unit is paired once and gives back its own key, which is saved in the settings
file. Newer Wi-Fi modules use AES-GCM; older ones use AES-ECB, and the app handles both. Replies take about 0.1 s.
If a unit is paired again from the phone app it gets a new key; the app notices and pairs again. Many other AC brands
use Gree's Wi-Fi module and may work too.

### If a device can't be reached

Some Tuya and Gree Wi-Fi modules don't answer ARP lookups, so Windows can't find them even though the phone app
can. A permanent ARP entry fixes this (once, in an admin PowerShell; use your network adapter's name and the
device's IP and MAC address, which your router lists):

```
netsh interface ipv4 add neighbors "Ethernet" 192.168.1.50 aa-bb-cc-dd-ee-ff
```

To undo it: `netsh interface ipv4 delete neighbors "Ethernet" 192.168.1.50`. If the router later gives the device a
new address, the entry needs the new IP too, so it's best to reserve the device's address in the router (DHCP
reservation).

## Building

Needs Windows 10 or 11 (x64) and the .NET 10 SDK; Visual Studio isn't needed. `build.ps1` uses `dotnet` from
the PATH, or a per-user SDK in `%LOCALAPPDATA%\Microsoft\dotnet-sdk` if there is one.

```
native\build.ps1         # release build -> %LOCALAPPDATA%\Temp\HomeControlBuild\publish
installer\package.ps1    # that, plus the installer, the portable zip and their checksums -> out\
```

The installer is made with [Inno Setup](https://jrsoftware.org/isinfo.php) 6.6 or later.

Build output goes to `%LOCALAPPDATA%\Temp\HomeControlBuild` because this folder's path is too long for
some build tools. For a design check without showing a window, run `HomeControl.exe --screenshots <folder>`;
it renders every page in light and dark themes off-screen. Add `--demo` to render the demo devices instead of
your own (that's how `docs/screenshots` is made). `--self-test <file.json>` checks the connection, tray, air
conditioners and audio capture, then exits.

The installer (`installer/HomeControl.iss`) takes over a copy that versions up to 2.8 installed with a script. It asks a
running copy to quit first (`HomeControl.exe --quit`), so music sync stops and the light is put back.

## Files

- `native/`: the app.
  - `Core/`: settings, protocols and the device engine, with no UI code. `Devices/` holds the engine: each brand is a
    driver that finds, pairs, reads and changes its devices, and describes them as a list of features. Tuya:
    `TuyaLight.cs`, `TuyaLink.cs`, `TuyaProtocol.cs`, `TuyaCloud.cs`. Gree: `Gree.cs`. WiZ: `Wiz.cs`. `Demo.cs`: the simulated devices
    for `--demo`.
  - `Music/`: WASAPI audio capture (NAudio), FFT analysis and beat detection, and the streaming engine.
  - `Pages/`: the Light, Music sync, Air conditioners and Settings pages (XAML). `AirflowIcons.cs` holds the
    airflow arrows, drawn by a small script as filled shapes so they take the button's text color.
  - `MainWindow`, `App`, `MusicSync.cs` (which light follows the music) and `Shell/` (tray icon, startup, uninstall).
  - Libraries: Windows App SDK 1.8, CommunityToolkit SettingsControls (Windows Settings-style cards),
    H.NotifyIcon (tray icon), NAudio.Wasapi (audio capture).
- `art/`: how the icon and pictures were made with Gemini, and the script that prepares them for the app.
- `installer/`: the Inno Setup script, its pictures (`installer/art/render.ps1` makes them from `art/icon.png`) and `package.ps1`.
- `tests/`: tests for the engine, settings and protocols. `dotnet test tests` runs them, with no devices needed.
- `probe/`: a small console program that tests the protocol code against the light. `Probe.exe find` lists
  what the Add device guide would find, and `Probe.exe gree` finds and pairs the air conditioners, reads them and blinks
  the first one's display light.
- Settings: `%APPDATA%\Home Control\config.json`. It holds your devices' keys and the Tuya Cloud secret, so keep
  it private.
- The earlier Python versions (a PySide6 app and a browser panel) were removed after 2.4.1; they're in the git
  history up to commit `b5eabaf`.

## First-time setup

Click **Add device** and pick the brand. The app looks for its devices on your home network, connects to the one you
pick, and asks what to call it.

**Gree air conditioners** need nothing else.

**WiZ** lights and plugs need nothing either, as long as **Allow local communication** is on in the WiZ app's settings
(it is by default).

**WLED** lights need nothing. If a search doesn't find yours, click **Enter its details yourself** and give the address
of its WLED page.

**Tuya lights** need a *local key*, which only Tuya can give out. The guide gets it for you with a free Tuya developer
account, or you can paste it if you have it. To set up the account, once:

1. Make a free account at iot.tuya.com and create a Cloud project (Smart Home). Pick the data center your Smart Life
   account lives in; it isn't always the nearest one (accounts in Bangladesh, for example, are in Central Europe).
2. In that project, go to Devices → Link App Account, and scan the QR code with the Smart Life app (Me → scan icon).
   Then click OK in the "Link App Account" dialog on the website.
3. Copy the project's Access ID and Access Secret into the guide.

Tuya is contacted that once. After that the app talks to the light directly. If you pair the light again in the Smart
Life app, it gets a new ID and key: choose **Reconnect** in its row in Settings, or just use **Add device**, which
recognizes it.

## Tested with

WiZ and WLED have only been tested against simulated devices so far. With real ones:

- A Tuya "Smart Light RGBCW" bulb (protocol 3.5).
- Gree air conditioners with Wi-Fi module firmware V3.4.M (AES-GCM).

## License

[MIT](LICENSE). The Tuya local protocol code is ported from TinyTuya (also MIT); see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for it and the libraries the app ships with.

## Contributing

Fixes, ideas and support for more devices are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md). To ask for a device,
open an issue with the **Support my device** form.
