# Win11 Setup Kit

[简体中文](README.md) · **English**

Keep the Windows 11 settings you usually change after a reinstall in a reusable checklist. Export your preferences before reinstalling, then preview the differences and confirm what to apply on your new system.

**[Download v1.0.0 for Windows 11 x64](https://github.com/21608zh/win11_setup_kit/releases/download/v1.0.0/Win11SetupKit-v1.0.0-win-x64.zip)** · [SHA-256 file](https://github.com/21608zh/win11_setup_kit/releases/download/v1.0.0/Win11SetupKit-v1.0.0-win-x64.zip.sha256) · [Release notes](https://github.com/21608zh/win11_setup_kit/releases/tag/v1.0.0) · [Compatibility matrix](docs/COMPATIBILITY.md)

The portable build includes the .NET 10 desktop runtime. **The executable is unsigned.** [Check the download](#verify-the-download) before running it. Normal use does not require administrator privileges.

![Win11 Setup Kit in English, using simulated settings](docs/screenshots/english.png)

[Dark theme](docs/screenshots/dark-en.png) · [Quick start](#quick-start) · [Backup](#before-reinstalling) · [Restore](#after-reinstalling) · [Undo](#undo-and-local-data) · [Roadmap](ROADMAP.md)

## What you can do

| Task | How Setup Kit helps |
| --- | --- |
| Restore preferences | Of the 46 settings, 7 can be applied after confirmation. These cover AC and battery power modes, pointer precision, Windows warning and UAC sounds, file extensions and hidden items. The other 39 are manual guides. |
| Prepare for a reinstall | Review backup tasks, export third-party drivers and collect an app inventory. Downloads and Music have dedicated migration tools. |
| Set up the new system | Check devices, find official driver pages, combine WinGet lists and review Visual C++ or legacy DirectX requirements. |
| Diagnose problems | Inspect battery capacity, sleep and wake events, Wi-Fi disconnects and storage usage. Preview a redacted compatibility report before sharing it. |

**Save both the settings checklist and the backup folder.** The sidebar's **Export checklist** saves targets and reminders. **Before reinstall** creates a separate `SetupKit-backup.json` file and driver folder. Keep them together. Back up personal files, app data, licenses and account recovery information separately.

## Verify the download

1. From the [v1.0.0 release](https://github.com/21608zh/win11_setup_kit/releases/tag/v1.0.0), get the Windows x64 ZIP and its matching `.zip.sha256` file. Keep their original names in the same directory. The source archives require compilation.
2. In PowerShell, run the following command in your download directory. Compare the result with the digest on the trusted release page. If the values differ, do not run the package.

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\Win11SetupKit-v1.0.0-win-x64.zip
```

An already trusted copy can check a new ZIP under **Diagnostics → Verify a portable package**. Search for `portable package`, `verify ZIP` or `校验 SHA256`. Setup Kit compares the file name and SHA-256 locally without extracting or running the contents. A matching checksum alone cannot establish the publisher's identity.

[Version and package verification](docs/screenshots/release-en.png) shows the Windows build and the OS and app architectures separately. ARM64 is an evaluation target only. Screenshots use simulated data.

## Quick start

1. Extract the verified ZIP and start `Win11SetupKit.exe`. On first launch, select **English** from the language menu at the bottom left labelled **语言**. Select **Light** or **Dark** independently.
2. Choose **All settings** and press **Ctrl+F**. Try `mouse acceleration`, `UAC sound`, `startup apps`, `refresh rate` or `mouse 指针`. Search works in either language and is scoped to the current page. **Esc** clears the search and **F5** refreshes readings.
3. Click a card to expand it. Tick the box or choose a target to add it to your checklist. No system change is made at this stage.
4. Open **My checklist → Preview**. Review every proposed change, including settings hidden by the current filter. Confirm to apply automatic changes.
5. For manual items, open the relevant Windows page, check the setting, then tick **I’ve checked this setting**. Opening a page does not mark it complete.
6. **Export checklist** to a drive you will keep. **Import checklist** restores targets and reminders. Review them again before applying.

## Before reinstalling

[Backup screen](docs/screenshots/backup-en.png)

- Choose a USB drive or a partition that will survive the reinstall. Save your documents, game saves and browser data independently. Setup Kit records whether you checked BitLocker recovery information without reading the key.
- Scan devices and select network, Bluetooth or other third-party driver packages. Windows may request elevation for each PnPUtil export. Stopping waits for the current operation to finish.
- Export the app inventory. WinGet may contact configured sources. Review unmatched apps and add portable apps as reminders. The list does not contain installers.
- Save and reopen `SetupKit-backup.json`. Keep the entire folder, including `Drivers`. An INF checksum alone cannot establish the integrity of every file or hardware compatibility. Review hardware IDs and app names before sharing a backup.

## After reinstalling

[Setup assistant](docs/screenshots/setup-en.png) · [Software lists](docs/screenshots/lists-en.png) · [Runtime check](docs/screenshots/runtime-en.png)

Use **After reinstall** to open Windows Optional Updates or identify the manufacturer, model and graphics hardware. Check the manufacturer's support page for your exact device. Driver selections stay under your control.

Open a backup from v0.4.0 or later and choose **Check apps** to query WinGet sources. Check IDs, sources and versions before confirming selected installations. Installed apps are skipped by default. An unavailable pinned version is skipped. Review license prompts yourself. Recheck after a failure before retrying.

| Search | Workflow |
| --- | --- |
| `A03` | Create gaming, office and development lists. Compare the selected lists, resolve version conflicts and preview the result. Entries are deduplicated by source and package ID. Export each saved list separately before reinstalling. |
| `A04` | Check Visual C++ v14 registration for x86 or x64. Selecting an EXE reads its header without launching it. Check the application's version requirements. |
| `A05` | Match a missing D3DX, XInput 1.3 or XAudio 2.7 file to a [legacy DirectX dependency](docs/screenshots/directx-en.png). Try the game's bundled installer first. Legacy components do not upgrade the GPU feature level. |

### Driver recovery

[Offline checks](docs/screenshots/driver-verify-en.png) · [Driver comparison](docs/screenshots/driver-compare.png)

Prepare a recovery option before updating drivers. Save a device snapshot, then rescan after updating or restarting. Compare provider, version, INF and problem codes. Use Device Manager for rollback when a previous driver is available. A restore point cannot recover a formatted partition.

For an offline backup, keep the original directory structure and select its manifest. Setup Kit checks connected PCI or USB network devices, recorded hardware IDs, architecture, relative paths, INF hashes, driver class, catalog signatures and compatibility. Verify the source of the backup separately.

**Normal mode only checks packages.** Actual network driver installation and rollback still require physical testing. The `--driver-validation` mode is reserved for authorized, recoverable test machines. An approved INF may affect multiple devices or disconnect the network.

## Everyday settings and presets

[Presets](docs/screenshots/presets-en.png) · [System sounds](docs/screenshots/sounds-en.png) · [Privacy](docs/screenshots/privacy-en.png)

Load a preset for everyday use, gaming, quiet office work or laptop battery life. Edit it in **All settings**, then choose **Save current checklist**. Resetting the preset leaves your current checklist and Windows unchanged. Export custom checklists you want to keep.

For a sound when an app requests permission, search for `UAC sound`. For an ordinary warning, try `warning sound`. Muting either event leaves permission prompts intact. Turning the event back on selects its default sound. Use **Change history** to restore a previous custom mapping.

| Search | Review in Windows |
| --- | --- |
| `U01` | Taskbar search, Task View, alignment and auto-hide |
| `U02` | File Explorer start page and recent files |
| `U03` | Lock screen background, tips and status |
| `U04` | Clipboard history and cross-device sync separately |
| `U05` | [Do not disturb schedules](docs/screenshots/quiet-hours-en.png), gaming, full screen and priority notifications |
| `U06` | Camera, microphone and location permissions |

Windows builds, account settings and organizational policies can affect availability. Use the path shown in a card if Windows opens a different page.

## Gaming and display

| Search | What to check |
| --- | --- |
| `G01` | Choose the game's actual EXE, confirm its graphics preference in Windows and restart the game. |
| `G02` | Record exceptions for windowed games and compare identical scenes before and after a change. |
| `G03` | Check window position and minimize-on-disconnect preferences individually. Save work before disconnecting a dock. |
| `G04` | Check [HDR status per display](docs/screenshots/hdr-en.png). Confirm the target screen in Windows and run calibration full screen on that display. Preserve profiles for your other screens. |
| `G05` | Check [PowerToys Workspaces](docs/screenshots/workspaces-en.png). If missing, skip or add PowerToys to an app-list draft. Use PowerToys to capture, save and launch the layout. |

## Diagnostics

Run these checks on demand. Native Windows output follows the system language.

| Search | Result |
| --- | --- |
| `T01` | Design capacity, full charge capacity and up to 12 history periods |
| `T02` | Sleep blockers, last wake source and wake timers. Some commands require separate elevation. |
| `T03` | Search index mode and excluded folders |
| `T04` | Delivery Optimization, active hours and metered connections |
| `T05` | Local Wi-Fi sessions and disconnect reasons. Keep the original report private. |
| `T06` | [Storage preview](docs/screenshots/cleanup-en.png). Checking a category only estimates space. Review downloads and rollback requirements in Windows before deleting anything. |

For an issue report, select **Compatibility report → Preview redacted report**. Check the [preview](docs/screenshots/compatibility-en.png) before exporting. Raw command output, paths, computer names and wireless reports are excluded.

## Move Downloads or Music

Search for `folder migration`. Back up your data and close any apps writing to the folder. Actual Windows redirection and recovery still require testing in an isolated environment.

- **Relink** an existing folder after a reinstall. Files at the old location stay there.
- **Copy and migrate** to a dedicated folder on a local fixed NTFS drive. Check the drive identity, available space, sync status, policies and file conflicts. Review the preview again before switching. Original files are retained.
- After an interruption, reopen the wizard and preview the previous task. Check the actual Windows folder location and any partial files before proceeding.
- To recover, restore only the path or copy new files back before restoring it. Ordinary settings undo does not move files.

## Undo and local data

In **Change history**, undo one automatic setting or the latest batch. Setup Kit checks the current value and skips conflicting changes. A failure does not roll back unrelated successes. Folder migration, software installation, driver changes and manual Windows settings require their own recovery steps.

Local state lives under `%LOCALAPPDATA%\Win11SetupKit`. Removing the `History` folder loses undo records. Language, theme, device snapshots, game paths and migration logs stay local. Check exported folder hints and inventories for personal information before sharing them.

## Build and contribute

Use Windows 11 x64, the .NET 10 SDK and PowerShell 7. Run these commands from the repository root.

```powershell
dotnet build Win11SetupKit.slnx -c Release
dotnet run --project src/SetupKit.App
dotnet test tests/SetupKit.Tests -c Release
./scripts/release.ps1
```

The release script runs unit tests and both WPF smoke modes, then packages and verifies the Windows x64 ZIP in `artifacts`. UI tests simulate settings changes. Local probes read supported system values.

[Contributing](CONTRIBUTING.md) · [Release process](docs/RELEASE.md) · [Issues](https://github.com/21608zh/win11_setup_kit/issues) · [MIT license](LICENSE)
