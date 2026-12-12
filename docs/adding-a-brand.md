# Adding a brand

Home Control never needs to know which brand it's talking to. Each brand is a **driver**: one or two files that find
its devices and translate between its protocol and the app's. You don't write any screens.

**Start by copying [`tests/ExampleDriver.cs`](../tests/ExampleDriver.cs).** It's a complete driver for a made-up brand,
with the places to change marked `TODO`. It's built and tested with everything else, so it always matches the code.

## The parts

| You write | It's used for |
| --- | --- |
| `FindAsync` | The list in **Add device**. It only asks who's there: it must not pair with or change anything. |
| `AddAsync` | Adding the one the user picked: pair if the brand needs it, and return what to save. |
| `Connect` | Makes the link to a saved device. It must not touch the network yet. |
| `Features` (on the link) | What the device can do. The screens are made from this list. |
| `ReadAsync` | The device's current values. |
| `ApplyAsync` | Changing them. It only ever gets values that fit `Features`. |

Then add the driver to `Drivers.All` in `native/Core/Devices/IDeviceDriver.cs`.

## Features

| Type | Value | Control |
| --- | --- | --- |
| `ToggleFeature` | `bool` | switch |
| `RangeFeature` | `int` | slider |
| `ChoiceFeature` | the option's `Value`, a `string` | list or tiles |
| `ColourFeature` | `HueSat` | colour button |
| `SensorFeature` | `int` | reading |

Use the names in `Keys` (`Feature.cs`) wherever one fits. Those get the app's own controls: the bulb, the temperature
dial, the mode cards, scenes and music sync. Anything else gets the plain control from the table.

- Every feature needs a value in every state you return. If the device leaves one out, return the last one you knew.
- Brightness is 1 to 100, warmth 0 (warm) to 100 (cool), and temperatures are in °C.
- `OnlyInModes` and `TurnsOff` describe features that depend on each other.
- If the device says what it can do, save that in the record, so the screens know before the first read.

## When the user has to provide something

Set `Needs` on what you find (`"its access token"`), and list the fields in `Details`. The guide and Settings ask for
them. Mark keys and passwords `Secret`. `AddByHand` lets users add a device by its address when a search can't find it.

## Which driver to look at

| Yours is like | Look at |
| --- | --- |
| JSON messages over UDP, no key | `WizDriver.cs`, `Wiz.cs` |
| a web API on the device, announced with mDNS | `WledDriver.cs`, `Mdns.cs` |
| pairing that returns a key | `GreeDriver.cs`, `Gree.cs` |
| a connection that stays open, and a key from the user | `TuyaDriver.cs`, `TuyaLight.cs` |

## Testing

1. **Without the device:** write a pretend one, as [`tests/ExampleDriverTests.cs`](../tests/ExampleDriverTests.cs) does,
   and run `dotnet test tests`.
2. **With it:** `Probe.exe find` lists what every driver finds on your network. Then use **Add device** in the app.
3. **On every screen:** `HomeControl.exe --demo` finds pretend devices of every brand. Give yours one in `DemoDriver`
   (`Demo.cs`).

Keep `Unproven => true` until someone has used the driver with a real device. The app tells people that it's new.

Please also read the [safety rules](../CONTRIBUTING.md#safety-rules-for-device-code): people run this against things
they paid for.
