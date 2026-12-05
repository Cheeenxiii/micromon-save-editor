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
- **Android:** open the phone's save over USB file transfer or adb, and write it back.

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

Recent builds of the Android port keep the save in `Android/data/org.micromonport.game/files/DATA`, where a computer can reach it. Older builds keep it in a private folder; update the game and save once in it first.

Whichever way you use, the game must be fully closed (swiped away from the recent apps) before the save is written back: a running game writes its own save over the file.

**Copy the file by hand:** connect the phone by USB, choose *File transfer* in its USB notification, and copy `Android/data/org.micromonport.game/files/DATA` to the computer. Edit the copy, then copy it back over the original.

**File > Open from phone (USB file transfer)...:** the same thing from the editor, with the phone in *File transfer* mode. On Linux, open the phone once in the file manager first so that the desktop mounts it (GNOME and KDE both do). Windows needs nothing more. macOS has no built-in support for file transfer; use one of the other ways there.

**File > Open from phone (adb)...:** for phones with USB debugging on (Settings > Developer options). Accept the "Allow USB debugging?" prompt on the phone. When saving, the editor can force-stop the game first. It looks for adb on `PATH`, in `ANDROID_HOME` or `ANDROID_SDK_ROOT`, and in the Android SDK's usual folder; **File > Phone: set adb path...** points it to another one.

With either menu, the editor asks which phone to use when several are connected, keeps a copy of the phone's original in its settings folder under `phone-backups`, and **File > Save** writes the save back to the same phone. If the phone shows no files, unlock it and allow file transfer.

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
