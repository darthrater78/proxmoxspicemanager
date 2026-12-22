---
version: alpha
name: SPICE Manager
description: Desktop console launcher for Proxmox VE, one look on Windows (WPF) and Linux (Tk), and a Mac look of its own.
colors:
  primary: "#fab387"
  on-primary: "#1a1a1a"
  error: "#f38ba8"
  success: "#a6e3a1"
  warning: "#f9e2af"
  info: "#89b4fa"
  window: "#11111b"
  surface: "#1e1e2e"
  surface-panel: "#181825"
  surface-card: "#313244"
  surface-raised: "#45475a"
  border-strong: "#585b70"
  on-surface: "#cdd6f4"
  on-surface-muted: "#a6adc8"
  on-surface-dim: "#bac2de"
  placeholder: "#7f849c"
  light:
    primary: "#fe640b"
    on-primary: "#1a1a1a"
    error: "#d20f39"
    success: "#40a02b"
    window: "#dce0e8"
    surface: "#eff1f5"
    surface-panel: "#e6e9ef"
    surface-card: "#ccd0da"
    surface-raised: "#bcc0cc"
    on-surface: "#4c4f69"
    on-surface-muted: "#6c6f85"
typography:
  title-cluster:
    fontFamily: Segoe UI
    fontSize: 26px
    fontWeight: 600
  title-inspector:
    fontFamily: Segoe UI
    fontSize: 22px
    fontWeight: 600
  heading:
    fontFamily: Segoe UI
    fontSize: 14px
    fontWeight: 600
  body:
    fontFamily: Segoe UI
    fontSize: 13px
    fontWeight: 400
  label:
    fontFamily: Segoe UI
    fontSize: 12px
    fontWeight: 400
  caption:
    fontFamily: Segoe UI
    fontSize: 11px
    fontWeight: 400
  data:
    fontFamily: Cascadia Code
    fontSize: 12px
    fontWeight: 400
  keycap:
    fontFamily: Cascadia Code
    fontSize: 10.5px
    fontWeight: 400
rounded:
  xs: 4px
  sm: 6px
  md: 8px
  chip: 14px
spacing:
  xs: 4px
  sm: 8px
  md: 12px
  lg: 16px
  sidebar: 232px
  row: 46px
  node-band: 34px
  control: 32px
components:
  button-primary:
    backgroundColor: "{colors.primary}"
    textColor: "{colors.on-primary}"
    rounded: "{rounded.sm}"
    padding: 12px
  button-primary-light:
    backgroundColor: "{colors.light.primary}"
    textColor: "{colors.light.on-primary}"
  button-command:
    backgroundColor: "{colors.surface-card}"
    textColor: "{colors.on-surface}"
    rounded: "{rounded.sm}"
  button-command-hover:
    backgroundColor: "{colors.surface-raised}"
    textColor: "{colors.on-surface}"
  button-danger:
    backgroundColor: "{colors.surface-panel}"
    textColor: "{colors.error}"
    rounded: "{rounded.sm}"
  button-danger-light:
    backgroundColor: "{colors.light.surface-panel}"
    textColor: "{colors.light.error}"
  vm-row:
    backgroundColor: "{colors.surface-card}"
    textColor: "{colors.on-surface}"
    rounded: "{rounded.sm}"
    height: "{spacing.row}"
  vm-row-light:
    backgroundColor: "{colors.light.surface-card}"
    textColor: "{colors.light.on-surface}"
  vm-row-detail:
    backgroundColor: "{colors.surface-card}"
    textColor: "{colors.on-surface-muted}"
  node-band:
    backgroundColor: "{colors.surface-raised}"
    textColor: "{colors.on-surface}"
    rounded: "{rounded.sm}"
    height: "{spacing.node-band}"
  chip:
    backgroundColor: "{colors.surface-card}"
    textColor: "{colors.on-surface}"
    rounded: "{rounded.chip}"
  chip-selected:
    backgroundColor: "{colors.primary}"
    textColor: "{colors.on-primary}"
  inspector:
    backgroundColor: "{colors.surface-panel}"
    textColor: "{colors.on-surface}"
  inspector-label:
    backgroundColor: "{colors.surface-panel}"
    textColor: "{colors.on-surface-muted}"
  popup-card:
    backgroundColor: "{colors.surface-panel}"
    textColor: "{colors.on-surface}"
    rounded: "{rounded.md}"
  input:
    backgroundColor: "{colors.surface-card}"
    textColor: "{colors.on-surface}"
    rounded: "{rounded.sm}"
    height: "{spacing.control}"
  status-running:
    backgroundColor: "{colors.surface-card}"
    textColor: "{colors.success}"
  status-running-light:
    backgroundColor: "{colors.light.surface-card}"
    textColor: "{colors.light.success}"
---

# SPICE Manager design

## Overview

A launcher for people who run their own Proxmox VE servers: a home lab, a small office.
They open it many times a day, pick a VM and get its console. Dense, calm, keyboard-first:
a VM list you read at a glance, one accent colour for the action that matters, nothing decorative.
The Windows app (WPF) and the Linux app (Tk) must look and act alike; a change to one is carried to the other.
The Mac app is the Linux app's code with its own look (see Mac below): same colours, columns, words and actions.

## Colors

Tokens above are the default theme, Catppuccin Mocha, with Catppuccin Latte as `light`.
The full palette of all five themes (Catppuccin Mocha, Catppuccin Latte, Nord, Dracula, OLED Dark)
lives in code, slot for slot the same in both apps: `THEMES` in `proxmox-spice-manager.py` and `windows/Models/Theme.cs`.
Code refers to slots (`base`, `surface0`, `peach`), never to hex values.

- **Accent (`primary`)**: a slot the user picks (Orange = `peach` by default, `blue` on a Mac, Teal, Green, Purple, Red, Yellow), taken from the active theme.
  Text on the accent is `on-primary`: near-black `#1a1a1a` or white, whichever contrasts more (`on_accent()`).
- **Surfaces, darkest to lightest**: window `crust` → panel `mantle` (inspector, popups, search) → page `base` → card `surface0` (VM rows, chips) → raised `surface1` (node bands, badges, borders) → `surface2` (key-cap borders).
- **Text**: `text` for names and values, `subtext0` for labels and secondary lines, `subtext1` for data in rows, `overlay1` for placeholders and empty states.
- **Status**: running `green`, stopped `overlay0`, offline `overlay0`, destructive `red`, in-progress `yellow`.
- **Contrast**: every slot used as text (`text`, `subtext0`, `subtext1`, `overlay0`, `overlay1`, `green`, `red`, `yellow`) is checked when a theme loads against `base`, `mantle` and `surface0` (`text` and `subtext1` against `surface1` too). Under 4.5:1 it moves toward white (dark themes) or black (light themes) just far enough to pass: `legible()` / `Themes.Legible`.
- **Text on a colour fill** (buttons in `blue`, `green`, `peach`, `red`, …, and the accent) is `on-<slot>`: near-black `#1a1a1a` or white, whichever contrasts more with the shade drawn (`on_accent()`), never `crust`, which is light in light themes. A fill where neither reaches 4.5:1 (Nord's red as accent) moves away from its text just enough.

## Typography

Segoe UI on Windows; the platform's sans-serif on Linux (`FONT`). Cascadia Code (Consolas fallback) or the
platform monospace (`MONO`) for addresses, IDs and key caps, so columns of numbers line up.
Body 13px. Two weights only: regular, and semibold for names and titles.

## Layout

Three columns: sidebar 232px (clusters), main panel (search, filter chips, VM list), inspector on the right
(the selected VM and its actions). VM rows 46px, node bands 34px, controls 32px high. Spacing steps of 4px.
Both apps fit at 1000x600: columns drop in a fixed order (Notes, Snaps, Address) and labels shorten before anything clips.

## Elevation & Depth

Depth comes from the surface steps above, plus 1px borders in `surface0`/`surface1`.
The only shadow is on popup menus (`PopupCard`: blur 20, offset 4, 40% black), because they float over content.

## Shapes

Buttons, rows, inputs and node bands 6px; panels and popups 8px; badges and key caps 4px; chips are pills (14px).
Nothing else is fully rounded.

## Motion & Micro-interaction

Hover changes background only, immediately. Popups fade in (WPF default). No other animation.

## Voice & Content Strategy

- Plain words, sentence case: "Open SPICE console", "Shut down", "Roll back to latest snapshot".
- Buttons name the outcome; never "OK" for a choice. Key caps show the shortcut beside the action.
- Errors say what failed and what to do next, naming the exact thing (an address, a port, a node), never only a code.
- Terms: cluster, node, VM, snapshot, console. Not "server" for a node, not "machine" for a VM.

## Components

- **Accent button**: the one main action per view (Open SPICE console, Connect). Filled `primary`, `on-primary` text.
- **Command button**: bordered neutral action in the inspector; hover lifts to `surface1`. Key cap on the right.
- **Danger action**: `red` text and key cap on the panel surface, pinned last (Force stop).
- **VM row**: OS badge, name + detail line, address (monospace), notes, snapshots, status, per-row Connect/Start.
- **Node band**: `surface1` strip, 4px accent bar at its left edge, name bold, "n/m running" right-aligned.
- **Chip**: pill filters (All, Running, Stopped) and toggles (IPv6, Group by node); selected = filled accent.
- **Popup menu**: Settings and Sort menus; flat rows, separators, disabled rows dimmed.
- **Dialog**: `base` background, 3px `mauve` bar on top (`yellow` for the password prompt), field labels 11px `subtext0` in capitals above inputs, inputs `surface0` with `surface1` border. Buttons bottom right: the main one `blue` with `on-blue` text, then the others `surface1`; Cancel last.
- **Inspector choice row** (Notes, Monitor): label in `subtext0`, value box on `base` with a `surface1` border and a chevron, opening a popup menu.
- **Problem dialog** (console address unreachable): what was attempted, the address in monospace bold, the problem in `subtext0`, then what to do; the main button is the fix.

## Mac

Everything above holds unless this section says otherwise. In code: `IS_MAC`, `MacVmList`, `RoundButton`,
`SegmentedControl`, `SlimScrollbar`.

- **Window**: the sidebar runs to the top, under the close button; no title text. Sidebar and inspector `mantle`, page `base`, 1px `surface0` lines between them, no card border.
- **VM list**: each node's VMs form one rounded group (`surface0`; `mantle` in light themes) with thin lines between rows. The node's name is plain text above it. A dot replaces the OS badge, and the OS is named in the detail line. No column headings: the Sort menu does that.
- **Accent**: the selected row is tinted with 24% accent. Only its Connect button is filled; the other rows' buttons are neutral. Text on the tint goes through `legible()`.
- **Filter**: All / Running / Stopped is one segmented control beside the search box. It moves to the list's own row when the window is narrow.
- **Buttons** are drawn rounded and without borders, in dialogs too: macOS ignores the colours given to Tk's own buttons.
- **Shortcuts** are written the Mac way (⌘F, ⇧⌘S) without key caps. The single letters still work.
- **Fonts**: the system font and Menlo.
- **Not shown**: choices that do nothing there. `.desktop` files are for Linux, and the monitor choice needs our own viewer (`can_pick_monitor()`).
- **App icon** (all platforms): a white monitor with a blue screen on a graphite tile. It is the one place with gradients.

## Do's and Don'ts

- Do use theme slots in code; never a raw hex in a component.
- Do build every UI change in both apps in the same commit, and screenshot both (`tools/screenshots/run.sh`). A change to the Mac look alone stays on the Mac.
- Do keep one accent-filled control per view.
- Do keep text at 4.5:1 or more in every theme; new text uses a slot the contrast rule covers.
- Don't add gradients, glass/blur, or shadows beyond the popup shadow.
- Don't use emoji as icons; icons are line glyphs (`LineIcon` / `Icon*` paths), the same set on both platforms.
- Don't add a third font weight or a new font family.
- Don't let text clip: shorten labels or drop columns instead.
