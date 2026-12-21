# Publishing a project to the launcher

## 1. Publish a release with a zip

For each project, create a GitHub release and attach the build as a `.zip`. A single `.exe` also works for small tools.

- The tag is the version, for example `v1.2.0`. Any text works; it is compared exactly.
- The zip can have the files at the top level or inside one folder. A single wrapping folder is removed on install.
- Use the same asset name every time, or set `asset` in the catalog to a pattern that matches it (for example `Misfire-*-win64.zip`).
- Draft releases are ignored. Pre-releases are ignored unless the project sets `"prerelease": true` or the player turns on "Include pre-releases".
- GitHub records a SHA-256 for each uploaded file and the launcher checks the download against it. If it is missing, the launcher looks for a `<asset>.sha256` or `SHA256SUMS.txt` asset in the same release. With neither, it installs anyway and the project page shows "None published".

## 2. Add the project to `catalog.json`

```json
{
  "id": "misfire",
  "name": "Misfire",
  "kind": "game",
  "tagline": "One line shown on the card.",
  "description": "A longer description shown on the project page.",
  "accent": "#E5384F",
  "repo": "Eoinknd16/misfire",
  "asset": "Misfire-*-win64.zip",
  "exe": "Misfire.exe",
  "preserve": ["config.ini"],
  "icon": "https://example.com/icon.png",
  "banner": "https://example.com/banner.png",
  "website": "https://clashpointgames.com",
  "steam": "https://store.steampowered.com/app/0000000",
  "badge": "Beta",
  "comingSoon": false
}
```

| Field | Required | Meaning |
| --- | --- | --- |
| `id` | yes | Lower-case letters, digits, `.`, `_`, `-`. Used as the install folder name. Don't change it later or the launcher treats it as a new project. |
| `name` | yes | Display name. |
| `kind` | no | `game`, `app` or `tool`. Controls the Games / Apps filter and the label. Default `app`. |
| `tagline`, `description` | no | Card text and project page text. |
| `accent` | no | `#RRGGBB`. Colours the generated artwork and the Install and Update buttons. |
| `repo` | one of | `owner/name` of the GitHub repository whose releases hold the builds. |
| `manifest` | one of | URL of an update manifest instead of GitHub (see below). |
| `asset` | no | Pattern for the file to download, `*` and `?` allowed. Default: the first `.zip`, otherwise the first `.exe`. |
| `exe` | no | Path of the program to start, relative to the install folder. If omitted, the launcher uses the only `.exe` at the top level, ignoring crash handlers and uninstallers. If it can't decide it asks for this field. |
| `args` | no | Command line arguments used when starting the program. |
| `preserve` | no | Files or folders copied from the old version into the new one on update. Most games keep saves in AppData or Documents and don't need this. |
| `icon`, `banner` | no | `http(s)` image links. Without them the launcher draws artwork from the id and accent. |
| `website`, `steam` | no | Adds buttons on the project page. |
| `badge` | no | Small label on the card, for example `Beta`. |
| `comingSoon` | no | Shows a disabled "Coming soon" card until the flag is removed. No release checks are made while it is set. |
| `prerelease` | no | Follow pre-releases for this project. |

Entries with a bad id, a bad `exe` path, or no `repo` or `manifest` (unless `comingSoon`) are skipped, and the reason is written to the launcher log.

## 3. How the launcher decides an update is available

An update is offered when the newest release's tag differs from the installed tag, or when the tag is the same but the asset's SHA-256 has changed (a re-uploaded build). A tag that differs because a release was pulled back also counts, so the launcher can roll players back.

Checks use GitHub's conditional requests, so a repeat check that finds nothing new doesn't count against the hourly limit of 60 requests per IP address. Players can add a GitHub token in Settings to raise the limit or to install from private repositories.

## 4. Hosting somewhere other than GitHub

Set `"manifest": "https://example.com/myapp/latest.json"` instead of `repo`. The file looks like this:

```json
{
  "version": "2.0.0",
  "url": "myapp-2.0.0.zip",
  "sha256": "0123abcd...64 hex characters...",
  "size": 12345678,
  "notes": "What changed.",
  "published": "2026-12-20T10:00:00Z"
}
```

`url` can be relative to the manifest. `sha256`, `size`, `notes` and `published` are optional but recommended.

## 5. What happens during an install or update

1. The file downloads to `Downloads\` and is hashed as it arrives. A wrong hash deletes it and stops.
2. It unpacks to a temporary folder inside the project folder. Entries that would land outside that folder reject the whole download.
3. The program file is located.
4. The temporary folder is renamed to `<id>\<tag>`, files listed in `preserve` are copied across, and the launcher records the new version.
5. Older version folders are removed. Anything still in use is cleaned up the next time the launcher starts.

If the program is running, Install, Update and Uninstall are refused until it is closed.
