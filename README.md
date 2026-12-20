# Phoenix Drover

[![Build](https://github.com/TheRelaxingAE/phoenix-drover/actions/workflows/release.yml/badge.svg?branch=main)](https://github.com/TheRelaxingAE/phoenix-drover/actions/workflows/release.yml)

A small Windows installer for Direct mode in Discord Phoenix.

## Install

1. Download **PhoenixDrover.exe** from [Releases](https://github.com/TheRelaxingAE/phoenix-drover/releases/latest).
2. Quit Discord from the system tray.
3. Run the installer and click **Enable Direct Mode**.
4. Open Discord normally.

Phoenix must be enabled in Discord. The classic Electron client is not supported by this installer. Windows 10/11, x64.

No proxy setup or startup helper. Close the installer when you're done.

## Verify a download

Releases are built by the public [GitHub Actions workflow](https://github.com/TheRelaxingAE/phoenix-drover/actions/workflows/release.yml). Download `SHA256SUMS.txt` alongside the EXE and compare it with:

```powershell
Get-FileHash .\PhoenixDrover.exe -Algorithm SHA256
```

Starting with v1.2.2, you can also use the GitHub CLI to verify that the EXE came from this repository's release workflow:

```powershell
gh attestation verify .\PhoenixDrover.exe --repo TheRelaxingAE/phoenix-drover --signer-workflow TheRelaxingAE/phoenix-drover/.github/workflows/release.yml
```

GitHub attestations verify build provenance. Windows uses a separate Authenticode signature for publisher verification, and this installer is unsigned.

## Upgrade from v1.2.0 or v1.2.1

Quit Discord and open the new installer. Click **Disable Direct Mode** to restore your original files, then click **Enable Direct Mode** to install the new release. If you changed any installed files, save your changes and use the original installer or restore your backup manually.

## Status

- **Not installed** — no managed installation or matching files were detected.
- **Older release installed** — the installer recognizes the files from v1.2.0 or v1.2.1 and can restore the original backup.
- **Files changed** — the backup exists, but the files are missing or unrecognized.
- **Installed** — the files are in place; open or restart Phoenix.
- **Loaded in Discord** — Phoenix has loaded the local DLL. Test a call to confirm voice works on your network.

Use **Change** to select another installation. To uninstall, quit Discord and click **Disable Direct Mode**. Existing files are backed up and restored on removal. If you edit the installed files, the installer keeps the backup and asks you to restore it manually.

Reinstall Direct mode after reinstalling Discord. A future Discord update may require installing it again. This was tested with Phoenix 2.0.101321 on one network; compatibility varies.

## Why a Phoenix build?

The original Drover uses an app-local `version.dll` and intercepts the first voice packet through `WSASendTo`. Phoenix changes both the DLL loading path and the socket calls used by its voice transport.

**DLL loading.** A DLL beside an executable only works if the application's loader searches that directory for it. The [upstream Phoenix carrier analysis](https://github.com/menleev/Drover-Rust/blob/fc9e0284e930086fb8773e8b6f1e7973f2f87870/crates/drover-coremsg/src/lib.rs) describes System32-only resolution for the main executable's static imports and an app-local loading opportunity for `CoreMessaging.dll` through DispatcherQueue/composition initialization. This package uses that carrier. Its exports forward to the real Windows library; the network hooks are installed inside Phoenix. Renaming the old `version.dll` is insufficient because the required exports differ. This does not mean a `version.dll` carrier is impossible in every Phoenix process or build.

**Voice transport.** Local logs showed 74-byte discovery sends through `sendto`, which the original Drover UDP hook does not intercept. The pinned Rust engine also intercepts `sendto`, `WSASend`, and connected UDP paths.

**Prefix packet.** Local inspection confirmed the DLL was still loaded after a full restart, with logs showing the 100-byte prefix being sent. Replacing that prefix with the 1,200-byte packet from the previous working configuration restored voice connectivity. Subsequent Discord restarts were tested successfully. A startup helper was not needed to resolve that failure.

The loader explanation comes from upstream analysis. Local verification covered module loading, hook logs, packet selection, and voice reconnects; it was not a full reverse engineering of Discord. The network's filtering implementation was not inspected.

## Build

### Automatic media-process support

Starting with v1.3.0, the installer detects the media layout instead of requiring
an exact Phoenix version. If `discord_media.exe` exists, it checks that the x64
media library exposes the supported single `dme_get_interface` export, preserves
the original library, and installs a forwarding carrier that loads Drover in the
voice process. Older layouts keep using the CoreMessaging carrier alone.

Status checks the voice process when separate media is detected. Disable Direct
Mode restores both carriers and the original media library. Changed media files
are never silently overwritten during removal; the backup is retained for manual
recovery. Updates can still require reinstallation, and an unchanged export name
cannot guarantee compatibility with every future media ABI.

Verified locally with Phoenix 2.0.101989: Drover loaded in `discord_media.exe`
and the user confirmed voice connected after the repair.

If you used the earlier local `repair-media.ps1` repair, quit Discord and run
that script with your Phoenix folder and `-Restore` before disabling the old
Direct mode installation and installing v1.3.0. The installer keeps those existing
repair backups intact and asks you to restore them first.

### Build the installer

Requires Rust 1.100.0 with the Windows x64 MSVC target, and Visual Studio 2022 Build Tools with C++ and the Windows SDK. The UI uses the .NET Framework compiler included with Windows.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

The script builds the Rust source in this repository, builds the installer, and checks installation and removal in a temporary folder. Cargo downloads the dependencies pinned by `rust/Cargo.lock`; the build does not fetch another engine repository. Output: `dist/PhoenixDrover.exe`. Nothing is installed into Discord during the build.

Tag a version such as `v1.2.2` to build a GitHub release automatically.

## Source

- [Program.cs](Program.cs): installer, UI, status, and file management.
- [rust/crates/drover-coremsg](rust/crates/drover-coremsg): Phoenix DLL loading and Windows API forwarding.
- [rust/crates/drover-hooks](rust/crates/drover-hooks): socket hooks and UDP handling.
- [rust/crates/drover-core](rust/crates/drover-core): configuration, proxy, and folder utilities.
- [rust/third_party/minhook](rust/third_party/minhook): native hook library and its license.

## Support

Having issues? Feel free to reach out on Discord: **@FA_X**.

## Credits

Rust engine: [menleev/Drover-Rust](https://github.com/menleev/Drover-Rust), based on [hdrover/discord-drover](https://github.com/hdrover/discord-drover). The engine source is included under `rust/`. This repository adds the compact C# installer and bundles a 1,200-byte UDP prefix. See [NOTICE](NOTICE) for the engine revision.

Not affiliated with Discord.
