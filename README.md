# Proxmox SPICE Connection Manager

Open SPICE consoles to your Proxmox VE virtual machines from a desktop app, without the browser.

Proxmox's default noVNC console runs in a browser tab. SPICE opens the VM in a native window instead: smoother for everyday desktop use, with a shared clipboard, a display that resizes with the window, sound, USB redirection and multiple monitors (the last two [not on a Mac](#on-a-mac) yet). It's meant for VMs running a desktop operating system; use SSH for headless servers. See [SPICE or noVNC?](proxmox-setup.md#spice-or-novnc)

![Platform](https://img.shields.io/badge/platform-Linux%20%7C%20Windows%20%7C%20macOS-blue)
![License](https://img.shields.io/badge/license-MIT-green)

**Current version: 2026.12.28** · [GitHub](https://github.com/darthrater78/proxmoxspicemanager) · [Release notes](https://github.com/darthrater78/proxmoxspicemanager/releases/tag/v2026.12.28) · [Changelog](CHANGELOG.md)

![The Windows app: clusters on the left, the VMs of the selected cluster grouped by node, and the selected VM's details and actions on the right](docs/screenshots/windows-main.png)

## Getting started

1. **Set up Proxmox:** a user and role, an API token or a username and password, and SPICE as your VMs' display → [proxmox-setup.md](proxmox-setup.md)
2. **Install the SPICE client** (`remote-viewer`, from virt-viewer):
   - Windows: the virt-viewer MSI from [spice-space.org](https://www.spice-space.org/download.html)
   - Fedora: `sudo dnf install python3-tkinter python3-keyring virt-viewer`
   - Debian/Ubuntu: `sudo apt install python3-tk python3-keyring virt-viewer`
3. **Download the app** from [Releases](../../releases/latest):
   - Windows: `Proxmox-SPICE-Manager.exe`, a single file with nothing else to install
   - Linux: `proxmox-spice-manager.py` → walkthrough in [linux-setup.md](linux-setup.md)

**On a Mac**, do step 1, then [install the Mac app](#on-a-mac) instead of steps 2 and 3.

All three share one version, and every release carries all of them.

### On a Mac

Needs a Mac with Apple silicon and macOS 26 or later. No admin rights or paid developer account needed.

There are two ways to install it, with the same app at the end. The viewer that shows the consoles is included, so there is nothing else to install.

| | Download | Terminal |
|---|---|---|
| Install | Drag the app to Applications | Paste two lines |
| First opening | macOS blocks it until you allow it, once for each version | Just opens |

**Download:** get `Proxmox-SPICE-Manager.dmg` from [Releases](../../releases/latest), open it and drag the app onto Applications. macOS blocks the first opening, because the app isn't registered with Apple (that takes a paid account). To allow it:

1. Open the app, and click **Done** in the message.
2. Open System Settings → Privacy & Security and scroll down to the message about Proxmox SPICE Manager.
3. Click **Open Anyway** and confirm with your password.

**Terminal:** paste these two lines. They download the installer from [Releases](../../releases/latest) and run it:

```bash
curl -fLO https://github.com/darthrater78/proxmoxspicemanager/releases/latest/download/setup-proxmox-spice-manager-macos.sh
bash setup-proxmox-spice-manager-macos.sh
```

Then open **Proxmox SPICE Manager** from Spotlight.

![The Mac app: clusters on the left, VMs grouped by node, and the selected VM's details with its monitor choice on the right](docs/screenshots/mac-main.png)

- **Update:** close the app and any consoles, then install the new version the same way. Your settings are kept.
- **Uninstall:** drag the app to the Trash. The download is in Applications; the Terminal lines put it in the Applications folder in your home folder.
- **Switching from one way to the other:** drag the old copy to the Trash first. Your settings are kept.
- **What the Mac viewer can't do yet:** USB redirection, and more than one monitor for the same VM. The shared clipboard carries text only.
- **Several monitors on your Mac:** choose where consoles open under Settings → Console display, or for one VM under **Monitor** in its details.

The first time you connect to a server, the viewer shows what it is about to open, with **Share clipboard** already ticked. Tick **Don't ask again for this server** to skip that screen from then on; the viewer's own Settings (⌘,) can bring it back.

The viewer, Proxmox SPICE Viewer, is [Spice Client](https://github.com/nlink-jp/spice-client) by nlink-jp (MIT) with the changes in [`macos/viewer/`](macos/viewer/spice-client.patch): clipboard sharing on by default, "Don't ask again", opening on a chosen monitor, closing when the session ends, and a fix for pictures drawn upside down. Its licences are inside the app.

On a Mac the shortcuts use Command: ⌘S starts, ⇧⌘S shuts down, ⌘R reboots, ⌘P opens snapshots, ⌘. force stops, ⌘F searches. ⌘-click selects several VMs. The single keys listed under [Features](#features) work too.

To build it yourself, run `bash scripts/build-mac.sh` for the installer, then `bash scripts/build-mac-dmg.sh` for the `.dmg`. That needs Apple's Command Line Tools with a macOS 26 SDK (`xcode-select --install`).

## Features

- **Several clusters**, each logging in with an API token (stored securely) or a username and password (asked for, never saved)
- **Every SPICE-enabled VM** across a cluster's nodes, grouped by node or in one flat list; search, filter to running or stopped, and sort by any column
- **One-click consoles** from a VM's Connect button, a double-click or Enter. The console address is checked first, with a clear message and a fix when this PC can't reach it
- **Guest addresses** per network adapter from the QEMU guest agent, with an IPv6 toggle
- **Power and snapshots:** start, shut down, reboot, force stop, and create, roll back or delete snapshots; select several VMs with Ctrl-click (⌘-click on a Mac) or Shift-click to act on them together. The list refreshes as soon as Proxmox finishes the task
- **Keyboard shortcuts:** Enter opens the console, S starts, Shift+S shuts down, R reboots, P opens snapshots, Ctrl+. force stops, / searches, F5 refreshes ([on a Mac](#on-a-mac), also with ⌘)
- **Notes** of your own per VM, alongside the VM's notes from Proxmox
- **Console display:** the monitor consoles open on (on Windows and Linux, in full screen only) and whether they open full screen, app-wide or per VM, an outline that shows which screen a monitor number is, and the display memory a VM needs for your screen
- **Five themes and seven accent colours**
- **Import and export** of clusters, between machines and between the apps
- **App menu entries:** the app itself (Linux `.desktop` file, Windows Start Menu), and on Linux one entry per VM that opens its console directly (`--connect "<cluster>" <vmid>`)

## Screenshots

The Linux app has the same layout:

![The Linux app's main window](docs/screenshots/linux-main.png)

Several VMs selected, with the actions panel acting on all of them:

![Three VMs selected, with the actions panel acting on all of them](docs/screenshots/multi-select.png)

One flat list, sorted by address:

![The VM list ungrouped and sorted by IP address](docs/screenshots/flat-list.png)

The five themes, and the Appearance flyout next to Settings:

![The main window in Catppuccin Mocha, Catppuccin Latte, Nord, Dracula and OLED Dark, and the Appearance flyout](docs/screenshots/themes.png)

The Settings menu: clusters, import and export, the debug log, prerequisites and app menu entries:

![The Linux Settings menu open](docs/screenshots/linux-settings.png)

Console display: pick the full-screen monitor, open consoles full screen, and check the display memory each monitor needs:

| Windows | Linux |
|---|---|
| ![The Console display dialog on Windows: full-screen monitor choices, Open consoles full screen, and the display memory guide](docs/screenshots/windows-console-display.png) | ![The same dialog on Linux, with an ultra-wide and a Full HD monitor](docs/screenshots/linux-console-display.png) |

Snapshots for a VM, with Create, Delete and Rollback:

| Windows | Linux |
|---|---|
| ![The Snapshots dialog on Windows showing three snapshots for win11-dev, newest first](docs/screenshots/windows-snapshots.png) | ![The same dialog on Linux](docs/screenshots/linux-snapshots.png) |

Screenshots use mock clusters; [`tools/screenshots/`](tools/screenshots/README.md) renders the Windows and Linux ones.

## Security

- **Token secrets** are kept in the OS keyring on Linux (GNOME Keyring, KDE Wallet, …), in the login Keychain on a Mac, and encrypted with DPAPI on Windows, which only your Windows account can decrypt. None of the apps writes a secret to its config file in plain text.
- **Passwords** are never saved. The app asks when it connects, keeps Proxmox's login ticket in memory, and renews it every hour.
- **Certificates:** one signed by a CA your system trusts just works. Proxmox's self-signed certificate is shown with its SHA-256 fingerprint the first time; compare it with Node → System → Certificates in Proxmox, confirm, and the app pins it for that cluster, like an SSH host key. A different certificate later brings up a warning before anything is sent. Plain `http://` hosts are refused.
- **Export files** contain secrets in plain text. Keep them safe and delete them once imported.

A pinned certificate shows in Edit Cluster, with Forget to clear it:

| Windows | Linux |
|---|---|
| ![Edit Cluster on Windows for the Homelab cluster, showing the pinned certificate's SHA-256 fingerprint and a Forget button](docs/screenshots/windows-edit-cluster.png) | ![The same dialog on Linux](docs/screenshots/linux-edit-cluster.png) |

### Verifying a download

GitHub Actions builds the Windows app from the tagged commit; the Mac installer and `.dmg` are built and tested on the maintainer's Mac, or built by GitHub when that isn't available. Check any download against `SHA256SUMS`, and the Windows and Linux ones' build provenance with the [GitHub CLI](https://cli.github.com/):

```bash
sha256sum -c SHA256SUMS --ignore-missing    # on a Mac: shasum -a 256 -c SHA256SUMS --ignore-missing
gh attestation verify Proxmox-SPICE-Manager.exe -R darthrater78/proxmoxspicemanager
gh attestation verify proxmox-spice-manager.py -R darthrater78/proxmoxspicemanager
```

## Security architecture

How the apps were built with regard to security, in statements you can check against the code. All of them follow the same design.

**Design**

- **What is trusted.** The only server is the Proxmox host in a cluster's Host URL, over `https://` only (plain `http://` is refused). Its certificate is either signed by a CA the system trusts or pinned by SHA-256 fingerprint after you confirm it; the pin is checked during the TLS handshake, before a token or password is sent. TLS 1.2 is the minimum. Permissions are Proxmox's own: the apps can do only what the token or user can.
- **Stored at rest:**
  - *Config* (`connections.json`, owner-only on Linux and Mac): clusters, settings and notes, no secret in plain text.
  - *API token secrets:* the OS keyring on Linux; the login Keychain on a Mac; DPAPI-encrypted for your Windows account on Windows.
  - *Passwords:* never stored. Proxmox's login ticket is kept in memory only and renewed hourly.
  - *Console files* (`.vv`): carry a one-time SPICE ticket, are created with an unpredictable name (owner-only on Linux and Mac; in your own temp folder on Windows), and deleted by remote-viewer once read. On a Mac the viewer leaves the file in place, so the app starts a small process that deletes it after 60 seconds, even if the app is closed first; the ticket itself expires sooner.
  - *remote-viewer's settings file:* the apps write only monitor numbers and VM UUIDs into it, nothing secret.
  - *Debug log* (off each time the app starts, so it never stays on after the app closes): events and timings, never secrets, tickets or passwords. *Open log folder* shows where it is; *Clear debug log* deletes it.
  - *Export files* hold token secrets in plain text, by design; the app warns before writing one.
- **Network.** The apps open no listening port. Besides the Proxmox API they make one other connection: before a console opens, a TCP connect (nothing sent) to the SPICE proxy address the authenticated Proxmox host named, to explain a failure instead of remote-viewer's bare error.
- **Programs started.** remote-viewer is found in its install folders and the registry before `PATH` (Windows) or on `PATH` (Linux), and started with an argument list, never a shell. On a Mac the viewer is the one inside the app (or else Spice Client in `/Applications` or `~/Applications`), started with `/usr/bin/open`; the timed deletion above runs in `/bin/sh` with the file's path passed as an argument, never as part of the command. That viewer shares the clipboard by default, and only while its window has focus. Its "Don't ask again" remembers a server's address together with its certificate authority, so a file naming the same address with another authority is still shown first. The Linux app also runs `xrandr --listmonitors` the same way to number your monitors; on a Mac the app asks macOS itself.
- **Dependencies and releases.** The Linux app uses only the Python standard library and distro packages (python3-tk, keyring). The Windows exe is self-contained on .NET 10 LTS with one NuGet package (ProtectedData). The Mac installer downloads a private Python and keyring over HTTPS, each checked against a pinned checksum, and carries the viewer, built from a pinned commit of Spice Client plus the patch in this repository. The Mac app has no Apple developer certificate: the installer puts it together on your Mac, and the `.dmg` holds the app that same installer made, signed "ad hoc", so its signature shows damage but not who made it. That is why macOS asks you to allow it. Both are built and tested on the maintainer's Mac (or, as a backup, built by GitHub). `scripts/release-mac.sh` uploads them only if the files in the installer match the tagged commit and the app in the `.dmg` is identical to one it makes again from that installer. They are listed in SHA256SUMS but have no build provenance. The rest of a release is built by GitHub Actions from the tagged commit on the default branch after CI passed on it, in a `release` environment only `v*` tags can deploy from, with SHA-pinned actions, SHA256SUMS and signed build provenance. Pull requests get dependency review and CodeQL; Dependabot alerts and secret scanning with push protection are on.

**Changes** (newest first)

- 2026-12-23, 2026.12.23: the Mac app also comes as a `.dmg`. Python's package installer and other developer tools are left out of it, and the app no longer writes into its own folder, so its signature stays valid. The release script compares the app in it with a fresh one before publishing.
- 2026-12-22, 2026.12.22: the Mac app was added and reviewed with no open findings. Its installer checks everything it downloads against pinned checksums, the viewer is built from a pinned commit, and the viewer's signature is checked before it is installed.
- 2026-12-08, 2026.12.08: Windows moved off .NET 8, which stopped getting security fixes on 2026-11-10, to .NET 10 LTS. The screenshot tool (dev only, not shipped) moved to Pillow 13 to clear 39 advisories. The new console address check and monitor settings were reviewed with no findings; virt-viewer's settings are rewritten atomically through an unpredictable temporary file, and the Windows monitor lookup loads user32 from System32 only. The release job runs in a GitHub `release` environment that only `v*` tags can use (2026-12-18). The monitor outline and per-VM full screen were reviewed (2026-12-18): the outline is a click-through window that never takes focus and closes after two seconds, the Windows monitor lookup (EnumDisplayMonitors, GetMonitorInfo, SetWindowPos) loads user32 from System32 only, and the new `vm_fullscreen` setting holds only true/false per VM.
- 2026-09-29, 3.0.0: Linux TLS contexts require TLS 1.2 or newer (an old Python could negotiate 1.0/1.1).
- 2026-09-28, 3.0.0: skipping TLS verification replaced by certificate pinning, both apps; Windows import encrypts token secrets with DPAPI instead of saving them in plain text; `https://` enforced on save and for password login; remote-viewer looked up in install folders before `PATH`, skipping relative `PATH` entries; `.vv` files given unpredictable names and created exclusively; CI added with pinned actions, required checks on main, Dependabot and dependency review.

## Configuration

| | Linux and Mac | Windows |
|---|---|---|
| Config | `~/.config/proxmox-spice/connections.json` | `%APPDATA%\proxmox-spice\connections.json` |
| Debug log (Settings → Debug log) | `~/.config/proxmox-spice/debug.log` | `%APPDATA%\proxmox-spice\debug.log` |

The config holds your clusters, theme, accent and VM notes. **Import** renames a cluster whose name is taken ("(Imported)") and stores its secret securely. A file exported from one app imports into the others. A Windows *config* file, as opposed to an export, holds DPAPI-encrypted secrets that only open for that Windows user; importing it elsewhere asks for those secrets again.

## Troubleshooting

| Problem | Solution |
|---|---|
| No VMs appear | Check the user has `VM.Audit` and the VMs' display is SPICE. Turn on the debug log (Settings) and look at the log file |
| Address shows "no agent" | The VM doesn't have the QEMU guest agent enabled in Proxmox (Options → QEMU Guest Agent) |
| Address shows "agent error" | The agent is enabled but not answering: install and start `qemu-guest-agent` inside the VM. Addresses also need the `VM.GuestAgent.Audit` permission |
| "Token secret not found" | Edit the cluster and enter the token secret again |
| Console opens black, or no shared clipboard | Install the guest tools inside the VM: `virtio-win-guest-tools.exe` from the VirtIO ISO on Windows, `spice-vdagent` on Linux (it needs a graphical session). See [proxmox-setup.md](proxmox-setup.md#change-the-display) |
| "Unable to connect to the graphic server" | The viewer couldn't reach the console address Proxmox gave. The app now checks it first and says which address failed; see [Console connects through](proxmox-setup.md#app-setup). Port 3128 must be open from this PC to Proxmox |
| Console has bars at the sides, or won't resize to the window | The VM's display memory is too small for the screen: see Settings → Console display for the amount, set it in Proxmox (VM → Hardware → Display → Memory), and stop and start the VM. Resizing also needs the guest tools |
| The console opens on the wrong monitor | Settings → Console display, or Monitor in the VM's details; the outline shows which screen each number is |
| Choosing a monitor changes nothing (Linux, Windows) | The monitor applies only in full screen: tick Open full screen in the VM's details, or Open consoles full screen in Settings → Console display |
| remote-viewer not found (Linux, Windows) | Install virt-viewer (Getting started, step 2) and restart the app |
| macOS won't open the app | Expected the first time you open each version from the `.dmg`: allow it in System Settings, as shown [above](#on-a-mac) |
| The viewer is missing (Mac) | [Install the app](#on-a-mac) again, the same way as before |

**Shut down** asks the guest OS to shut down (it must handle ACPI). **Force stop** ends the VM at once, like pulling the plug.

## Development

```bash
pip install -r requirements-dev.txt
bash scripts/check.sh    # version agreement, changelog entry, Python lint, shellcheck
bash scripts/build.sh    # Windows exe into dist/ (needs the .NET 10 SDK; works on Linux too)
bash scripts/build-mac.sh    # Mac installer into dist/ (needs a Mac, see On a Mac)
bash scripts/build-mac-dmg.sh    # the .dmg, made from that installer
```

- `windows/`: the Windows app (C#, WPF, .NET 10)
- `proxmox-spice-manager.py`: the Linux and Mac app, one standalone file (Python, tkinter)
- `macos/`: the Mac installer, the viewer's changes, and the text and licences that go in the `.dmg`
- `scripts/`: the checks, builds, Mac tests and Mac release step, used by CI and locally
- `tools/screenshots/`: renders the Windows and Linux apps with mock data

The apps are kept alike in behaviour, and in look except for the Mac's own layout. The version is declared in `windows/ProxmoxSpiceManager.csproj` and in `APP_VERSION` plus the docstring of `proxmox-spice-manager.py`, and `scripts/version.sh` fails if they disagree. To release, merge a version bump with its `CHANGELOG.md` entry, then push a `vX.Y.Z` tag on `main`. GitHub makes a draft release; `bash scripts/release-mac.sh vX.Y.Z` on a Mac adds the Mac installer and `.dmg` from `dist/` and publishes it. Without a Mac at hand, `gh workflow run mac-backup.yml --ref vX.Y.Z` has GitHub build and publish them instead. The same command with a branch name only tests and builds them, to try before merging. A `vX.Y.Z-dev.N` tag on a branch builds a pre-release.
