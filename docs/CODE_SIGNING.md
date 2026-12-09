# Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

Windows releases of the overlay (`OrgBotOverlay.exe`, also inside `OrgBotOverlay-win-x64.zip`) are signed so that
Windows Smart App Control and SmartScreen can check where they came from. The publisher shown by Windows is
**SignPath Foundation**.

## What gets signed

- Only `OrgBotOverlay.exe`, built from this repository's source by the
  [release workflow](../.github/workflows/release.yml) on GitHub-hosted runners. Nothing built anywhere else is
  submitted for signing.
- Every signing request is approved by hand in SignPath before anything is signed.
- Files from other projects that the overlay carries are not signed by this project. They are either signed by their
  own makers (SkiaSharp and HarfBuzzSharp by Microsoft, the Microsoft Edge WebView2 loader by Microsoft) or left out
  of the build (Avalonia's unsigned GPU layer, `av_libglesv2.dll`: the overlay draws on the CPU instead).

## Team roles

| Role | Who |
| --- | --- |
| Committers and reviewers | [sielski666](https://github.com/sielski666) |
| Approvers (approve each signing request) | [sielski666](https://github.com/sielski666) |

All team members use multi-factor authentication on GitHub and SignPath.

## Privacy policy

This program will not transfer any information to other networked systems unless specifically requested by the user
or the person installing or operating it.

What the overlay connects to, and why:

- **Your org's bot server**, at the address you enter on the LINK tab: to sign in with Discord and to show your
  org's channels, messages, voice channels and the features your org has switched on. The bot is run by your org,
  not by this project.
- **Discord**, for the sign-in page and for pictures in messages (avatars, attachments) the bot sends links to.
- **Websites you open** from the PORTAL, UEX and ERKUL tabs (by default armorex.org, uexcorp.space and erkul.games).
  Logins you make on those sites are kept on your PC in the overlay's own browser profile.
- **GitHub** (`api.github.com` and its download servers), to check for and download new versions of the overlay.
  Only the standard request is sent; no personal data.

Settings, including the sign-in token (encrypted for your Windows user), are kept on your PC in the overlay's
settings file and are not sent anywhere else.
