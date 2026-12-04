[![Build Application](https://github.com/DigglesMods/DigglesModManager/workflows/Build%20Application/badge.svg)](https://github.com/DigglesMods/DigglesModManager/actions?query=workflow%3A%22Build+Application%22)
[![Software License](https://img.shields.io/badge/license-GPL3-brightgreen.svg?style=flat-square)](LICENSE)

# DigglesModManager
This tool helps you to mod the game "Diggles - The Myth of Fenris" (ger: Wiggles).

You want to create a mod? Here some documentation: https://github.com/DigglesMods/DigglesModManager/wiki/Mod-Developing
(changing the game executable: [Binary patches](https://github.com/DigglesMods/DigglesModManager/wiki/Binary-Patches))

## Installation (Windows)
1. Extract the release zip into the game directory (where `Diggles.exe` or `Wiggles.exe` is located), so that
   `DigglesModManager.exe` and the `Mods` directory are next to the game executable.
2. Start `DigglesModManager.exe`, choose your mods and click "Let's Mod".
3. Start the game as usual.

The `DigglesModManager.exe` of the release is self-contained: no .NET runtime has to be installed.
It requires Windows 10 (version 1607 or newer) or Windows 11. On older Windows versions (XP, Vista, 7, 8.1), use
[version 1.3.1](https://github.com/DigglesMods/DigglesModManager/releases/tag/v1.3.1) (without the newer mod versions).
If the game is installed in `C:\Program Files`, the mod manager has to be started as administrator.

## Usage on Linux (Wine, Lutris, Steam/Proton)
The mod manager runs with Wine/Proton, too. As it only changes the game files, it has to run in the same
Wine prefix as the game.

1. Put `DigglesModManager.exe` and the `Mods` directory into the game directory (next to `Wiggles.exe`/`Diggles.exe`).
2. Start the mod manager instead of the game once and click "Let's Mod":
   - **Lutris:** Open the game configuration ("Configure" → "Game options") and set the executable to
     `DigglesModManager.exe` temporarily, or use "Run EXE inside Wine prefix" and select `DigglesModManager.exe`.
   - **Steam/Proton** (game added as non-Steam game): change the target of the shortcut from `Wiggles.exe`
     to `DigglesModManager.exe`, start it, apply the mods and change the target back.
   - **Plain Wine:** `cd` into the game directory and run `wine DigglesModManager.exe`.
3. Start the game as usual.

## Mods that change the game executable
Some mods change `Diggles.exe`/`Wiggles.exe` itself (binary patches, since version 1.5). What you should know:
- Use the mod manager of at least that version. Older versions ignore these changes without a message, so the mod
  only works partly.
- Close the game before you click "Let's Mod". A running game locks its executable.
- The changes are undone by the next "Let's Mod" without the mod. `Diggles.exe_copy` (the backup) and
  `restore-patches.json` in the game directory belong to this, do not delete them while the mod is active.
- If a mod does not fit to your game version, "Let's Mod" stops with an error and the executable stays as it is.
  Nothing is guessed or forced.
- After a game update or Steam "Verify integrity of game files" just click "Let's Mod" again.
- The patched executable is only created on your computer. Virus scanners may check it again, as for any changed file.

## Mod dependencies (for mod developers)
Since version 1.4 a mod can declare other mods it depends on in its `config.json`. The id is the directory name of
the other mod (like in `$if:mod:`):

```json
"dependencies": [
    { "id": "BugFix" },
    { "id": "DigglesHDmod", "required": false }
]
```

- **required** (default): the other mod is activated together with this mod, and deactivating it also deactivates this
  mod (after a confirmation). If it is not installed, this mod cannot be activated.
- **optional** (`"required": false`): nothing is activated, but if the other mod is active, it is applied first.

In both cases the mod manager keeps this mod below the mods it depends on in the list of active mods (this is the order
in which the mods are applied). Older versions of the mod manager ignore the field.

## Mod incompatibilities (for mod developers)
A mod can also declare mods it is not (fully) compatible with. It is enough if one of both mods declares it:

```json
"incompatibilities": [
    { "id": "CommandF9", "reason": { "en": "Both mods change the F9 key.", "de": "Beide Mods ändern die F9-Taste." } },
    { "id": "OtherMod", "type": "warning" }
]
```

- **error** (default): both mods cannot be active at the same time. The mod cannot be activated while the other mod is
  active, and "Let's Mod" is not possible.
- **warning**: both mods can be active, but the user is warned when activating them. Where both mods change the same
  code, the changes of the mod that is higher in the list of active mods win.

The optional `reason` is shown to the user. Older versions of the mod manager ignore the field.

## Binary patches (for mod developers)
A mod can change bytes in game files, mainly in `Diggles.exe`/`Wiggles.exe`, with `binaryPatches` in its `config.json`.
Only the description of the change is distributed, never a changed exe:

```json
"binaryPatches": [
    {
        "id": "mask-blend-256",
        "file": "$gameExe",
        "description": { "en": "Ground mask blend loop: 64x64 -> 256x256" },
        "edits": [
            { "find": "C7 45 DC 00 10 00 00", "replace": "?? ?? ?? 00 00 01 00", "count": 1 }
        ]
    }
]
```

- **id**: unique within the mod, used in the log and in error messages.
- **file**: `$gameExe` (every existing `Diggles.exe`/`Wiggles.exe`, each one is checked and patched separately) or a path
  relative to the game directory. Paths outside of it are rejected.
- **edits**: all edits of a patch are applied or none. `find` is hex bytes, `??` matches any byte. `replace` has to be
  as long as `find`, `??` keeps the byte. `count` is how often `find` has to occur (default 1), all matches are changed.
- Instead of `replace`, an edit can have **replaceFile**: a file of the mod (path relative to the mod directory) whose bytes
  are written where `find` matches, e.g. for a larger block of code. The file may be longer than `find` and is not copied
  into the game directory.
- To make `find` more specific, an edit can limit the search: **section** (e.g. `".text"`) and/or **anchor**, the code around
  the reference to a string of the exe: `{ "string": "ground/Msk_%c%c%c%c01.tga", "before": 0, "after": 1024 }`. The string has
  to occur once and the code has to reference it once (otherwise choose with `"reference": 2`).
- **condition** (optional): like the condition of a directory (`variable` or `mod`). The patch is skipped if it is false,
  e.g. so it is only applied together with the textures it needs: `{ "type": "variable", "id": "GROUND_TEXTURES", "value": true }`.

"Let's Mod" stops with an error (naming mod, patch id, file and SHA-256) if `find` does not occur `count` times (e.g. in
another game version or an already patched file), the hex is invalid, the file is missing or locked (game running), or the
patch writes bytes that a mod above it already wrote. The patches of a mod are checked before its files are copied.

The first patch of a file creates a backup copy (`_copy`) and an entry in `restore.dm`, and `restore-patches.json` stores
the changed bytes and the SHA-256 before and after. If the copy is missing, the original is rebuilt from the changed bytes.
A file that is the original again (Steam "Verify integrity") or a new version (game update) is kept. An old file is never
copied over a new one. Older versions of the mod manager ignore `binaryPatches`.

Nothing checks whether other mod files (e.g. textures) fit to a patch. That is up to the mod author.
Mention the mod manager version needed (see the changelog) in the description of your mod, because older versions ignore
the patches silently.

How to find the bytes to change (disassembler, `anchor`, code caves, checklist): [wiki page Binary patches](https://github.com/DigglesMods/DigglesModManager/wiki/Binary-Patches).

## Building
The mod manager is a Windows Forms application for .NET 10. The patch logic is located in the project
`DigglesModManager.Core` (without any UI dependency).

```
dotnet build DigglesModManager.sln
# self-contained single exe (used for releases): bin/publish/self-contained
dotnet publish DigglesModManager.csproj -p:PublishProfile=SelfContained
# small single exe which needs the installed .NET Desktop Runtime 10: bin/publish/framework-dependent
dotnet publish DigglesModManager.csproj -p:PublishProfile=FrameworkDependent
```

See [DevTools/README.md](DevTools/README.md) for the release process.
