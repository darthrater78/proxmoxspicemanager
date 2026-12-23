# Proxmox & App Setup

This guide covers configuring Proxmox VE and connecting it to the SPICE Manager app. These steps apply to Windows, Linux and Mac. Screenshots show Windows and Linux; the Mac app's dialogs have the same fields.

---

## Proxmox Setup

The app can log in to Proxmox in two ways:

| | API token (recommended) | Username and password |
|---|---|---|
| What you enter in the app | Token ID and secret | Username; the password is asked for when you connect |
| What is saved | The secret, in the OS keyring (Linux), the login Keychain (Mac) or DPAPI-encrypted (Windows) | Nothing: the password is never saved |
| Access | Limited to the token's own permissions, and can be revoked on its own | Everything the user can do |

Both need a user and a role. Then follow either **Option A** or **Option B**.

### User

From the Datacenter section, go to **Users** and create a new user. Use the **Proxmox VE** auth type (realm `pve`) and set a secure password. You can also use an existing user, including a Linux user on the node (realm `pam`, such as `root@pam`), though a dedicated user with only the permissions below is safer.

### Role

Create a minimal role with only the permissions needed. Select `VM.PowerMgmt` `VM.Audit` `VM.Snapshot.Rollback` `VM.Console` `Pool.Audit` `VM.Snapshot` `VM.GuestAgent.Audit`

> **Note:** `VM.GuestAgent.Audit` is optional: it lets the app show each VM's IP addresses from the guest agent. Without it, the Address column shows "agent error", and everything else works normally.

<img width="412" height="161" alt="image" src="https://github.com/user-attachments/assets/6bb496db-c912-40e2-bf56-492bed073d0e" />

### Option A: API token

**Token.** Select the user, go to **API Tokens**, and create a token. Keep **Privilege Separation** checked. Make note of the token secret — this is the only time you will see it.

<img width="649" height="224" alt="image" src="https://github.com/user-attachments/assets/bf14f201-348c-428e-a9e8-b88466974539" />

**Permissions.** Under **Permissions**, you will need two entries: one for the user and one for the API token. Choose the role you created for both. Privilege Separation makes this necessary and is a safety feature: the token can do only what both entries allow.

<img width="1939" height="78" alt="image" src="https://github.com/user-attachments/assets/3af82e64-1413-4124-9c80-159fcc41774f" />

### Option B: Username and password

**Permissions.** Under **Permissions**, add one entry for the user with the role you created. There is no token, so the second entry isn't needed.

In the app you enter the username with its realm, such as `spice@pve` or `root@pam`, and no password (see [App Setup](#app-setup) below). The app asks for the password the first time it connects to that cluster, and again after you restart the app. It keeps the login ticket Proxmox gives back in memory and renews it every hour, so you aren't asked again while the app is open. A VM launcher exported to the app menu (Linux) asks each time it starts.

---

## Install the SPICE Client

SPICE needs two separate installs, in two different places. On a Mac the first is already done: the viewer comes inside the app.

| Where | What | From |
|---|---|---|
| **Your computer**, the one running SPICE Manager | The SPICE client, virt-viewer | [spice-space.org](https://www.spice-space.org/download.html) (Windows) or your distro's packages (Linux), below; included in the Mac app |
| **Inside each VM** | The guest tools | The VirtIO ISO (Windows guests) or `spice-vdagent` (Linux guests); see [Change the display](#change-the-display) |

On Windows and Linux, the app opens each console in `remote-viewer`, which comes with **virt-viewer**. Install it on the computer you run the app on (not inside the VMs):

- **Windows** — go to [spice-space.org/download.html](https://www.spice-space.org/download.html), download the virt-viewer **Windows installer** (the x64 MSI), and run it. Restart the app afterwards so it finds `remote-viewer`.
- **Linux** — install the `virt-viewer` package (`sudo dnf install virt-viewer` or `sudo apt install virt-viewer`). The app's first-run prerequisite check offers to install it for you; see [linux-setup.md](linux-setup.md).
- **Mac** — nothing to install: consoles open in Proxmox SPICE Viewer, which is part of the app. See [On a Mac](README.md#on-a-mac).

---

## Switch a VM's Display to SPICE

### SPICE or noVNC?

Proxmox's default console is **noVNC**: it opens in a browser tab from the web UI, works with any display type, and needs nothing installed. It's fine for installing an OS or a quick look, but it's slow for everyday desktop use and has no shared clipboard.

**SPICE** opens the VM in a native window instead (`remote-viewer`, or Proxmox SPICE Viewer on a Mac). It's smoother for day-to-day desktop work, and with the guest tools installed it adds copy and paste between your computer and the VM, a display that resizes with the window, sound, USB redirection, and multiple monitors. The Mac viewer doesn't have USB redirection or multiple monitors for one VM yet, and its clipboard carries text only. It needs the VM's display set to SPICE, the SPICE client on your computer (the Mac app includes it), and the guest tools inside the VM. The noVNC console in Proxmox still works after you switch, if you ever need it.

> **Use SPICE only for VMs running a desktop operating system** (Windows, or Linux with a graphical desktop). Headless servers and command-line-only VMs gain nothing from it: leave their display as it is and use SSH, or the Proxmox console, for those.

### Change the display

The app lists only VMs whose display is set to SPICE. In the Proxmox web UI, for each desktop VM:

1. Select the VM and open **Hardware**.
2. Double-click **Display** (or select it and click **Edit**).
3. Set **Graphic card** to **SPICE**. The SPICE multi-monitor options (dual, 3 or 4 monitors) work too, except that the Mac viewer shows only one. Click **OK**.
4. Restart the VM so the change applies: shut it down and start it, or use **Reboot** in Proxmox or in the app. A restart from inside the guest keeps the old display. Until then Proxmox shows the change in orange as pending.

Then install the guest tools inside the VM. SPICE sessions will open without them, but won't work correctly (no clipboard, no resizing, and on Windows a basic display driver):

- **Windows guests** — everything is on the VirtIO ISO. Download [virtio-win.iso](https://fedorapeople.org/groups/virt/virtio-win/direct-downloads/stable-virtio/virtio-win.iso), upload it to a Proxmox storage, and attach it to the VM as a CD/DVD drive (**Hardware** → **Add** → **CD/DVD Drive**). In Windows, open the drive and run `virtio-win-guest-tools.exe`: it installs the VirtIO drivers, the SPICE display driver and agent, and the QEMU guest agent in one go. Restart the VM afterwards.
- **Linux guests** — install `spice-vdagent` (`sudo dnf install spice-vdagent` or `sudo apt install spice-vdagent`)

**Display memory for large screens.** Proxmox gives a SPICE display 16 MB by default, enough for about 1920×1080. For a larger or ultra-wide screen, raise **Memory** in the same **Display** dialog: 64 MB covers up to about 3840×1600 and 128 MB covers 4K and 5120×1440. Too little memory shows as bars at the sides in full screen, or a console that won't resize. **Settings → Console display** in the app works out the amount for each of your monitors. Stop and start the VM after changing it.

**Optional: IP addresses in the app.** To see a VM's IP addresses in the app's Address column, turn on the QEMU guest agent: under the VM's **Options**, edit **QEMU Guest Agent** and check **Use QEMU Guest Agent**, then install the agent inside the guest (`qemu-guest-agent` on Linux; on Windows it comes with `virtio-win-guest-tools.exe`) and restart the VM.

---

## App Setup

Open the SPICE Manager and choose **Add cluster** from the lower left.

Enter the name, any of the hosts in the cluster, and how to log in.

**With an API token (Option A):** leave **API Token** selected and enter the token ID and secret. Take note of the format of the token ID: `user@realm!tokenname`.

| Windows | Linux |
|---|---|
| ![The Add Cluster dialog on Windows, filled in with a name, host URL, token ID and secret](docs/screenshots/windows-add-cluster.png) | ![The Add Cluster dialog on Linux, filled in the same way](docs/screenshots/linux-add-cluster.png) |

**With a username and password (Option B):** select **Password** and enter the username with its realm. There is no password field: the app asks for the password when it connects, and doesn't save it.

| Windows | Linux |
|---|---|
| ![The Add Cluster dialog on Windows with Password selected and the username spice@pve](docs/screenshots/windows-add-cluster-password.png) | ![The Add Cluster dialog on Linux with Password selected](docs/screenshots/linux-add-cluster-password.png) |

**Console connects through** decides which address the console viewer connects to. Proxmox's SPICE proxy listens on port 3128 of every node, separately from the web interface on 8006.

- **The host address above** (the default) uses the address from the Host URL, as the Proxmox web interface does. If this PC can reach Proxmox at all, this usually works.
- **Proxmox's node name** lets Proxmox choose: it gives the node's own name, from its hostname setting (for example `pve1.home.arpa`). That only works if this PC can look the name up, through your DNS server or its hosts file.

Before a console opens, the app checks that the address Proxmox gave can be reached on port 3128. If it can't, the app says which address and why, instead of the viewer's "Unable to connect to the graphic server", and offers to switch to the other choice or try anyway:

| Windows | Linux |
|---|---|
| ![The console address check failing on Windows: Proxmox told the viewer to connect through pve1.home.arpa:3128, which this PC can't find in DNS](docs/screenshots/windows-console-unreachable.png) | ![The same message on Linux](docs/screenshots/linux-console-unreachable.png) |

**Settings → Console display** chooses the monitor consoles open on: in full screen on Windows and Linux, in a window or full screen on a Mac (a VM can have its own, under **Monitor** in its details), whether consoles open full screen, and shows the display memory each of your monitors needs:

| Windows | Linux |
|---|---|
| ![The Console display dialog on Windows: full-screen monitor choices, Open consoles full screen, and the display memory guide](docs/screenshots/windows-console-display.png) | ![The same dialog on Linux, with an ultra-wide and a Full HD monitor](docs/screenshots/linux-console-display.png) |

When the app first connects to the cluster, it asks for the password:

| Windows | Linux |
|---|---|
| ![The password prompt on Windows, asking for the password of spice@pve on the cluster's host](docs/screenshots/windows-password-prompt.png) | ![The password prompt on Linux](docs/screenshots/linux-password-prompt.png) |

Choose the cluster and its VMs load: every VM with the display set to SPICE shows up here. **Refresh** (F5; on a Mac, the round arrow beside the search box) loads them again.

![The main window listing the cluster's SPICE VMs, grouped by node](docs/screenshots/windows-main.png)

You can launch console sessions directly from the app, or on Linux you can export individual VM sessions as desktop shortcuts to launch them without opening the app. Select the VM, open **Settings**, and choose **Export .desktop for selected VM…**:

![The Linux Settings menu, with Export .desktop for selected VM at the bottom](docs/screenshots/linux-settings.png)

![The confirmation that the launcher was saved in ~/.local/share/applications](docs/screenshots/linux-export-desktop.png)
