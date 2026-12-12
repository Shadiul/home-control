# Third-party notices

Home Control includes code ported from, or ships with, the projects below. Each is used under its own licence.

## TinyTuya (MIT)

The Tuya local protocol 3.5 code (`native/Core/TuyaProtocol.cs`, the session key negotiation in
`native/Core/TuyaLink.cs`) is ported from [TinyTuya](https://github.com/jasonacox/tinytuya).

```
MIT License

Copyright (c) 2024 Jason Cox

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Artwork

The app icon and the pictures in `native/Assets/Art` were generated with Google Gemini for this project, then cut out and
resized. `art/README.md` has the prompts.

## References

No code from these is included, but the protocols were checked against them:

- [pywizlight](https://github.com/sbidy/pywizlight) (MIT, Copyright (c) 2020 Stephan Traub), for WiZ messages and scene
  numbers.
- The [WLED documentation](https://kno.wled.ge/), for WLED's JSON API and realtime packets.

## Libraries (NuGet packages, included in release builds)

| Library | Licence | Copyright |
| --- | --- | --- |
| [NAudio](https://github.com/naudio/NAudio) (NAudio.Wasapi) | MIT | Copyright 2008-2026 Mark Heath |
| [H.NotifyIcon](https://github.com/HavenDV/H.NotifyIcon) (H.NotifyIcon.WinUI) | MIT | Copyright (c) 2020 havendv |
| [Windows Community Toolkit](https://github.com/CommunityToolkit/Windows) (SettingsControls) | MIT | Copyright © .NET Foundation and Contributors |
| [Windows App SDK](https://github.com/microsoft/WindowsAppSDK) and .NET | Microsoft's licences for each | Copyright © Microsoft Corporation |

The full MIT licence text above applies to each MIT library, with its own copyright line.
