# CS2 Server Selector V1.2 release checklist

## Changes in V1.2

- **App updates** checks GitHub in the background on startup. A white exclamation badge flags a newer stable build. **Check now** repeats the check.
- Users can update or restore the closest previous stable release after confirmation. A successful replacement leaves a backup and takes effect when the user reopens the app.
- V1.1 users download V1.2 once from GitHub. The V1.1 notification opens that release in a browser.

## Changes in V1.1

- The title bar and product version use the two-part release name, V1.1.
- A background check for a newer stable GitHub release can show a title bar button. Clicking it opens GitHub in the browser.
- The sidebar now starts with the filter switch and presets. The small title bar logo remains.

- The power switch is the only control for turning the filter on and off. Both actions require confirmation.
- A red X marks a block. A green check marks an allowed route. **Will block** and **Will allow** distinguish pending changes from active rules.
- **Apply changes** appears for pending edits to an active filter. **Revert** restores the active selection.
- The window supports resizing, maximizing and restoring. A small monochrome Dickbutt mascot appears in the upper-left corner.
- The interface and documentation are in English.

## Preparing the next version

1. Use a two-part tag such as `V1.3`. Set `Releases.Current` in `src/ReleaseFeed.cs` to that value and update the README download link, checklist, test fixtures and preview examples. Increment the four-part Windows versions in `src/Program.cs` and `src/app.manifest` together.
2. Build and verify the EXE from the release commit. Attach the EXE and matching checksum to a GitHub Release with the same tag. Mark it as the latest stable release when ready.
3. Check that the [public release feed](https://docs.github.com/en/rest/releases/releases#list-releases) includes one uploaded `CS2ServerSelector.exe` with a SHA-256 digest and matching file size. The app considers the highest eligible version among the first 50 entries. A commit, tag alone, draft or pre-release will not trigger a notice. Leave previous releases available for rollback.
4. On a disposable copy, test **Check now**, cancel an update, confirm an update, restart manually, and restore the previous version. Verify the backup and both files' hashes. Confirm the app does not open a downloaded EXE or change firewall settings during the update.

## Before sharing a build

- [ ] Confirm redistribution rights for the third-party mascot in the source, app icon, executable and screenshots. If the artwork changes, regenerate the examples with `-Screenshots`.
- [ ] Decide what license to offer for the code. No code license has been assigned by the build process.
- [ ] Check the Valve catalog revision, profile membership and address counts. Review any changes to `data/relays.json` before updating the snapshot.
- [ ] Run `.\Build.ps1 -Test -Screenshots` in a clean checkout on Windows x64. Use `.\Build.ps1 -Inspect` for a separate read-only check of local game detection and firewall status.
- [ ] Check that the title bar and product version say V1.2 and the Windows file version is 1.2.0.0. Open the [initial view](selector.png), [active filter](active.png), [custom selection](custom.png), [update example](versions.png), [restore option](restore.png) and [review dialog](review.png). Verify English labels, legibility, the small mascot and a sample game path without personal information.
- [ ] Complete the live checks below on a disposable Windows test system. The offline test suite uses an in-memory policy.
- [ ] Review the unsigned executable warning. If signing the final executable, generate its SHA-256 checksum **after** signing.
- [ ] Keep only the EXE, its checksum and the matching source archive as release assets. Exclude local paths, private files, build output and Git metadata from the source archive. Do not distribute `Tests.exe` or `IconTool.exe`.
- [ ] Extract the source archive into a new directory and run `.\Build.ps1 -Test`. Check the packaged EXE's checksum separately using the command below. Rebuilding can change the hash.

Run this in the directory containing the final EXE and checksum file.

```powershell
$expected = ((Get-Content -LiteralPath .\CS2ServerSelector.exe.sha256 -Raw).Trim() -split '\s+')[0]
$actual = (Get-FileHash -LiteralPath .\CS2ServerSelector.exe -Algorithm SHA256).Hash
if ($actual -ne $expected) { throw 'The packaged EXE does not match its checksum.' }
```

## Live checks on a test PC

1. Check that the firewall is enabled and record any existing rules in the CS2 Server Selector group. Use a clean test profile with no previous selector filters.
2. Launch the packaged EXE on its own. Check the UAC prompt, detected Steam library and manual file browser. Resize the window down to its minimum size, maximize it and restore it. Check the search field, site list, switch and confirmation controls at 100% and 150% display scaling.
3. With CS2 closed and the filter off, choose **Skip Baltic**. Verify that **To block** shows four sites with a red X and **Will block**. The other sites should show a green check and **Allowed**. Verify that **Apply changes** is hidden. Click the power switch, cancel the confirmation and verify that no rules were added.
4. Click the power switch again and confirm. Verify that **Blocked** shows the same four sites, now labeled **Blocked**, and the other sites remain **Allowed**. With the bundled list, check that all five outbound UDP rules apply only to the correct `cs2.exe`. Verify 29 IPv4 addresses and the two different UDP ranges in Stockholm–Kista.
5. Close and reopen the selector. Check that **Filter on** and the active blocks are restored. Click Helsinki and Amsterdam. Helsinki should now show a green check with **Will allow**, and Amsterdam a red X with **Will block**. Verify that the firewall rules are unchanged. Click **Revert** and check that both labels return to their active states.
6. Repeat those two edits, click **Apply changes** and cancel. Check that the pending labels remain and the firewall rules are unchanged. Apply again and confirm. Verify that Helsinki shows **Allowed**, Amsterdam shows **Blocked**, the previous rules are removed and **Apply changes** disappears.
7. Start CS2 and test connectivity outside a match. Verify that the switch asks you to close the game. With the filter active, edit a site, review the running-game warning and cancel. Check that the active rules are unchanged. Results depend on Steam routing.
8. Close CS2. Click the switch and cancel removal. Verify that the rules remain. Repeat and confirm removal. Verify that all selector rules are gone, unrelated rules remain and the game can connect.
9. Test a failed list refresh and verify that the existing catalog and rules remain intact. On a disposable test installation, verify that the switch can still remove previously created rules when the game is absent. Compare the final firewall settings with the baseline.
