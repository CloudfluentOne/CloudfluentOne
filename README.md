<p align="center">
  <img src="CloudflareOne.Fluent/Assets/AppMark.png" alt="Cloudfluent One icon" width="112" height="112">
</p>

<div align="center">
  <h1 align="center">
    <br>
    Cloudfluent One
    <br>
  </h1>
</div>

<div align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-GPLv3-blue?style=flat-square" alt="License: GPL v3"></a>
  <a href="https://www.microsoft.com/windows/windows-11"><img src="https://custom-icon-badges.demolab.com/badge/Windows%2011-0078D6?style=flat-square&amp;logo=windows11&amp;logoColor=white" alt="Windows 11"></a>
</div>

<div align="center">
  <a href="https://github.com/CloudfluentOne/CloudfluentOne/stargazers"><img src="https://img.shields.io/github/stars/CloudfluentOne/CloudfluentOne?style=flat-square&amp;logo=github" alt="GitHub stars"></a>
  <a href="https://github.com/CloudfluentOne/CloudfluentOne/releases"><img src="https://img.shields.io/badge/Status-In%20development-blue?style=flat-square" alt="Status: In development"></a>
</div>

<p align="center">GDon't forget to give a star 🌟 to get notified about updates!</p>

Cloudfluent One is a native WinUI 3 client for Cloudflare One on Windows, built with C# and published with Native AOT for a fast and lightweight experience.

## How Can I Download It?

> [!NOTE]
> Cloudfluent One is in early development. Packaged releases have not been published yet.
> Check the [Release Page](https://github.com/CloudfluentOne/CloudfluentOne/releases) for future downloads. When a release is available, expand **Assets** to find its packages. For now, follow [Building from source](#building-from-source).

Found a bug or have an idea? Open an [issue or feature request](https://github.com/CloudfluentOne/CloudfluentOne/issues/new).

## Features

- Quick tray controls for connecting, disconnecting, and changing modes. Single-click opens the flyout, double-click opens the app, and right-click opens the context menu.
- WARP, DNS-only, traffic-only, and local SOCKS5 proxy modes, with MASQUE/WireGuard selection and proxy-port settings.
- Pause WARP for 15 minutes or one hour, and open captive portal sign-in when detected. Timed reconnection requires the app to stay running.
- Manage split-tunnel destinations, local DNS fallback domains, and trusted Wi-Fi networks.
- View connection metrics, history graphs, DNS statistics, opt-in DNS query logs, and diagnostic reports.
- Personal registration, WARP+ license management, account devices, and organization network controls where permitted by policy.
- Windows notifications, light and dark themes, optional startup, and close-to-tray behavior.
- Install, update, or uninstall the official WARP client through its maintenance settings.
- Optional disconnect-on-quit behavior. Closing to the tray keeps WARP running; fully quitting disconnects only when this setting is enabled.
- Check GitHub for stable Cloudfluent One updates from Settings, with automatic checks when Home opens at most once every six hours per session.

## Requirements

- Windows 10 version 1809 or later. Windows 11 is recommended
- The official Cloudflare WARP client, including its service and command-line tools, installed separately.
- Administrator permission for WARP installation, updates, removal, and service restarts.

## UI Overview

Home, Connectivity, Diagnostics, and Settings, shown in dark mode on the left and light mode on the right.

![Cloudfluent One UI overview: Home, Connectivity, Diagnostics, and Settings in dark and light mode](.github/assets/ui-overview.png)

## Third-party repositories and libraries used in this project

Main compatibility and implementation references:

- [**Cloudflare One Client / WARP**](https://developers.cloudflare.com/cloudflare-one/troubleshooting/warp-client/) by Cloudflare. Its observable workflows were used as compatibility references. No Cloudflare client source code or executables are included in this repository.
- **Cloudflare's installed `warp-cli` and `warp-diag` tools** provide connection management and diagnostics. These remain external components supplied by Cloudflare.

Main frameworks and libraries:

- [**Windows UI Library (WinUI 3)**](https://github.com/microsoft/microsoft-ui-xaml) and [**Windows App SDK**](https://github.com/microsoft/WindowsAppSDK) by Microsoft. Their source repositories use the [**WinUI MIT License**](https://github.com/microsoft/microsoft-ui-xaml/blob/main/LICENSE) and [**Windows App SDK MIT License**](https://github.com/microsoft/WindowsAppSDK/blob/main/LICENSE).
- [**Windows Community Toolkit**](https://github.com/CommunityToolkit/Windows), including its settings controls, by Microsoft and the .NET Foundation under the [**MIT License**](https://github.com/CommunityToolkit/Windows/blob/main/License.md).
- [**.NET Community Toolkit**](https://github.com/CommunityToolkit/dotnet), including CommunityToolkit.Mvvm, by Microsoft and the .NET Foundation under the [**MIT License**](https://github.com/CommunityToolkit/dotnet/blob/main/License.md).
- [**H.NotifyIcon**](https://github.com/HavenDV/H.NotifyIcon) by HavenDV under the [**MIT License**](https://github.com/HavenDV/H.NotifyIcon/blob/master/LICENSE.md).
- [**.NET**](https://github.com/dotnet/runtime) by Microsoft and the .NET Foundation under the [**MIT License**](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT).
- [**WinApp CLI and WinUI Analyzer**](https://github.com/microsoft/winappCli) by Microsoft under the [**MIT License**](https://github.com/microsoft/winappCli/blob/main/LICENSE).

Third-party packages and SDK components retain their own licenses. See the application's [third-party notices](CloudflareOne.Fluent/Assets/ThirdPartyNotices.txt) for additional information.

**Disclaimer:** Cloudfluent One is an unofficial, fully open-source app. It is not affiliated with, endorsed by, or associated with [**Cloudflare**](https://www.cloudflare.com/). Cloudflare and related product names belong to their respective owners. Any contributions are welcomed!

## Privacy

See [PRIVACY.md](PRIVACY.md) for information about local settings, network requests, DNS logging, diagnostic reports, and your choices.

## License & Copyright

Copyright © 2026 GID &amp; Contributors. Under GNU GPL v3.0 License. All rights reserved.

Cloudfluent One is free software licensed under the **GNU General Public License v3.0** (`GPL-3.0-only`). See [LICENSE](LICENSE) for the full text.

[![GNU GPL v3.0](https://img.shields.io/badge/GNU%20GPL-v3.0-blue?style=for-the-badge)](LICENSE)
