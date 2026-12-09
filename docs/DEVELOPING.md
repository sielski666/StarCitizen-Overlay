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

## Code signing (SignPath)

Releases are signed through the SignPath Foundation (policy: [CODE_SIGNING.md](CODE_SIGNING.md)). The release
workflow signs only when the repository has these settings (**Settings → Secrets and variables → Actions**);
without them it releases unsigned, as before.

| Kind | Name | Value |
| --- | --- | --- |
| Secret | `SIGNPATH_API_TOKEN` | API token of a SignPath CI user that may submit signing requests to the project |
| Variable | `SIGNPATH_ORGANIZATION_ID` | The SignPath organization ID (a GUID) |
| Variable | `SIGNPATH_PROJECT_SLUG` | The project's slug in SignPath |
| Variable | `SIGNPATH_SIGNING_POLICY_SLUG` | Optional. Defaults to `release-signing` |

In SignPath:

1. Connect the project to this GitHub repository (SignPath's GitHub integration), so it accepts artifacts built here.
2. Use [`.signpath/artifact-configuration.xml`](../.signpath/artifact-configuration.xml) as the project's default
   artifact configuration: the uploaded artifact is a zip holding `OrgBotOverlay.exe`, and only the exe is signed.
3. Each release waits up to an hour for the signing request to be approved in SignPath, then attaches the signed exe.

Smart App Control blocks any unsigned file an app loads, not just the exe. Every native DLL the overlay carries is
signed by its maker; Avalonia's `av_libglesv2.dll` is pinned (in `OrgBot.Overlay.csproj`) to a build AvaloniaUI signs,
because Avalonia 11 asks for an older unsigned one. Before adding or updating a package that brings native DLLs,
check they're signed.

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
