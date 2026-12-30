# Just Another Icon Organizer

Saves and restores where your Windows desktop icons are, remembers a layout for every combination of screens, and can sort the desktop by type of app. It looks like [the1azreen.neocities.org](https://the1azreen.neocities.org/).

![Smart Sort, with a preview of the sorted desktop on two screens](docs/screenshots/smart-sort.png)

## What it does

- **Presets.** Save the current icon positions under a name and apply them again later. A small map shows the result before anything moves.
- **Screens.** Each combination of screens has its own memory. Unplug a monitor and the app asks what to do: fit your last layout, use a preset, or leave the icons. Plug it back in and the icons return to where they were. You can choose a different behaviour for each combination, such as always applying a certain preset.
- **Layout history.** Up to ten earlier layouts are kept for each combination of screens. Pick one on the Screens page to see it, and use it if you want it back. A layout is kept when three or more icons change, or when it lasted at least ten minutes.
- **Smart Sort.** Groups icons into games, launchers, development, creative, internet and so on. It looks at the name, the shortcut's target, the publisher and the files next to the program, and tells you why it chose a group. Everything happens on your PC. You choose the order of the groups and which screen each goes on, and you can move any icon to another group; it remembers that.
- **New icons join their group.** When something new lands on the desktop, it moves next to other icons of its kind, wherever those are. Icons you drag, rename or have set to "Leave alone" aren't touched. You can turn this off in Settings.
- **Undo** for the last ten changes.

Screen changes are only noticed while the app is running, so turn on **Settings > Start with Windows** if you use that feature. It stays next to the clock when you close the window.

## Screenshots

These show a made-up desktop with sample icons.

**Presets**, with a map of where every icon will go:

![The Presets page](docs/screenshots/presets.png)

**Screens**, with a rule and a layout history for each combination of monitors:

![The Screens page](docs/screenshots/screens.png)

**The question you get** when you connect a combination it hasn't seen before:

![A prompt asking where the icons should go](docs/screenshots/prompt.png)

## Build

Needs Windows 10 or 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src/IconOrganizer
dotnet test tests/IconOrganizer.Tests
dotnet publish src/IconOrganizer -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

`--tray` starts it without a window. `--data <folder>` uses another data folder, which is handy for trying things out.

## Good to know

- Applying a layout turns off Explorer's *Auto arrange icons*, because that setting would undo it.
- Data is in `%APPDATA%\JustAnotherIconOrganizer\data.json`, with the previous version next to it as `data.json.bak`.
- After a screen change it waits about four seconds for things to settle, and it waits for fullscreen games to end.
- If Explorer restarts and shuffles the icons, the app puts them back.
- A shortcut that is deleted and later created again, as some updates do, returns to its old place if that is still free. Places are kept for 90 days.
- To teach Smart Sort new apps, add names to `Known` in [Classifier.cs](src/IconOrganizer/Core/Classifier.cs).

## Fonts

PixelMplus12 (M+ Font Project), Press Start 2P (SIL Open Font License) and MS Sans Serif Bold by lou (CC BY-SA). They were converted from the web fonts on the site and given new internal names.
