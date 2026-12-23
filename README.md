# CS2 Server Selector

Choose which Steam relay sites Counter-Strike 2 can use on Windows. Run a single EXE, pick a preset or build your own list, then turn the filter on with one switch.

**[Download V1.2](https://github.com/eetusnek/cs2-server-selector/releases/tag/V1.2)** · [Screenshots](#screenshots) · [Start here](#start-here) · [App updates](#app-updates) · [Build and test](#build-and-test) · [Contributors](#contributors)

- **Pick a route filter.** Search 46 relay sites across seven regions, or start with Skip Baltic, Western Europe or Europe only.
- **Review changes.** See which cities and IP addresses the filter affects before confirming. You can edit an active filter without turning it off first.
- **Undo the blocks.** Switch the filter off to remove the rules the app added to Windows Firewall for CS2.
- **Manage versions.** Use **App updates** in the top right to check for a new release or restore the previous one.

Steam can still route traffic through another relay to the same game server. Filtering cannot guarantee a particular match region, language or player nationality.

## Screenshots

These examples use simulated game and firewall data. Click any screenshot for a larger view.

**1. Pick a preset.** Skip Baltic marks Helsinki, both Stockholm sites and Warsaw for blocking. The switch is still off.

![CS2 Server Selector showing the Skip Baltic preset before activation](docs/selector.png)

| 2. [Customize the selection](docs/custom.png) | 3. [Review the changes](docs/review.png) |
| --- | --- |
| ![Allow Helsinki again and mark Amsterdam and Frankfurt for blocking](docs/custom.png) | ![Confirmation showing the sites to allow, block and keep blocked](docs/review.png) |
| Helsinki will be allowed again. Amsterdam and Frankfurt will be blocked. | Check the affected sites and game path before confirming. |

[Active filter](docs/active.png) · [Compact window](docs/compact.png) · [Example update notice](docs/update.png)

### Reading the list

**A red X means block. A green check means allow.** Read the label next to the symbol to tell an active rule from a proposed change.

| Filter state | Red X | Green check |
| --- | --- | --- |
| Off, preview only | Will block | Allowed |
| On | Blocked | Allowed |
| On, edited sites awaiting confirmation | Will block | Will allow |

**Allowed** means the selector leaves that route open. Filtering may increase latency or queue time, or leave no suitable routes for matchmaking. [Steam Datagram Relay overview](https://partner.steamgames.com/doc/features/multiplayer/steamdatagramrelay)

## Start here

1. Close CS2. This version recognizes the rules created by CS2 Server Selector 1.0.0. If you have a separate filter from another tool, use that tool to disable it first.
2. Run `CS2ServerSelector.exe` on 64-bit Windows 10 or 11 with .NET Framework 4.8 and Windows Firewall enabled. The app requests administrator access at launch. This build is unsigned.
3. Check the game path in the lower left. The selector searches Steam libraries. Click the path control to choose a local `cs2.exe` manually.
4. Choose a preset or click individual sites to switch between blocking and allowing them. Use **To block** to review proposed blocks. Hover over a site to inspect the UDP port ranges and IP addresses. Resize or maximize the window to see more of the list.
5. Click the **power switch** next to **Filter off**. Review the sites and game path, then click **Confirm**. Launch the game after the status changes to **Filter on**.

**Closing the selector leaves the rules in effect.** To remove them, close CS2, reopen the selector, click the same power switch and confirm removal. Do this before deleting the executable. Removal also works after the game is uninstalled.

## Editing an active filter

You can change an active selection while CS2 is running. The app warns before applying those edits because a route change can disconnect you. Wait until your match ends. Close CS2 before using the power switch to start or stop filtering.

Leave the switch on while you edit. Use **Blocked** to review the active blocks. Click an allowed site to mark it **Will block**, or a blocked site to mark it **Will allow**. The current rules stay in effect until you click **Apply changes** and confirm. This button appears only when the filter is active and edits are pending. **Revert** discards your edits and restores the active selection. Turning the switch off removes the selector's rules, even if you have pending edits.

## Presets

| Preset | What the selector blocks | Sites blocked¹ |
| --- | --- | ---: |
| Skip Baltic | Helsinki, Stockholm–Bromma, Stockholm–Kista and Warsaw | 4 |
| Western Europe | All sites except Amsterdam, Frankfurt, London, Madrid and Paris | 39 |
| Europe only | All sites outside Europe | 33 |
| Custom | Sites marked with a red X, including those hidden by search or region filters | 1–45 |

¹ Counts refer to the bundled snapshot. Leave at least one site available. Group controls change only the sites shown under that heading. Editing a preset switches to **Custom**.

## Relay coverage

The [Valve CS2 configuration](https://api.steampowered.com/ISteamApps/GetSDRConfig/v1/?appid=730) bundled at revision `1797464577` lists 54 sites. The selector exposes all 46 sites with published relay addresses, covering 222 IPv4 endpoints in seven regions. Help lists the other eight sites for reference. An individual game server behind a relay is outside the scope of this tool.

**Update list** fetches Valve’s configuration over HTTPS for the current session. A failed download leaves the existing catalog intact. Updating the list alone never rewrites rules. If the rules differ from the loaded list, refresh and review the selection before reapplying, or turn the switch off.

| Shortcut | Action |
| --- | --- |
| Ctrl+F | Focus search |
| Esc | Cancel the dialog or reset search, region and block list filters |
| F1 | Show help and the list of sites without addresses |
| F5 | Fetch the latest relay list |

## App updates

**Coming from V1.1?** Click the new version notice in V1.1, or open [the V1.2 release](https://github.com/eetusnek/cs2-server-selector/releases/tag/V1.2). Download `CS2ServerSelector.exe`, close the old app and open the new EXE. In-app installation starts with V1.2.

The app checks [GitHub releases](https://github.com/eetusnek/cs2-server-selector/releases) once in the background after the window opens. It checks up to 50 entries for stable Windows builds. You can keep using the selector offline.

1. Click **App updates** in the top right. A white **(!)** button shows the version number when an update is available. Use **Check now** to check again. **Update list** and F5 refresh Valve relay addresses separately.
2. Choose **Update to…** or **Restore…** and review the confirmation. Restore downloads the closest earlier stable version on GitHub. It needs a connection, and older releases may lack fixes or features.
3. After confirmation the app downloads the EXE from GitHub over HTTPS, verifies its size, SHA-256 digest, product and version, and keeps the original beside it as a `.bak` file. Close the app and reopen the same EXE to use the selected version. Existing firewall rules stay in place.

| [Update available](docs/versions.png) | [Restore V1.1](docs/restore.png) |
| --- | --- |
| ![Example showing a hypothetical V1.3](docs/versions.png) | ![Current V1.2 with the option to restore V1.1](docs/restore.png) |

V1.3 is an example. Use a writable local NTFS folder for in-place updates. If the folder does not support replacement, use the GitHub release page. The checksum verifies the download against GitHub's published digest. This build has no publisher signature. Only run releases you trust.

## What changes on your PC

- The app uses the [Windows Firewall rule API](https://learn.microsoft.com/en-us/windows/win32/api/netfw/nn-netfw-inetfwrule) to add outbound UDP block rules for the chosen `cs2.exe` path. Rules apply across network profiles. Each rule covers addresses with the same Valve-supplied UDP range at one site.
- The selector manages its own versioned rules in the **CS2 Server Selector** group. It stages and verifies changes and attempts to restore the previous set on failure. If Windows reports a policy restriction, the selector does not change that policy.
- The selector reads the active selection from Windows Firewall at startup. Draft selections, manual paths without active rules and downloaded catalogs last for the current session.
- The GitHub check identifies the app and version and requires no account. A confirmed version change requests the EXE for that release. The optional relay refresh sends Valve the game ID 730. These requests omit game paths, firewall rules and selections. The selector uses no installer, background service or Steam sign-in and does not change game files or inject code into CS2.

### Recovery

If a filter is still present, first use the switch to remove it. If the app is unavailable, open **Windows Defender Firewall with Advanced Security** and inspect **Outbound Rules**. Locate the **CS2 Server Selector** group. Check the program path and the rule names beginning with `CS2 Server Selector - ` before removing only those entries. Leave unrelated rules and the firewall itself enabled.

## Build and test

Use PowerShell on x64 Windows with .NET Framework 4.8. The build calls the Framework C# compiler directly and requires no package restore. Run from the repository root.

```powershell
.\Build.ps1 -Test
```

The two distributable files are `build\CS2ServerSelector.exe` and `build\CS2ServerSelector.exe.sha256`. Only the EXE is needed to run the app. A new compilation may produce a different hash. Compare the hash of the downloaded file with the checksum for that exact build.

- `-Test` runs offline catalog validation, Steam discovery fixtures, simulated GitHub responses, EXE verification and replacement on temporary copies, WPF selection and confirmation checks, and firewall tests with detached rule objects and an in-memory policy.
- `-Inspect` adds a read-only check of the local game and firewall status.
- `-Screenshots` regenerates the UI examples with simulated state and a sample install path.
- `tools\Update-Catalog.ps1` refreshes the bundled JSON for maintainers. Review the diff, regional mappings, documentation and tests after a data change.

The optional GitHub workflow runs manually and retains an artifact for review. It does not create a release. See the [release checklist](docs/RELEASE.md) for packaging and live tests.

## Contributors

- [eetusnek](https://github.com/eetusnek) · Project owner
- [Jubezz14](https://github.com/jubezz14) · Contributor
- [OpenAI Codex](https://openai.com/codex/) · AI coding assistant

## Credits

Independent community project, unaffiliated with Valve. Counter-Strike 2 and Steam belong to Valve. Relay data comes from Valve’s public CS2 configuration. The small Dickbutt mascot in the upper-left corner is third-party artwork. No redistribution rights to that artwork are asserted here.
