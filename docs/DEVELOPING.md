# Developing the overlay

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
