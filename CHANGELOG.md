# Changelog
All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](http://keepachangelog.com/en/1.0.0/).
The section of a version is used as description of its GitHub release (see [DevTools/README.md](DevTools/README.md)).

## [Unreleased]
### Changed
- The page https://digglesmods.github.io/DigglesModManager/ is updated by the release workflow (version, download, versions of the included mods).

## [v1.5.0] - 2026-12-14
### Added
- Version requirements in the config.json of a mod (#57):
  - `modManagerVersion`: the mod can only be activated with a matching mod manager version.
  - `dependencies[].version`: the user is warned if the installed version of a dependency does not match.
  - `incompatibilities[].version`: an incompatibility only applies to the given versions of the other mod.
  - The ranges use the npm/semver notation known from Fabric (`>=1.6`, `>=1.6 <2.0`, `^1.6`, `~1.6`, `1.6.x`, `*`, `||`).
- Unit tests for the patch logic (DigglesModManager.Tests), run by the build workflow.
- The release package contains the mod [EnginePatch](https://github.com/DigglesMods/EnginePatch), a base mod that lets
  other mods change engine values while the game starts.

### Changed
- Hidden files and directories of the mods (like `.gitignore`) are not part of the release package anymore.
- The release package contains BugFix v1.6.2, which fixes babies not working together with other mods that add events (the game has room for only 128 event names, see DigglesMods/BugFix#52), Recycling v0.6, which no longer uses own events, and Barrow v1.5, which can change the number of wheelbarrow slots (with EnginePatch).
- RevisedPlanner is taken from the latest release of its author [saibantes](https://github.com/saibantes/Wiggles.RevisedPlanner.mod) (v0.4.0).

## [v1.4.0] - 2026-11-29
### Added
- Mods can declare dependencies on other mods in their config.json: required mods are activated automatically and are
  always applied first (#41).
- Mods can declare incompatibilities with other mods: either they cannot be active at the same time, or the user is warned.
- Usage on Linux with Wine, Lutris or Steam/Proton is described in the README (#48).

### Changed
- Updated to .NET 10. The DigglesModManager.exe is self-contained: no .NET runtime has to be installed, and the
  Newtonsoft.Json.dll is not needed anymore (it can be deleted when updating).
- Windows 10 (version 1607 or newer) or Windows 11 is required now. On older Windows versions (XP, Vista, 7, 8.1),
  version 1.3.1 can still be used.
- The arrow buttons use images instead of special characters, which were missing under Wine (#48).
- The restore file (restore.dm) stores paths relative to the game directory, so a moved or copied game directory can
  still be restored. Restore files of older versions are still supported.
- The active mods keep their order after a restart. This is the order in which the mods are applied.
- The log file is now diggles-mod-manager.log (written with log4net) instead of diggles-mod-manager-errors.log
  (the old file can be deleted). It is rotated at 5 MB, only one backup (diggles-mod-manager.1.log) is kept (#54).
- The log lists each "Let's Mod" with the version and the active mods in their order, and also logs (#54):
  - a warning if a text that a mod wants to change is not found,
  - a warning if a game file that a mod wants to change (change_ file) is not found,
  - an info if a mod replaces a file that was already changed by another mod,
  - all unexpected errors with their stack trace.
- The game directory is also found if the mod manager is started from another working directory.

### Fixed
- Umlauts and other special characters in game files were destroyed by the unreleased .NET 6 version.
- Mod config files in ANSI encoding are read correctly.
- Directories created by mods are removed when the mods are deactivated.
- A CHANGELOG.md in the root directory of a mod is not copied into the game directory anymore.
- An unexpected error during "Let's Mod" is shown and the buttons are enabled again (instead of keeping the mod
  manager in the modding state).
- The mod manager does not crash anymore if the config.json of a mod has no description.

### Included mods
- RevisedPlanner was added to the release package.

## [v1.3.1] - 2021-01-12
### Fixed
- Mod settings were not read correctly (thanks to Voidheartd for the report).
- The new version was not shown.

## [v1.3.0] - 2021-01-11
### Changed
- The user interface was changed: the lists show icons, mods can show messages to inform the user (e.g. about
  incompatibilities), and a description box shows the selected mod.
- Mods that change textures work correctly with the English and Polish game version.
- Newtonsoft.Json updated.
- Czech language supported.

### Fixed
- A wrong warning about an $ifend.

### Included mods
- ElfPatch and Recycling added; Czech and Russian support for many mods.

## [v1.2.1] - 2020-05-12
### Added
- Mod settings with drop-down menus (see ChangeCampaignClan).
- Mod configs can define optional data directories, which are used only with certain settings or installed mods.
- Files that are added or replaced by mods can contain mod variables.
- Polish and Russian support.
- Installation directories with a Diggles.exe are supported.
- Errors and warnings of the "Let's Mod" process are logged in diggles-mod-manager-errors.log.

### Changed
- The min and max values of integer mod settings are considered.
- Improved stability of the "Let's Mod" process and a more accurate progress bar.

### Fixed
- The mod settings window of mods with more than 7 settings.

### Included mods
- MushroomSettings added; optional HD mod: https://github.com/DigglesMods/DigglesHDmod/releases

## [v1.1.0] - 2019-03-12
### Added
- Support for the Polish game version and Polish translations (thanks to Saguro and shrike82).

### Included mods
- ChangeCampaignClan added; bugfixes of PowerPotion and ChangeGameSettings.

## [v1.0.0] - 2018-07-26
### Changed
- New design with support for different languages and links to the wiki with the mod descriptions.
- Compatible with Windows XP.
- Support for the Polish game version.
- Almost all file formats changed to JSON (mods in the old format are not supported anymore).

### Fixed
- Mod settings are used correctly in all cases.

Older versions: see https://github.com/DigglesMods/DigglesModManager/releases
