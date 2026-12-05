# Micromon save editor

A save editor for the [Micromon port](https://github.com/Cheeenxiii/micromon-port), for Windows and Linux (macOS builds too, untested).

The layout follows [PKHeX](https://github.com/kwsch/PKHeX), the Pokémon save editor: the Micromon editor on the left, the save's slots on the right, and the save tools in their own windows. No code, data or images are taken from PKHeX.

Names, descriptions and sprites come from your own copy of the game (the `.ipa`, or a folder of its files). Nothing from the game is in this repository.

The editor is AI-assisted.

## Download

Get the archive for your system from [Releases](https://github.com/Cheeenxiii/micromon-save-editor/releases). Each holds one self-contained program; no .NET install is needed.

## Features

- **Micromon:** species, nickname, level, growth, EXP, the seven stats, the four skills and the passive skill, battles, eggs.
- **Party and Storage:** view, set, delete, and drag to move or swap. Storage is the Hatchery den.
- **Legality:** the game's own checks. When it saves, the game lowers any party stat above the value a fresh Micromon has at that level and growth, and counts a "correction". The editor shows those fields in red and has *Set legal max*. It also warns about skills a species does not learn by its level.
- **Trainer info:** name, gold, diamonds, avatar, pet, map and position, owned avatars and pets.
- **Bag:** item amounts by category.
- **Event flags:** the story switches and variables, with search.
- **Quests:** the status of each quest in the log.
- **Micromon-dex:** seen and captured.
- **Android:** open the phone's save over adb and write it back.

Money is written the way the game stores it: gold and diamonds are encoded, and split into ten pieces whose sum the game reads on load.

## Using it

1. **File > Game files: open IPA...** and pick your Micromon IPA (or **open folder...** for an extracted `Mobimon.app` or the port's converted assets). The path is remembered.
2. **File > Open save...**, or **Open the game's save** to open the port's own save directly.
3. Edit, then **File > Save**. The previous file is kept next to it as `DATA.bak`.

Close the game before saving: it rewrites the file when it saves.

To edit a Micromon, click its slot, change it on the left, then right-click a slot and choose **Set**. **Micromon > New Micromon** starts a fresh one in the editor.

### Where the port keeps its save

| System | File |
|---|---|
| Windows | `%LOCALAPPDATA%\Micromon\DATA` |
| Linux | `~/.config/Micromon/DATA` (or `$XDG_CONFIG_HOME/Micromon/DATA`) |
| Android | `Android/data/org.micromonport.game/files/DATA` on the phone's storage |

### Android saves

Recent builds of the Android port keep the save where a computer can reach it. Older builds keep it in a private folder; update the game and save once in it first.

**By USB file transfer:** connect the phone, choose *File transfer* on it, and copy `Android/data/org.micromonport.game/files/DATA` to the computer. Edit the copy, then copy it back over the original with the game closed. Some phones hide `Android/data` from file transfer; use adb then.

**With adb:** turn on USB debugging on the phone (Settings > Developer options), connect it, and accept the "Allow USB debugging?" prompt. Then use **File > Open from phone (adb)...**. If several devices are connected, the editor asks which one. It keeps a copy of the phone's original in its settings folder, under `phone-backups`. **File > Save** writes the save back to the same phone. The game must be fully closed, since a running game writes its own save over the file; the editor offers to force-stop it first.

The editor looks for adb on `PATH`, in `ANDROID_HOME` or `ANDROID_SDK_ROOT`, and in the Android SDK's usual folder. **File > Phone: set adb path...** points it to another one.

## Building

Requires the .NET 10 SDK.

```bash
dotnet build
dotnet run --project src/MicromonSave.Editor
```

A self-contained build for one system:

```bash
dotnet publish src/MicromonSave.Editor -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true -o out
```

Use `win-x64` or `osx-arm64` for the other systems. Every push to `main` also builds all three on GitHub Actions.

### Tests

```bash
dotnet test
```

Some tests need files that are not in the repository and do nothing without them:

- `MICROMON_IPA`: the IPA (or a folder of its files), for the game-data and image tests;
- `MICROMON_TEST_SAVES`: a folder of `*.DATA` saves written by the port.

## Command line

```bash
MicromonSaveEditor --game-files Micromon.ipa --save DATA
```

## License

GPL-3.0, like the port and PKHeX.
