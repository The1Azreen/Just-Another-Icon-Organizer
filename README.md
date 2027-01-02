# Just Another Icon Organizer

Saves and restores where your Windows desktop icons are, remembers a layout for every combination of screens, and can sort the desktop by type of app. It looks like [the1azreen.neocities.org](https://the1azreen.neocities.org/).

![Smart Sort, with a preview of the sorted desktop on two screens](docs/screenshots/smart-sort.png)

## Install

Get the latest version from [Releases](https://github.com/The1Azreen/Just-Another-Icon-Organizer/releases/latest). It needs Windows 10 or 11, 64-bit, and nothing else.

- **`...-setup.exe`** installs it for you only, without asking for an administrator.
- **`...-portable.exe`** runs from any folder without installing.

The files aren't signed, so Windows may say that it protected your PC. Choose **More info > Run anyway** if you got the file from the page above. `SHA256SUMS.txt` there lets you check it.

From version 1.3.0 on, the app updates itself when you click **Update** at the bottom of its window. To get there from 1.2.0, download the newer file once and run it, or put it in the place of the old one.

Uninstalling keeps your presets and settings in `%APPDATA%\JustAnotherIconOrganizer`. Delete that folder to remove them too.

## What it does

- **Presets.** Save the current icon positions under a name and apply them again later. A small map shows the result before anything moves. Export them to a file as a backup or for another PC; icons are recognised by file name there, and your folder names are left out.
- **Part of a desktop.** Save or apply only one group or one screen; the other icons stay where they are.
- **Wallpaper per preset.** A preset can bring its own wallpaper: the current one of each screen, or a picture you choose.
- **Screens.** Each combination of screens has its own memory. Unplug a monitor and the app asks what to do: fit your last layout, use a preset, or leave the icons. Plug it back in and the icons return to where they were. You can choose a different behaviour for each combination, such as always applying a certain preset.
- **Layout history.** Up to ten earlier layouts are kept for each combination of screens. Pick one on the Screens page to see it, and use it if you want it back. A layout is kept when three or more icons change, or when it lasted at least ten minutes.
- **Smart Sort.** Groups icons into games, launchers, development, creative, internet and so on. It looks at the name, the shortcut's target, the publisher and the files next to the program, and tells you why it chose a group. Everything happens on your PC. You choose the order of the groups and which screen each goes on, and you can move any icon to another group; it remembers that. Within a group, icons go by name, most used first or newest first.
- **Your own groups.** Make a group such as "School" or "Streaming" with rules: part of a name, a folder, who made the program, a file type or a web address. Your groups come before the built-in ones, and the page shows which icons fit while you type.
- **The built-in groups, your way.** Rename a group, give it another colour, or hide it so its icons count as "Everything else".
- **Pinned icons.** Pin an icon or a whole group on the Smart Sort page, or right-click an icon on the map, and sorting and presets leave it where it is. You can still drag it on the desktop yourself.
- **Areas.** Draw a rectangle on the map to give a group its own part of a screen, such as games at the bottom right. Other groups stay out of it.
- **Change it on the map.** Drag icons on the map to fix a sort or a preset before you apply it. Dropping one icon on another swaps them.
- **Find.** Type a name at the bottom of the window and the map shows where that icon is.
- **Automatic.** Switch to a preset, or sort, when a program opens, when a game goes fullscreen, at a certain time on the days you choose, on a certain network such as the Wi-Fi at work, when a game controller is connected, or on battery power. When it is over, the icons can go back to where they were.
- **Clean up.** Lists shortcuts that lead nowhere, shortcuts that do the same as another, and shortcuts to programs you haven't opened for months. You tick what should go to the Recycle Bin.
- **Tidy loose files.** Lists old screenshots, installers, documents and other files on the desktop, with the folder each could go to. Your own groups can have a folder of their own. You choose what moves, nothing is replaced, and you can put the files back.
- **Desktop pages.** Show only some groups at a time, such as Work or Games, and flip between pages with a keyboard shortcut, the menu next to the clock or the quick launcher. Icons keep their places, and pinned icons are on every page.
- **Folder boxes.** Show what is in a folder, such as Downloads, in a box on the desktop. Open files from it, drag files in and out, and roll it up by clicking its title.
- **Boxes around groups.** Optional labelled boxes around each group, drawn on the desktop itself. Click a box's label to roll the group up and hide its icons, and again to bring them back. Drag the label to move the whole group; other icons make room. A rolled up group can also open while the mouse rests on it. The boxes match the theme, or are plain in a colour you choose. You also choose how see-through they are, where the label goes and which groups get one.
- **Boxes with tabs.** Let several groups share one box, such as games and launchers, and click a tab to change between them. The icons of the other tabs are away until you open theirs. Sorting and presets fill the box for every tab, and dragging a tab moves the whole box. Tabs also open with a keyboard shortcut, from the quick launcher or from the command line.
- **Hide every icon.** With a keyboard shortcut, or by double-clicking an empty spot of the desktop if you turn that on.
- **Quick launcher.** Press a keyboard shortcut, type part of a name and press Enter. It finds your desktop icons, the programs in the Start menu, and your presets, pages and tabs. It also does sums: type `12*(3+4)`, and Enter copies the answer.
- **Keyboard shortcuts** for sorting, undo, the quick launcher, opening the window, hiding icons, and each preset, page and tab. Choose them in Settings.
- **Themes.** The site's night sky, and looks based on its shrine pages: Velvet Room, Persona 3, 4 and 5, and NieR. Or pick your own colours, and use another theme in the evening.
- **New icons join their group.** When something new lands on the desktop, it moves next to other icons of its kind, wherever those are. Icons you drag, rename or have set to "Leave alone" aren't touched. You can turn this off in Settings.
- **Backup.** Save everything to one file: presets with their wallpapers, the layouts of your screens, groups, pages, boxes and settings. Restore it on this PC or another one, with or without moving your icons. The app also keeps a small copy every week.
- **Share your setup.** Export your groups, their rules and your theme colours to a file for a friend or another PC. It holds nothing about your icons.
- **New versions.** Once a day the app asks GitHub for the number of the latest version and shows a button when there is a newer one. Click it and the app downloads the new version, checks it against the release's checksums, installs it and opens again. Nothing about you is sent, and you can turn the question off in Settings.
- **Welcome guide.** The first time, it helps you save your icons, shows how your desktop would look sorted, and lets you pick a theme. You can open it again from Settings.
- **Undo** for your last ten changes. Automatic switches have their own few steps, so they don't push yours out.
- **Command line**, for a Stream Deck or scripts. See [below](#command-line).

Screen changes are only noticed while the app is running, so turn on **Settings > Start with Windows** if you use that feature. It stays next to the clock when you close the window.

## Screenshots

These show a made-up desktop with sample icons.

**The welcome guide**, which only moves icons when you say so:

![A preview of the sorted desktop in the guide](docs/screenshots/guide.png)

**Presets**, with a map of where every icon will go:

![The Presets page](docs/screenshots/presets.png)

**A group of your own**, with its rules and the icons that fit:

![The page for a group called Streaming, with three rules](docs/screenshots/group.png)

**Automatic**, switching layouts by program, time, network and fullscreen games:

![The Automatic page](docs/screenshots/automatic.png)

**Clean up**, with broken, duplicate and unused shortcuts:

![The Clean up page](docs/screenshots/clean-up.png)

**Loose files**, with the folder each could go to:

![The Clean up page with five files to move](docs/screenshots/loose-files.png)

**Pages**, each with its own groups:

![The Desktop page with the pages Work and Games](docs/screenshots/pages.png)

**A folder box**, as it looks on the desktop:

![A box with the contents of a Downloads folder](docs/screenshots/folder-box.png)

**Boxes around groups**, with their look and the groups that get one:

![The Desktop page with the options for group boxes](docs/screenshots/boxes.png)

The boxes match the theme. Here are NieR, Night sky, Persona 5 and Persona 4:

![Four boxes with the same icons, each in the look of a theme](docs/screenshots/box-themes.png)

**A box with tabs**, in the same themes:

![Four boxes with the tabs Games, Launchers and Music](docs/screenshots/box-tabs.png)

**The quick launcher:**

![The quick launcher, listing programs with an o](docs/screenshots/launcher.png)
![The quick launcher working out a sum](docs/screenshots/launcher-sum.png)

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
| `--unroll` | Show the icons of rolled up groups and of all pages |
| `--page "name"` | Show a page; `next` for the next one, `all` for every icon |
| `--tab "name"` | Open the tab of a group; `next` for the next one |
| `--icons` | Hide all icons, or show them again |
| `--launch` | Open the quick launcher |
| `--list` | List the presets |
| `--quit` | Close the app |
| `--tray` | Start without a window |
| `--data "folder"` | Use another data folder, for trying things out |

If the app is running, it carries out the command. Otherwise it starts, does that one thing and closes again; only `--launch` keeps it running, and `--page`, `--tab` and `--icons` need the app to be running. The exit code is 0 when it worked, 1 when it didn't and 2 for an unknown option.

## Build

Needs Windows 10 or 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src/IconOrganizer
dotnet test tests/IconOrganizer.Tests
dotnet publish src/IconOrganizer -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

To make the installer and the portable version, get [Inno Setup](https://jrsoftware.org/isinfo.php) 6.3 or newer and run `./installer/build.ps1 -Version 1.3.0`. They end up in the `release` folder.

To publish a version, push a tag: `git tag v1.3.0` and `git push origin v1.3.0`. GitHub then runs the tests, builds both files and creates the release.

## Good to know

- Applying a layout turns off Explorer's *Auto arrange icons*, because that setting would undo it.
- Data is in `%APPDATA%\JustAnotherIconOrganizer\data.json`, with the previous version next to it as `data.json.bak` and weekly copies in the folder `backups`.
- After a screen change it waits about four seconds for things to settle, and it waits for fullscreen games to end.
- If Explorer restarts and shuffles the icons, the app puts them back.
- A shortcut that is deleted and later created again, as some updates do, returns to its old place if that is still free. Places are kept for 90 days.
- When a screen comes back, pinned icons return to the place they had there. On screens the app hasn't seen together before, they move like any other icon. A pinned icon also stays when its group rolls up.
- While a group is rolled up or behind a tab, or a page is shown, Explorer's *Align icons to grid* is off, because it would pull the hidden icons back. It returns to how it was when all icons are back. Closing the app brings every icon back, and the next start returns to the same page and rolled up groups. Changing the screens shows all icons.
- If the app is stopped by force while icons are away, they stay hidden. Start the app again, or turn on *Align icons to grid* in the desktop's View menu.
- Files that are only in the cloud are never listed as loose files, because moving them would download them. The list says so when a move takes a file out of OneDrive.
- For double-clicks on the desktop, the app only listens to the mouse while the desktop is in front, so it can't slow down a game.
- "Most used" and unused shortcuts rely on what Windows records in the registry about the programs you open. It stays on your PC. Windows doesn't see everything, so a program without any record is never listed as unused.
- Wallpapers that Windows might replace are copied to the `wallpapers` folder next to the data. Exported presets don't include a wallpaper.
- A program that is already open when the app starts doesn't trigger a switch, and switches wait until a screen change has been dealt with.
- To teach Smart Sort new apps, add names to `Known` in [Classifier.cs](src/IconOrganizer/Core/Classifier.cs).

## Fonts

PixelMplus12 (M+ Font Project), Press Start 2P (SIL Open Font License) and MS Sans Serif Bold by lou (CC BY-SA). They were converted from the web fonts on the site and given new internal names.
