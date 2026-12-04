# Privacy

Last updated: 4 December 2026.

This document describes the current Cloudfluent One application maintained by GID & Contributors. Cloudfluent One is an unofficial interface for the separately installed Cloudflare WARP service. Cloudflare, Windows, your browser, and any organization managing your device have their own data-handling practices.

## Information received by the maintainers

Cloudfluent One does not include project-operated analytics, advertising, or automatic crash-report uploads. The project does not operate an account server or a backend that receives your WARP profile, DNS query records, or diagnostic reports through normal app use.

Information you choose to submit through GitHub issues or pull requests is received by GitHub and can be read by the project's maintainers. Public submissions are visible to others. Do not include license keys, enrollment tokens, or unreviewed diagnostic logs in public posts.

## Information used on your device

The app reads information needed to display its pages and carry out your actions:

| Information | How it is used |
| --- | --- |
| Theme, close-to-tray and disconnect-on-quit preferences, window size, position, and maximized state | Saved through Windows app settings to restore your preferences. Windows manages startup permissions separately. |
| WARP status, settings, registration, account devices, and license information | Read through the installed Cloudflare tools for connection controls and profile management. Sensitive values you enter are passed to those tools for the requested action. |
| Network names, addresses, gateways, DNS servers, tunnel details, and connection metrics | Used for connectivity information and diagnostics. |
| CPU, memory, battery, disk, and running-process resource usage | Read from Windows for device diagnostics. This can include process names. |
| DNS query records | Read only when you start a DNS logging session, as described below. |

Live readings and profile information are held in app memory for display. Cloudfluent One does not create its own persistent account or DNS-query database. Cloudflare's service independently stores its registration, configuration, and logs.

The portable ZIP uses a separate per-user Windows app-data store (`GID/CloudfluentOne`), including local registry-backed preferences. Its settings are not stored beside the executable or copied into exported ZIPs. The portable startup toggle is unavailable; you can manage a startup shortcut yourself through Windows.

## Network connections and external services

- **WARP and account actions:** The installed Cloudflare tools and service handle registration, authentication, DNS resolution, and tunneling. Their network activity depends on your selected mode and any organization policy. See Cloudflare's [Application Privacy Policy](https://www.cloudflare.com/application/privacypolicy/) and [Privacy Policy](https://www.cloudflare.com/privacypolicy/).
- **WARP maintenance:** Selecting Check for updates contacts Cloudflare's official download service. Installation or updating downloads the selected installer from Cloudflare. Windows handles installer execution and certificate checks. Destinations can receive the request's IP address and normal network metadata.
- **App update checks:** The app requests the latest stable release from the CloudfluentOne/CloudfluentOne repository through GitHub's public API. Checks run when Home opens, at most once every six hours per app session, or when you select Check for updates in Settings. GitHub receives your IP address, a Cloudfluent One user-agent, and normal request metadata. The request uses no GitHub account credentials and does not include your profile, license key, diagnostic report, or DNS log.
- **Network sign-in:** The captive portal action opens Microsoft's HTTP connectivity redirect in your browser and may temporarily disconnect WARP. Your browser and the network's sign-in provider handle the resulting pages.
- **Diagnostic tools:** Tools such as speed comparisons can generate test traffic through Cloudflare's installed software. Full diagnostic collection uses the installed `warp-diag` tool.
- **External links:** Help, release notes, dependencies, and feedback links open websites in your browser. Some development-build links are placeholders. Those websites and your browser apply their own privacy settings and policies.

## Optional DNS query logging

Selecting Start in DNS diagnostics enables Cloudflare's DNS logging and starts the app's listener. Queried domains can reveal browsing or application activity. The displayed list is limited to 200 recent records; the listener also uses a bounded in-memory buffer.

The app attempts to stop logging after ten minutes, when you leave the DNS diagnostics page, when its window is hidden, or when you exit. If the service cannot disable logging, the app reports the failure; Cloudflare's logging setting can remain enabled.

Stop does not clear the rows already shown. Clear removes the app's displayed records. Starting a new session also clears those rows. Neither action deletes Cloudflare's own DNS log files. A crash or forced exit can leave Cloudflare's logging setting enabled even though the app's listener process has stopped.

## Reports, clipboard, and notifications

**Diagnostic reports:** Copy report creates a reduced summary that excludes account details, process names, IP addresses, routes, and network names. Saving a report lets you choose whether to include network names, addresses, and endpoint details. The app does not add license keys, authentication tokens, or live DNS-query rows to these summaries. Full diagnostic ZIPs generated by Cloudflare are different: they can contain logs, settings, and network identifiers. Review them before sharing. Cloudfluent One saves reports to the location you choose and does not automatically upload them to the maintainers.

**Clipboard:** Copy actions place the selected report, error code, or license key on the Windows clipboard. The app does not automatically clear it. Windows clipboard history and synchronization can retain or sync copied content according to your settings. See Microsoft's [clipboard guidance](https://support.microsoft.com/en-us/windows/apps/using-the-clipboard).

**Notifications and local diagnostics:** Connection status and error information can appear in Windows notifications according to your settings. The app also writes diagnostic warnings through local .NET tracing, which debugging tools or Windows diagnostics may capture. Cloudfluent One does not upload those warnings to a project backend. Windows' own reporting and retention settings apply separately.

## Retention and your choices

- Live app readings and displayed DNS records are not restored after restarting the app. Saved preferences persist through Windows app settings.
- Delete exported reports and diagnostic ZIPs from the folders where you saved them when you no longer need them.
- Installer downloads use the app's temporary folder. The app attempts to remove them afterward, but files can remain if cleanup fails.
- Manage clipboard history, synchronization, notifications, and app-data cleanup through Windows settings.
- Manage Cloudflare's registration, account data, configuration, and log files separately. Closing or uninstalling Cloudfluent One does not remove the WARP service, its account registration, or reports saved outside the app.

Cloudfluent One does not provide a guarantee of anonymity or control the retention practices of Cloudflare, Windows, your browser, or your organization.

## Questions and changes

For general privacy questions, open an [issue](https://github.com/CloudfluentOne/CloudfluentOne/issues/new) without including sensitive information. GitHub handles repository activity under its [Privacy Statement](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement).

This document will be updated when the application's data handling changes. Check the version accompanying the build you use.
