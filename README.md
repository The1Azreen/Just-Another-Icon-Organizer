# Just Another Icon Organizer

Saves and restores where your Windows desktop icons are, remembers a layout for every combination of screens, and can sort the desktop by type of app. It looks like [the1azreen.neocities.org](https://the1azreen.neocities.org/).

![Smart Sort, with a preview of the sorted desktop on two screens](docs/screenshots/smart-sort.png)

## Install

Get the latest version from [Releases](https://github.com/The1Azreen/Just-Another-Icon-Organizer/releases/latest). It needs Windows 10 or 11, 64-bit, and nothing else.

- **`...-setup.exe`** installs it for you only, without asking for an administrator. Run a newer one to update.
- **`...-portable.exe`** runs from any folder without installing.

The files aren't signed, so Windows may say that it protected your PC. Choose **More info > Run anyway** if you got the file from the page above. `SHA256SUMS.txt` there lets you check it.

Uninstalling keeps your presets and settings in `%APPDATA%\JustAnotherIconOrganizer`. Delete that folder to remove them too.

## What it does

- **Presets.** Save the current icon positions under a name and apply them again later. A small map shows the result before anything moves. Export them to a file as a backup or for another PC; icons are recognised by file name there, and your folder names are left out.
- **Part of a desktop.** Save or apply only one group or one screen; the other icons stay where they are.
- **Wallpaper per preset.** A preset can bring its own wallpaper: the current one of each screen, or a picture you choose.
- **Screens.** Each combination of screens has its own memory. Unplug a monitor and the app asks what to do: fit your last layout, use a preset, or leave the icons. Plug it back in and the icons return to where they were. You can choose a different behaviour for each combination, such as always applying a certain preset.
- **Layout history.** Up to ten earlier layouts are kept for each combination of screens. Pick one on the Screens page to see it, and use it if you want it back. A layout is kept when three or more icons change, or when it lasted at least ten minutes.
- **Smart Sort.** Groups icons into games, launchers, development, creative, internet and so on. It looks at the name, the shortcut's target, the publisher and the files next to the program, and tells you why it chose a group. Everything happens on your PC. You choose the order of the groups and which screen each goes on, and you can move any icon to another group; it remembers that. Within a group, icons go by name, most used first or newest first.
- **Your own groups.** Make a group such as "School" or "Streaming" with rules: part of a name, a folder, who made the program, a file type or a web address. Your groups come before the built-in ones, and the page shows which icons fit while you type.
- **Pinned icons.** Pin an icon on the Smart Sort page, or right-click it on the map, and sorting and presets leave it where it is. You can still drag it on the desktop yourself.
- **Areas.** Draw a rectangle on the map to give a group its own part of a screen, such as games at the bottom right. Other groups stay out of it.
- **Change it on the map.** Drag icons on the map to fix a sort or a preset before you apply it. Dropping one icon on another swaps them.
- **Find.** Type a name at the bottom of the window and the map shows where that icon is.
- **Automatic.** Switch to a preset, or sort, when a program opens, when a game goes fullscreen, or at a certain time on the days you choose. When the program or game closes, the icons can go back to where they were.
- **Clean up.** Lists shortcuts that lead nowhere, shortcuts that do the same as another, and shortcuts to programs you haven't opened for months. You tick what should go to the Recycle Bin.
- **Boxes on the desktop.** Optional labelled boxes around each group, drawn on the desktop itself. Click a box's label to roll the group up and hide its icons, and again to bring them back. You choose the colour, how see-through the boxes are, where the label goes and which groups get one.
- **Quick launcher.** Press a keyboard shortcut, type part of a name and press Enter. It finds your desktop icons and the programs in the Start menu.
- **Keyboard shortcuts** for sorting, undo, the quick launcher, opening the window and each preset. Choose them in Settings.
- **Themes.** The site's night sky, and looks based on its shrine pages: Velvet Room, Persona 3, 4 and 5, and NieR. Or pick your own colours, and use another theme in the evening.
- **New icons join their group.** When something new lands on the desktop, it moves next to other icons of its kind, wherever those are. Icons you drag, rename or have set to "Leave alone" aren't touched. You can turn this off in Settings.
- **New versions.** Once a day the app asks GitHub for the number of the latest version and shows a button when there is a newer one. Nothing about you is sent, and you can turn it off in Settings.
- **Undo** for your last ten changes. Automatic switches have their own few steps, so they don't push yours out.
- **Command line**, for a Stream Deck or scripts. See [below](#command-line).

Screen changes are only noticed while the app is running, so turn on **Settings > Start with Windows** if you use that feature. It stays next to the clock when you close the window.

## Screenshots

These show a made-up desktop with sample icons.

**Presets**, with a map of where every icon will go:

![The Presets page](docs/screenshots/presets.png)

**A group of your own**, with its rules and the icons that fit:

![The page for a group called Streaming, with three rules](docs/screenshots/group.png)

**Automatic**, switching layouts by program, time and fullscreen games:

![The Automatic page](docs/screenshots/automatic.png)

**Clean up**, with broken, duplicate and unused shortcuts:

![The Clean up page](docs/screenshots/clean-up.png)

**Boxes**, with their look and the groups that get one:

![The Boxes page](docs/screenshots/boxes.png)

**The quick launcher:**

![The quick launcher, listing programs with an o](docs/screenshots/launcher.png)

**Your own colours**, on the Settings page:

![The Settings page in a green and orange theme](docs/screenshots/settings.png)

**Two of the other themes**, Persona 5 and NieR:

![Smart Sort in the Persona 5 theme](docs/screenshots/theme-persona5.png)
![Smart Sort in the NieR theme](docs/screenshots/theme-nier.png)

**Screens**, with a rule and a layout history for each combination of monitors:

![The Screens page](docs/screenshots/screens.png)

**The question you get** when you connect a combination it hasn't seen before:

![A prompt asking where the icons should go](docs/screenshots/prompt.png)

## Command line

```powershell
JustAnotherIconOrganizer.exe --apply "Work"
```

| Option | What it does |
| --- | --- |
| `--apply "name"` | Apply a preset |
| `--sort` | Sort the desktop |
| `--undo` | Put the icons back to before the last change |
| `--unroll` | Show the icons of rolled up groups |
| `--launch` | Open the quick launcher |
| `--list` | List the presets |
| `--quit` | Close the app |
| `--tray` | Start without a window |
| `--data "folder"` | Use another data folder, for trying things out |

If the app is running, it carries out the command. Otherwise it starts, does that one thing and closes again; only `--launch` keeps it running. The exit code is 0 when it worked, 1 when it didn't and 2 for an unknown option.

## Build

Needs Windows 10 or 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src/IconOrganizer
dotnet test tests/IconOrganizer.Tests
dotnet publish src/IconOrganizer -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

To make the installer and the portable version, get [Inno Setup](https://jrsoftware.org/isinfo.php) 6.3 or newer and run `./installer/build.ps1 -Version 1.2.0`. They end up in the `release` folder.

To publish a version, push a tag: `git tag v1.2.0` and `git push origin v1.2.0`. GitHub then runs the tests, builds both files and creates the release.

## Good to know

- Applying a layout turns off Explorer's *Auto arrange icons*, because that setting would undo it.
- Data is in `%APPDATA%\JustAnotherIconOrganizer\data.json`, with the previous version next to it as `data.json.bak`.
- After a screen change it waits about four seconds for things to settle, and it waits for fullscreen games to end.
- If Explorer restarts and shuffles the icons, the app puts them back.
- A shortcut that is deleted and later created again, as some updates do, returns to its old place if that is still free. Places are kept for 90 days.
- When a screen comes back, pinned icons return to the place they had there. On screens the app hasn't seen together before, they move like any other icon. A pinned icon also stays when its group rolls up.
- While a group is rolled up, Explorer's *Align icons to grid* is off, because it would pull the hidden icons back. It returns to how it was when the last group is open again. Closing the app brings every icon back, and the next start rolls the groups up again.
- If the app is stopped by force while a group is rolled up, its icons stay hidden. Start the app again, or turn on *Align icons to grid* in the desktop's View menu.
- "Most used" and unused shortcuts rely on what Windows records in the registry about the programs you open. It stays on your PC. Windows doesn't see everything, so a program without any record is never listed as unused.
- Wallpapers that Windows might replace are copied to the `wallpapers` folder next to the data. Exported presets don't include a wallpaper.
- A program that is already open when the app starts doesn't trigger a switch, and switches wait until a screen change has been dealt with.
- To teach Smart Sort new apps, add names to `Known` in [Classifier.cs](src/IconOrganizer/Core/Classifier.cs).

## Fonts

PixelMplus12 (M+ Font Project), Press Start 2P (SIL Open Font License) and MS Sans Serif Bold by lou (CC BY-SA). They were converted from the web fonts on the site and given new internal names.
