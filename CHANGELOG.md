# Changelog

All notable changes to Collaboration Project Updater. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/); headings match the release tags without the `v`.

Write each change once, under `[Unreleased]`. When tagging, rename `[Unreleased]` to the tag's version and date and add a new empty `[Unreleased]` above it. A stable release's notes automatically include the sections of its pre-releases (`.github/changelog-notes.sh`).

## [Unreleased]

## [1.4.0-alpha.2] - 2026-12-30

### Changed
- After mod operations, the desktop app and interactive CLI inspect affected folders locally without fetching again. Manual refresh still checks every mod.

## [1.4.0-alpha.1] - 2026-12-29

### Fixed
- Keep the original mod if cloning, listing branches or selecting the game branch fails. Report leftover conversion folders separately.
- Show Git comparison errors in the desktop app and return a failing exit code from the update command when verification fails.
- Preserve complete repository lists when GitHub pagination fails.
- Keep scan results tied to the selected Mods folder when switching folders during a refresh.

## [1.3.1] - 2026-12-23

### Added
- Browse desktop release history in Changelog and review changes before updating.

### Changed
- Desktop mod lists show FCP-Tools and ESCP-Tools first in their categories with a Core badge.

## [1.3.0] - 2026-12-22

### Changed
- FIP Workshop mods now display up to three per row as the window widens.

### Fixed
- Install new shows scan progress while checking for available mods instead of reporting that all mods are installed.
- Manual app update checks now request fresh release information from GitHub. Failed checks keep the last successful result and show a retry message in the desktop app.

## [1.3.0-betas.1-3] - 2026-12-20

### Added
- Added Vegas amber theme
- Added Capital as the default desktop theme with a Fallout 3 wallpaper and frosted panels. Select Classic in Settings to restore the original solid dark theme.

### Fixed
- Cloning and updating private GitHub repositories over HTTPS now uses the configured GitHub token, including for submodules.
- Fixed a crash when leaving Installed Mods while Git output was arriving.
- The Linux desktop app now prefers native Wayland when available. Set `FCP_FORCE_X11=1` to use X11 or XWayland.
- Ability to browse Fallout Immersion Project (FIP) mods in the desktop installer and open their Workshop pages in a browser or the Steam client.

### Changed
- Upgraded the desktop app and CLI to .NET 11 and updated their dependencies. Building from source now requires the .NET 11 SDK.

## [1.2.0] - 2026-12-14

### Added
- Desktop install cards mark `fcp-optional` mods as **Optional**. Select all recommended now lets you choose which optional mods to include.
- Desktop install cards show a **New** badge for repositories created in the past 30 days or marked with the `fcp-new` GitHub topic.

## [1.2.0-beta.1] - 2026-12-13

### Added
- The desktop Attribution page lists the updater developer, FCP core team and offline licences for direct dependencies and bundled fonts.
- Collapse the desktop sidebar to icons or hide the mod details pane to give the Installed Mods table more room. The app remembers whether the sidebar, mod details and Git output are collapsed between launches.

### Changed
- The desktop app now groups navigation into Library and Application, highlights the active page, and uses count badges, rounded cards and softer borders.
- The mod details pane automatically hides in narrow windows. Reopening it temporarily collapses the sidebar.

## [1.1.1] - 2026-12-13

### Added
- Open installed mod folders and GitHub repositories from the interactive CLI. The desktop Installed Mods table now has a folder button beside GitHub.

## [1.1.0] - 2026-11-30

### Changed
- The Updates and Settings pages now use the full width of the window.
- Installing and migrating mods now run in parallel too, using the same parallel setting as updates (desktop app and CLI).

## [1.0.1] - 2026-11-28

### Added
- Release notes webhook for the Discord

## [1.0.0] - 2026-11-27

First stable release of Collaboration Project Updater, the desktop app and the command-line (CLI) app. No changes since 1.0.0-beta.2; the notes below cover everything since 0.4.2.

## [1.0.0-beta.2] - 2026-11-27

### Changed
- Updates now run in parallel from 2 mods (was 3 or more).
- The parallel updates limit is now your CPU's thread count, up to 16 (was a fixed 8). Applies to the Settings page, `settings set update-parallelism` and `update -j`.

## [1.0.0-beta.1] - 2026-11-27

First release since 0.4.2. The app is now called Collaboration Project Updater and comes as a desktop app as well as the command-line (CLI) app.

### Added
- Desktop app (GUI) for Windows and Linux: Installed mods table with status, updates and branch/commit pickers; Install and Migrate pages; Versions page; Settings page; live git output. Download `CollabProjectUpdater-win-x64-Setup.exe` (or the portable zip) on Windows, `CollabProjectUpdater-x86_64.AppImage` on Linux.
- In-app updates: the desktop app downloads and installs new versions itself (**Update now** on the Updates page). The Updates page also shows the release notes and has switches for checking on launch and including pre-releases.
- Elder Scrolls Collaboration Project (ESCP) mods, next to FCP. Mods are grouped by project, each project can be turned off (Settings page, or `settings set category.<id>.enabled false`), and "Select all recommended" works per project.
- Game-version branches: when a mod has a `rimworld-X.Y` branch for your RimWorld version (read from `Version.txt`, or set with `settings set game-version`), installs use it, and mods on the wrong branch are flagged and can be switched. `update --allow-mainline` updates them anyway.
- Updates of 3 or more mods run in parallel (default 4 at a time, up to 8): Settings page, `settings set update-parallelism`, or `update -j`.
- Saved settings, shared by the CLI and the desktop app: Mods folder, GitHub token, update checks. The CLI has a `settings` command (`settings set|unset <key> [value]`) and a settings menu.
- `--github-token <token>` for a single run. Token order: `--github-token`, then `GITHUB_TOKEN`, then the saved token. A token also lets the app see the organisation's private repositories.
- Git location setting for a Git that isn't on PATH; on Windows the usual Git for Windows folders are found automatically.
- The CLI shows a one-time notice that the desktop app exists.

### Changed
- Renamed from FCP Mod Manager to Collaboration Project Updater. The CLI is now `CollabProjectUpdater-CLI` (`CollabProjectUpdater-CLI-<platform>-selfcontained` downloads) and the updater scripts are `update-collab-project-updater.sh`/`.bat`. The old `update-fcp-mod-manager.*` scripts can't find the new release: download the new script into your old folder once and run it; it installs the renamed CLI there and removes the old files.
- `-d|--directory` now overrides the saved Mods folder for that run, and a folder you pick is remembered.
- Clearer warning when Git isn't found at startup.

### Removed
- The framework-dependent CLI downloads (`FCPModUpdater-win-x64.zip` / `-linux-x64.tar.gz`); use the self-contained ones.

### Fixed
- Leftover folders of removed git submodules no longer make a mod show as modified.

---

Versions before 1.0 (the CLI only) are listed on the [GitHub Releases page](https://github.com/FalloutCollaborationProject/FCP-Mod-Updater/releases).
