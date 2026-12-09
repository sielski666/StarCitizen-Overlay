# OrgBot Overlay – Features & How It Works

The Windows overlay for the org: Discord comms, voice, jobs and the members portal, in a see-through window on top of Star Citizen. It talks to the org's Discord bot, [StarCitizen-Discord-OrgBot](https://github.com/sielski666/StarCitizen-Discord-OrgBot).

## Getting started

The overlay is one Windows program, `OrgBotOverlay.exe`. It signs you in with your Discord account and keeps itself up to date.

1. Download `OrgBotOverlay-win-x64.zip` from the [latest release](https://github.com/sielski666/StarCitizen-Overlay/releases/latest) and unzip it into a folder you own, such as Documents or Desktop. The program updates itself by writing next to its own file, so avoid Program Files.
2. Run `OrgBotOverlay.exe`. Windows may warn you first, because the program isn't signed yet; see **Windows warnings** below.
3. In the **Bot address** box, enter `starcitizen-discord-orgbot.fly.dev`, then press **Sign in with Discord**. You only need to enter the address once; the overlay remembers it.
4. Your browser opens Discord's sign-in page. Approve it, then switch back to the overlay: it connects on its own.
5. You can only sign in if you're a member of the Discord server the bot is in. Anyone else is turned away at sign-in.

### Windows warnings

The overlay isn't code-signed yet. Signing through the SignPath Foundation's free programme for open-source projects is being set up (see [Code signing](#code-signing)), but until then Windows treats it as an app from an unknown publisher, and you may see one of two things.

- **A blue "Windows protected your PC" box (SmartScreen).** Click **More info**, then **Run anyway**. You usually only see this the first time: updates the overlay installs itself don't normally trigger it again.
- **"Smart App Control blocked an app" (Windows 11).** Smart App Control has no Run anyway button: it blocks unsigned apps outright. The only way past it is to turn it off in **Windows Security → App & browser control → Smart App Control settings**. Be aware that on many Windows 11 builds you can't turn Smart App Control back on afterwards without resetting Windows, so decide whether that's acceptable to you. Once the overlay is signed, this block goes away.

If you'd rather not lower either setting, wait for the signed release.

### Updates

- The overlay checks for a new version 20 seconds after it starts, then every 30 minutes, and downloads it in the background.
- When it's ready, the footer shows **Update x.y.z ready: restart**, the tray menu has the same item, and the hidden island shows a cyan arrow. Click any of them to restart into the new version.
- To check straight away, right-click the tray icon and choose **Check for updates**. The footer reports "Up to date", "Downloading…" or a problem.

## The overlay at a glance

The overlay is a see-through panel that sits over Star Citizen. By default it shows only while the game is running and in front, so it stays out of the way the rest of the time.

| Control | What it does |
| --- | --- |
| F9 | Hides or shows the overlay. If the overlay is off screen for any reason, F9 brings it back. |
| F10 | Switches between click-through mode (clicks go to the game) and interactive mode (you can click and type in the overlay). |
| Tray icon | Right-click for settings: pop-up time, sounds and mutes, auto-hide, check for updates, sign out and quit. |
| Island | A small pill at the top of the screen that shows while the overlay is hidden. Click it to bring the overlay back. |

### How it decides when to show

- **Auto-hide** (on by default): the overlay hides when you switch away from Star Citizen and comes back when the game is in front again.
- If you press F9 to show the overlay while the game isn't in front, it stays up until you hide it again. Clicking elsewhere no longer makes it vanish for good.
- When the overlay is hidden, the island takes over: it shows unread and mention counts, update notices and pop-up notifications.

### Tabs

The top of the panel has tabs for COMMS, VOICE, JOBS, ME, PORTAL, UEX and ERKUL. Comms is where you'll spend most of your time; the other tabs are covered further down.

## Comms: reading and sending messages

The Comms tab lets you read and post in your org's Discord text channels without leaving the game. Messages go both ways: anything said in Discord appears here, and anything you send from here appears in Discord under your name.

### Picking a channel

Open the channel drawer with the ☰ button at the top left of the Comms tab (or Ctrl+K). It has three lists:

| List | Shows |
| --- | --- |
| UNREAD | Channels with messages you haven't seen yet, busiest first. |
| RECENT | Channels you've opened lately. Clear one with its ✕, or the whole list with CLEAR. |
| ALL | Every text channel you can see in Discord, grouped by category. |

Type in the search box at the top to filter by name. **Ctrl+K** jumps straight to the search box from anywhere in the overlay.

### Badges

- A grey number next to a channel is its unread count.
- A red **@N** means someone mentioned you (or a role you have, or @everyone) in that channel. The island shows the same red count across all channels.
- Opening a channel clears both.

### Sending

- Make sure the overlay is interactive (F10), click the message box at the bottom, type, and press Enter.
- Your message is posted through the bot, but Discord and the overlay both show it as coming from you, with your name and avatar.
- You can only post where you're allowed to post in Discord. The bot checks your real permissions for every channel.

### Mentioning someone

Type **@** followed by the start of a name. A list of matching members in that channel pops up; prefix matches come first. Use the arrow keys and Enter or Tab to pick one, or click it. Esc closes the list. The name turns into a real Discord mention when the message is sent, so the person gets pinged in Discord and in their own overlay.

## Notifications: the island, the bell and sounds

The overlay only interrupts you for things that matter: mentions always pop up, bell channels make a sound, and everything else is just counted.

### The island

The island is the pill at the top centre of the screen. While the overlay is hidden it shows your unread count, your red @ mention count, and a cyan arrow when an update is ready. When a notification arrives it drops a larger card below the notch with the sender, the channel and the message. Click the card (or its OPEN chip) to jump straight to that channel; click its small ✕ to dismiss it if it's in the way.

### What happens when a message arrives

| Message | Pop-up card | Sound | Counted |
| --- | --- | --- | --- |
| Mentions you, a role you have, or @everyone | Yes | Mention sound | Unread + red @ |
| In a channel with the bell on | Yes, unless you're already reading that channel | Bell sound | Unread |
| In a bell channel you're reading right now | No | Bell sound | No |
| Any other channel | No | No | Unread |
| Sent by you from the overlay | No | No | No |
| Sent by you from Discord | No | No | Unread |

Your own mentions of yourself count too, which is handy for testing on your own.

### The bell

Each channel in the drawer has a bell. Turn it on for channels you always want to hear about, such as ops or alerts. It's stored on your PC, so each member chooses their own.

### Pop-up time

The **POP** button in the footer (also in the tray menu) sets how long a card stays up: 5, 8, 12, 20 or 30 seconds. The default is 8.

### Sounds and muting

There are two soft, built-in sounds: a brighter one for mentions and a gentler one for bell channels. You can play each from the tray menu to hear them. The footer's SOUND controls, and the tray, offer two mutes:

- **Mute bell sounds**: bell channels go quiet, but mentions still ring.
- **Mute all**: no sounds at all. Pop-ups and counts still work.

## Voice

The VOICE tab shows who's on comms in each voice channel and lets you move between channels. The overlay doesn't carry audio: you still talk and listen through Discord.

- **WHO'S ON COMMS** lists every voice channel with people in it, their names, and whether they're muted or deafened.
- **JOIN** moves you straight into that channel if you're already connected to voice somewhere in the server. If you aren't in voice, it opens the channel in Discord so you can connect there. **You have to be in a voice channel already before the overlay can move you.** Discord doesn't let any bot connect someone to voice; it can only move people who are already connected. So the first time each session, join any voice channel in the Discord app. From then on, JOIN in the overlay takes you straight to any other channel with no Discord window.
- **CONNECTED** marks the channel you're in. **LEAVE** next to it disconnects you from voice.
- JOIN and LEAVE only work if the bot has the **Move Members** permission. Without it, the button shows a note asking an admin to grant it.

## Jobs, ME, Portal, UEX and Erkul

JOBS and ME show org activity and your own standing. They appear only when your org has switched the matching features on in the bot. PORTAL, UEX and ERKUL are always there and work without signing in to the bot.

| Tab | What it shows |
| --- | --- |
| JOBS | Open jobs and events posted from the Org Menu in Discord, with reward, crew size, time and any requirement. Press the button on a card to sign up, or to drop out if you're already on it. A badge on the tab counts open jobs. |
| ME | Your rank, plus your credits, treasury, IOUs and stocks if your org uses them. Sign out is here too. |
| PORTAL | Shows your org's members website right in the tab: the overlay widens to fit the page, and shrinks back when you go to another tab. ⧉ above the page pops it out into its own window, or open it in your normal browser. It works even without signing in to the bot. F10 (game mode) hides the page so your clicks go to the game; F9 hides it along with the overlay. The portal keeps the site's own layout and colours, with its black backgrounds turned navy to match the overlay. |
| UEX | Opens [UEX](https://uexcorp.space) (commodity prices, trade routes, item and ship prices) right in the tab, like the portal. |
| ERKUL | Opens [Erkul](https://www.erkul.games) (ship loadouts, with DPS and shield numbers) right in the tab, like the portal. |

Each site's window remembers where you left it and keeps you logged in, and F9 hides them along with the overlay. They're also in the tray icon's menu. If a site's login doesn't work in its window, press ↗ to open it in your browser.

Everything here stays in step with Discord: a job posted or filled in Discord updates in the overlay within moments.

## For admins: how it fits together

The overlay talks only to your org's bot, The Operator; the bot talks to Discord. Members never need a Discord bot token or any special Discord setup, just a Discord account in your server.

### How messages flow

- **Discord to overlay:** the bot watches the server and pushes each new message to every connected overlay, along with who it mentions. Each overlay then decides on its own whether to pop up, ring or just count.
- **Overlay to Discord:** the bot posts the message through a channel webhook named after the member, with their avatar, and remembers who really sent it. That way it reads as theirs in Discord and in other overlays.
- **Permissions:** for every channel and every action, the bot checks the member's real Discord permissions. The overlay never shows or posts anywhere the member couldn't in Discord.

### Permissions the bot needs

| Permission | Used for |
| --- | --- |
| View Channels, Read Message History | Listing channels and loading recent messages. |
| Send Messages | Posting jobs and bot messages. |
| Manage Webhooks | Posting overlay messages under the member's name. |
| Connect | Seeing voice channels. |
| Move Members | The JOIN and LEAVE buttons on the VOICE tab. |

The bot's setup health check lists anything missing, including Move Members.

## Troubleshooting

Most problems come down to the overlay being hidden, the game's display mode, or a missing bot permission.

| Problem | Fix |
| --- | --- |
| The overlay has disappeared | Press F9, click the island at the top of the screen, or right-click the tray icon and show it. |
| The overlay doesn't show over the game | Run Star Citizen in Borderless mode. Overlays can't draw over exclusive fullscreen. |
| I can't click or type in the overlay | Press F10 to switch to interactive mode. Press it again to give clicks back to the game. |
| No update has arrived | Right-click the tray icon and choose Check for updates. If the overlay is in Program Files, move it to a folder you own. |
| JOIN only opens Discord | You aren't connected to voice yet: join any voice channel in Discord first. If you are, the bot is missing Move Members. |
| No pop-up for a message | Only mentions and bell channels pop up; other channels are counted. Check the bell on that channel, and that you aren't already reading it. |
| No sound | Check the SOUND controls in the footer for Mute bell sounds or Mute all, and your Windows volume. |
| Can't post in a channel | You don't have Send Messages there in Discord, or the bot is missing Manage Webhooks. |
| Testing on your own | Mention yourself from Discord: it pops up and rings. Messages you send from the overlay stay quiet on purpose. |

## What's new

Every version so far, newest first. The overlay installs these on its own; see **Updates** under Getting started.

| Version | What changed |
| --- | --- |
| 1.3.13 | No more flash of the old Open buttons when switching to PORTAL, UEX or ERKUL: the tab stays empty until the page appears. |
| 1.3.12 | Site tabs open wider (up to 1880, or most of a smaller screen) so UEX's price tables fit. Drag the corner to change it; the overlay remembers. |
| 1.3.11 | PORTAL, UEX and ERKUL glide the overlay open to page size (and back) instead of jumping, and the page appears once it's there. |
| 1.3.10 | Updates work even when GitHub's hourly limit for your internet address is used up (common on a VPN or shared connection): the overlay asks the release page instead. A check that fails now says why, instead of "Up to date". |
| 1.3.9 | PORTAL, UEX and ERKUL show their page right in the tab: the overlay grows to fit it and shrinks back on the other tabs, with no Open button to press. ⧉ pops a page out into its own window, and game mode (F10) hides the page. On COMMS, only the ☰ button opens the channel list now, not the channel name. |
| 1.3.8 | The portal reskin now matches the site 1:1: the site's own boxes, tabs, timeline and tag and button colours, with only its blacks turned navy. Also a newer, code-signed graphics library, ready for signed releases. |
| 1.3.7 | New UEX and ERKUL tabs: open UEX (trade prices and routes) or Erkul (ship fits) in a window on top of the game. Also in the tray menu. |
| 1.3.6 | A new look for the members portal: plain dark navy with blue buttons, flat tables and headers, highlighted rows kept as a soft tint, and the site's own text sizes and menu. |
| 1.3.5 | The portal window always uses the overlay's look; the button that switched to the website's own design is gone. |
| 1.3.4 | Updates keep coming while one is waiting for a restart: a newer release replaces the waiting one. Check for updates always says what it found. |
| 1.3.3 | Scroll bars stay hidden until you scroll or point at them, then fade out, so they no longer sit over the chat. |
| 1.3.2 | Bigger pop-up card on the island, with a small ✕ to close it. |
| 1.3.1 | Fix: the overlay could disappear for good after clicking away from the game. |
| 1.3.0 | Pop-ups use the island at the top of the screen. The island shows a cyan arrow when an update is ready. |
| 1.2.9 | LEAVE button for voice. The island shrinks to fit what it shows. |
| 1.2.8 | Sound controls and mutes in the overlay footer, and softer sounds. |
| 1.2.7 | Bell channels ring for every new message. Softer mention sound. |
| 1.2.6 | Separate sounds for mentions and bell channels, with two mutes. |
| 1.2.5 | New notification rules: mentions and bell channels pop up, everything else is counted. |
| 1.2.4 | Your own Discord messages light up channels. RECENT can be cleared. |
| 1.2.3 | Self-mentions notify, for testing on your own. Red @ marker in the drawer. Update checks every 30 minutes, plus Check for updates in the tray. |
| 1.2.2 | Mentions from Discord notify you. Typing @ pops up a list of names. |
| 1.2.1 | Minimum window size of 540 x 1300 (or the screen, if smaller). |
| 1.2.0 | RECENT sorted by activity, voice JOIN, solid channel drawer at any glass level, animated island. |
| 1.1.2 | Pop-ups for new messages in channels you're not looking at. The island shows whenever the overlay is hidden. |
| 1.1.1 | Fix: the overlay could be dragged too large. |
| 1.1.0 | Channel drawer with UNREAD, RECENT, ALL and search. The island appears while the overlay is hidden. |
| 1.0.1 | Channel list down the side instead of a dropdown. |
| 1.0.0 | First release: comms, voice roster, jobs, ME and the members portal, tray icon, and automatic updates. |

## Code signing

Windows releases are being set up for signing through the [SignPath Foundation](https://signpath.org/)'s free programme for open-source projects. Once it's in place: free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/). The signing policy, including what the overlay connects to, is in [docs/CODE_SIGNING.md](docs/CODE_SIGNING.md).

## For developers

Building, releasing and the code layout are in [docs/DEVELOPING.md](docs/DEVELOPING.md).
