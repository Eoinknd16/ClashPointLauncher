# ClashPoint Games Launcher

A small Windows launcher for installing and updating ClashPoint Games projects: games, apps and tools. It reads a list of projects (`catalog.json`), checks each project's GitHub releases, and shows Install, Play or Update on each card.

- One exe, about 180 KB, no installer. It runs on the .NET Framework that comes with Windows 10 and 11.
- Projects install to `%LocalAppData%\ClashPointGames\Apps\<project>\<version>`. The folder can be changed in Settings.
- Updates download first, are checked against a SHA-256 hash, and only replace the old version once everything has unpacked. A failed update leaves the working version in place.
- The launcher updates itself from this repository's releases.
- No bundled third-party code, tracking or downloaded assets. Artwork on the cards is generated, or comes from image links in the catalog.

## Adding a project

Edit `catalog.json` and commit it. Launchers load the list from this repository's `main` branch, so a new entry shows up for everyone within a few minutes and no launcher update is needed. See `docs/PUBLISHING.md` for the fields and for how a project should publish its releases.

## Building

On Windows, run `build.bat`. It uses the C# compiler that ships with Windows, so nothing needs installing. The result is `out\ClashPointGames-Launcher.exe`.

## Releasing a new launcher version

Push a tag such as `v1.0.1`. The workflow in `.github/workflows/release.yml` builds the exe on a Windows runner, writes the version into it, and publishes a release with `ClashPointGames-Launcher.exe` and a `.sha256` file. Running launchers show an "Update launcher" button.

Before the first release, check that the repository name matches `Const.DefaultCatalogUrl` and `Const.DefaultLauncherRepo` in `src/Core.cs`, and the `launcher` block in `catalog.json`. They currently point at `Eoinknd16/ClashPointLauncher`.

## Where things are stored

| What | Where |
| --- | --- |
| Installed programs | `%LocalAppData%\ClashPointGames\Apps` (changeable) |
| Settings, state, log, cached lists | `%LocalAppData%\ClashPointGames\Launcher` |
| Downloads in progress | `%LocalAppData%\ClashPointGames\Downloads` |

## Command line

`ClashPointGames-Launcher.exe --cli list | check | install <id> | update <id> | uninstall <id> | self-check` runs the same engine without the window.

## Tests

`test/run.sh` runs the update engine against a fake GitHub server (needs `mono` and `python3`). It covers install, update, checksum mismatch, unsafe zip paths, ETag caching, rate limits, offline fallback, manifest sources and token downloads. The window itself has no automated tests.

## Source layout

| File | Contents |
| --- | --- |
| `src/Core.cs` | Catalog, release feeds, download, verify, install, state, self-update |
| `src/Cli.cs` | Command line mode |
| `src/Gfx.cs` | Colours, fonts, shapes, generated artwork, logo |
| `src/MainForm.cs` | Window, input, animation clock, actions |
| `src/Pages.cs` | Painting of the sidebar, library, project page, settings |
| `assets/` | App icon (the Nexus icon, taken from the Nexus app repo) and the in-app logo |

## Known limits

- The launcher exe is unsigned, so Windows SmartScreen may warn the first time it's run. Programs it installs are downloaded by the launcher itself and don't carry that warning.
- Only `.zip` and `.exe` downloads are supported. `.7z`, `.msi` and installer-style setups are not.
- The launcher can tell whether a program it started is still running, but not one that was started some other way.
