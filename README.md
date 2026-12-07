# Star Citizen org overlay

The Windows overlay app for the org: org comms, voice, and the ArmorEx Members Portal, in a see-through window on top
of Star Citizen.

The Discord bot it talks to lives in its own repository:
[sielski666/StarCitizen-Discord-OrgBot](https://github.com/sielski666/StarCitizen-Discord-OrgBot). The **Portal** tab works
without the bot; comms, voice and the rest need a member signed in to the bot.

**New here? Read the [features guide](docs/FEATURES.md)** for setup, sign-in and how every feature works.

## Download

Members just need `OrgBotOverlay.exe` (one file, no install, .NET not needed). Get it from the
[latest release](https://github.com/sielski666/StarCitizen-Overlay/releases/latest), unzip it into a folder you own, run
it, and sign in with the bot address `starcitizen-discord-orgbot.fly.dev`. It keeps itself up to date.

## What it does

A see-through window that sits on top of Star Citizen, styled like a comms handset, with its tabs in a slim row across
the top. Run the game in **Borderless** mode, or the game draws over it.

- **Comms:** read a channel live and reply. Replies appear in Discord under your own name. ☰, the channel name or
  **Ctrl+K** slides out the channel drawer: **Unread** first, then **Recent** (channels with the newest messages, with how long ago), then **All channels** by
  category, with a search box (type, Enter). @mentions always pop up (on the island too) with a chime.
  Inside the overlay, pop-ups drop down from the middle of the top bezel as the same island you see while it is hidden. Press 🔔 on a channel to ring for every new message there (and pop up when you aren't looking at it); other channels are only counted (badges, and the number on the
  island, with a red @ count for mentions). Mentions and 🔔 channels have different sounds. The footer (and the tray menu) has SOUND: mute 🔔 channel sounds (mentions still ring), mute ALL, and POP for how long pop-ups stay; the tray also has
  "Mute 🔔 channel sounds" (mentions still ring), "Mute all sounds", and buttons to hear each sound.
- **Voice:** who is in which voice channel, with mute and deafen. **JOIN** moves you there if you're already in voice
  (the bot needs **Move Members**), otherwise it opens the channel in your Discord app. Audio stays in Discord.
- **Jobs:** open jobs and events, with Join and Leave buttons. *Switched off in the overlay for now*
  (`MainViewModel.JobsTabEnabled`); jobs still work in Discord.
- **Me:** your level and progress, Org Credits, reputation, IOUs owed to you, stocks, and the org treasury. *Switched off
  in the overlay for now* (`MainViewModel.MeTabEnabled`). **⏻** in the header signs out.
- **Portal:** the org's members website (the [ArmorEx Members Portal](https://armorex.org/members/) by default) in its own
  window on top of the game, sized to the website's width and most of the screen's height the first time (then wherever you leave it; **▢** or a
  double-click on its title bar fills the screen). It **works without the bot**: no sign-in to the overlay, just **Login with Discord** on the
  site, which is remembered next time. It uses Microsoft Edge WebView2, which is built into Windows 10 and 11, and
  **Open in my browser** is always there as a fallback. Change `PortalName` and `PortalUrl` in `settings.json` for
  another site (https only), or empty `PortalUrl` to hide the tab. The portal window hides with F9 and auto-hide.
  The whole site is forced into **the overlay's look**: the page sits in the overlay's inset screen with teal corner
  brackets, menus look like the overlay's tabs, small headings are mono labels, and cards, buttons, inputs, tables and
  pop-ups use the overlay's colours (`Platform/PortalTheme.css`, which also sets the members portal app's own colour
  settings). `Platform/PortalTheme.js` then recolours anything the site's scripts colour in, including pages that load
  after you log in: white and grey panels go dark, blue and purple go teal, dark text goes light. Only inside the portal
  window and only on the portal's own site: Discord's login pages and the real website are untouched. **◐** in the portal's title bar switches to the website's own design and
  back (remembered as `PortalTheme` in `settings.json`). If the page stays black or white, **⚠** switches to safe
  mode (WebView2 without the graphics card, `PortalSafeRendering`) and reopens the portal. Problems show in the window
  with **Try again** and **Open in my browser**, and are logged to `%LOCALAPPDATA%\OrgBotOverlay\portal.log`.
- **F10** switches between *click-through* (the mouse goes to the game) and *interactive* (use the overlay). Drag the
  header to move it, the corner to resize it, and **GLASS − / +** to make it more or less see-through.
- **F9** hides or shows the whole overlay. While it's hidden a small **island** stays on screen (top middle at first): it shows the link light and
  unread count, grows into a card for every new message as it comes in, can be dragged anywhere, and a click brings the overlay back. Turn it off with
  **Island while hidden** in the tray menu.
- **Updates itself:** a little after it starts (and every 6 hours), the overlay looks for a newer version, downloads it
  in the background and swaps it in. **Update … ready: restart** in the footer (and the tray menu) starts the new
  version; otherwise it's used from the next start. The version is shown in the footer. `AutoUpdate` in `settings.json`
  switches this off. Keep the exe in a folder of your own (for example `C:\OrgBotOverlay`), not in Program Files, so it
  can replace itself.
- **Tray icon:** while the overlay runs, its icon sits in the system tray (by the clock). Click it to hide or show the
  overlay, like F9; right-click for **Members Portal** and **Quit**. The app has its own icon in the taskbar and Alt-Tab too.
- **Auto-hide:** while Star Citizen is running, the overlay hides when you alt-tab to another program and comes back when
  you return to the game. When the game isn't running it stays on the desktop. The keys (`ToggleKey`, `HideKey`, as
  Windows virtual-key codes), `AutoHide` and `GameProcess` can be changed in `settings.json`.
- The game must be in **Borderless** (or Windowed) mode. In exclusive Fullscreen nothing can draw on top of it.
- Tabs for features the org has switched off are hidden, and appear as soon as an admin switches them on.

**Sign-in:** enter the bot's address and press **Sign in with Discord**. The browser opens, you approve, and the overlay
remembers you for 7 days. If something goes wrong in the browser, the overlay shows why, and **Try again** (or
**Cancel sign-in**) works straight away: no need to restart the overlay. The token is stored encrypted for your Windows user, in `%APPDATA%\OrgBotOverlay\settings.json`.
For sign-in to work, the bot needs `Auth:ClientId`, `Auth:ClientSecret` and `Auth:RedirectUri` set, and it must be reachable
from members' PCs (`Urls`, normally behind HTTPS). Step by step: the bot's repository, [StarCitizen-Discord-OrgBot](https://github.com/sielski666/StarCitizen-Discord-OrgBot) (`docs/START-HERE.md`, `docs/FLY.md`).


## Build

```powershell
.\publish.ps1            # makes out\OrgBotOverlay.exe and OrgBotOverlay-win-x64.zip
```

```bash
./publish.sh             # the same from Linux or macOS (cross-builds the Windows exe)
```

That makes one `OrgBotOverlay.exe` that runs without .NET installed. Everything that isn't drawing (the API client,
sign-in, the live feed with automatic reconnects, and the overlay's state) lives in `src/OrgBot.Overlay.Client`.

## Releasing a new version

On GitHub: **Actions** → **Overlay - release** → **Run workflow**, type the version (for example `1.0.1`, higher than
the last one) → **Run workflow**. Or push a tag: `git tag v1.0.1 && git push origin v1.0.1`.

The workflow tests and builds `OrgBotOverlay.exe` with that version number and publishes it as
a GitHub Release. Running overlays pick it up within 6 hours, or on their next start. Members' overlays can only read
releases of a **public** repository.

## Layout

| Folder | What |
|---|---|
| `src/OrgBot.Overlay` | The Avalonia app: windows, views, the portal window and its theme (`Platform/PortalTheme.css`, `.js`) |
| `src/OrgBot.Overlay.Client` | The bot's API, sign-in, live feed, settings and the overlay's state (no UI) |
| `tests/OrgBot.Overlay.Tests` | Tests for the client, settings, and the portal theme |

## Tests

```bash
dotnet test
```
