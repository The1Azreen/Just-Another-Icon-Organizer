using System.Text.RegularExpressions;

namespace IconOrganizer.Core;

/// <summary>Everything known about a desktop icon that helps to tell what kind of thing it is.</summary>
public sealed record AppInfo
{
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public bool IsFolder { get; init; }
    /// <summary>Where a shortcut leads: a path, or a web/launcher address.</summary>
    public string Target { get; init; } = "";
    public string Arguments { get; init; } = "";
    /// <summary>The id a shortcut gives its program for the taskbar. Windows counts use under it.</summary>
    public string AppId { get; init; } = "";
    public string Company { get; init; } = "";
    public string Product { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>Name of a game engine or store library found next to the program.</summary>
    public string? GameEngine { get; init; }
    public DateTime Created { get; init; }
}

public sealed record Classification(string Category, string Reason);

/// <summary>Sorts icons into categories using rules only, so it works offline and can say why.</summary>
public static partial class Classifier
{
    // Phrases match whole words, ignoring case and punctuation. "=x" must be the entire name.
    static readonly (string Category, string[] Phrases)[] Known =
    [
        ("chat", ["discord", "telegram", "whatsapp", "slack", "microsoft teams", "=teams", "ms teams", "zoom", "zoom workplace", "=signal", "skype", "=line", "wechat", "weixin", "=qq", "kakaotalk", "viber", "=messenger", "=element", "mumble", "teamspeak", "guilded", "thunderbird", "outlook", "vesktop", "webex"]),
        ("gametools", ["=steam", "epic games", "epic games launcher", "epicgameslauncher", "gog galaxy", "galaxyclient", "ubisoft connect", "uplay", "=ea", "ea app", "eadesktop", "ea desktop", "=origin", "battle net", "battlenet", "riot client", "rockstar games launcher", "amazon games", "=itch", "=itch io", "playnite", "xbox", "playstation plus", "ps remote play", "chiaki", "artix game launcher", "xivlauncher", "heroic", "lutris", "legacy games launcher", "prism launcher", "prismlauncher", "multimc", "curseforge", "modrinth", "modrinth app", "r2modman", "thunderstore", "=vortex", "mod organizer", "modorganizer", "reloaded ii", "nexus mods", "wemod", "=wand", "cheat engine", "trainer", "aeultimate", "advanced combat tracker", "lossless scaling", "mumuplayer", "mumu player", "bluestacks", "ldplayer", "noxplayer", "=nox", "retroarch", "dolphin emulator", "=dolphin", "pcsx2", "rpcs3", "duckstation", "ppsspp", "cemu", "yuzu", "ryujinx", "=citra", "azahar", "xemu", "xenia", "vita3k", "shadps4", "mgba", "desmume", "melonds", "snes9x", "project64", "mame", "launchbox", "emudeck", "es de", "emulationstation", "=parsec", "=moonlight", "=sunshine", "geforce now", "just another memory card", "8bitdo", "ds4windows", "playonline viewer", "gordianxi", "windower", "ashita"]),
        ("dev", ["visual studio", "visual studio code", "vs code", "vscode", "code insiders", "vscodium", "=cursor", "windsurf", "devenv", "github", "github desktop", "githubdesktop", "gitkraken", "sourcetree", "git bash", "git gui", "git extensions", "=fork", "sublime text", "notepad++", "notepad", "=atom", "neovim", "=vim", "emacs", "intellij", "intellij idea", "pycharm", "webstorm", "phpstorm", "=rider", "clion", "goland", "rubymine", "datagrip", "android studio", "=eclipse", "netbeans", "jupyter", "anaconda", "=spyder", "=python", "=idle", "=r", "rstudio", "matlab", "docker", "docker desktop", "podman", "postman", "=insomnia", "=bruno", "unity", "unity hub", "unreal engine", "unreal editor", "godot", "godot engine", "gamemaker", "rpg maker", "renpy", "heidisql", "dbeaver", "db browser", "sqlitestudio", "pgadmin", "mysql workbench", "mongodb compass", "ssms", "sql server management studio", "azure data studio", "power bi", "tableau", "putty", "winscp", "mobaxterm", "termius", "windows terminal", "powershell", "wsl", "=ubuntu", "virtualbox", "vmware", "wireshark", "ghidra", "=ida", "x64dbg", "hxd", "imhex", "arduino", "platformio", "claude code", "ollama", "lm studio"]),
        ("creative", ["blender", "krita", "gimp", "inkscape", "photoshop", "illustrator", "lightroom", "premiere pro", "after effects", "indesign", "adobe audition", "creative cloud", "affinity", "affinity photo", "affinity designer", "clip studio", "clip studio paint", "clipstudio", "paint tool sai", "=sai", "medibang", "aseprite", "libresprite", "blockbench", "zbrush", "=maya", "3ds max", "cinema 4d", "houdini", "=substance", "substance painter", "sketchup", "autocad", "fusion 360", "autodesk fusion", "freecad", "figma", "canva", "davinci resolve", "=resolve", "kdenlive", "shotcut", "capcut", "vegas pro", "filmora", "audacity", "fl studio", "ableton", "ableton live", "=reaper", "cubase", "lmms", "bandlab", "obs", "obs studio", "streamlabs", "elgato studio", "4k capture utility", "elgato 4k capture utility", "handbrake", "shutter encoder", "live2d", "vtube studio", "vroid", "vroid studio", "paint net", "pureref", "darktable", "rawtherapee", "capture one", "magicavoxel", "=cura", "prusaslicer", "orcaslicer", "bambu studio"]),
        ("media", ["vlc", "vlc media player", "mpc hc", "mpc be", "mpc hc64", "mpc be64", "potplayer", "potplayermini64", "=mpv", "mpv net", "kodi", "plex", "jellyfin", "=emby", "stremio", "freetube", "spotify", "foobar2000", "musicbee", "aimp", "winamp", "itunes", "apple music", "tidal", "deezer", "youtube", "youtube music", "netflix", "disney", "crunchyroll", "=twitch", "windows media player", "makemkv", "soulseekqt", "soulseek", "nicotine", "mp3tag", "musicbrainz picard", "suwayomi", "suwayomi launcher", "sorayomi", "mihon", "tachidesk", "yacreader", "komga", "irfanview", "xnview", "xnviewmp", "imageglass", "jpegview", "calibre", "=kindle"]),
        ("office", ["=word", "=excel", "=powerpoint", "=access", "=publisher", "=onenote", "microsoft word", "microsoft excel", "microsoft powerpoint", "winword", "powerpnt", "onenote", "libreoffice", "openoffice", "wps office", "onlyoffice", "google docs", "google sheets", "google slides", "google calendar", "google keep", "=notion", "obsidian", "logseq", "appflowy", "anytype", "joplin", "evernote", "todoist", "ticktick", "trello", "anki", "acrobat", "adobe acrobat", "acrobat reader", "foxit", "foxit reader", "sumatrapdf", "pdf xchange", "okular", "zotero", "mendeley", "scrivener", "typora", "ibkr desktop", "trader workstation", "tradingview", "metatrader", "gnucash", "claude", "chatgpt"]),
        ("internet", ["google chrome", "chrome", "firefox", "mozilla firefox", "microsoft edge", "msedge", "brave", "brave browser", "=opera", "opera gx", "opera browser", "vivaldi", "=arc", "tor browser", "librewolf", "waterfox", "floorp", "zen browser", "=zen", "chromium", "thorium", "qbittorrent", "utorrent", "bittorrent", "=transmission", "=deluge", "tixati", "jdownloader", "jdownloader2", "internet download manager", "idman", "free download manager", "filezilla", "filezilla client", "cyberduck", "google drive", "googledrivefs", "dropbox", "onedrive", "=mega", "megasync", "terabox", "icloud", "nextcloud", "syncthing", "localsend", "teamviewer", "anydesk", "rustdesk", "remote desktop", "nordvpn", "expressvpn", "protonvpn", "proton vpn", "mullvad", "mullvad vpn", "surfshark", "tailscale", "zerotier", "wireguard", "openvpn", "mudfish", "mudfish launcher", "exitlag", "cloudflare warp"]),
        ("system", ["control panel", "task manager", "=settings", "this pc", "recycle bin", "bitwarden", "keepass", "keepassxc", "1password", "lastpass", "proton pass", "dashlane", "7 zip", "7zip", "winrar", "peazip", "nanazip", "ccleaner", "revo uninstaller", "bulk crap uninstaller", "malwarebytes", "=everything", "powertoys", "rainmeter", "wallpaper engine", "autohotkey", "sharex", "greenshot", "lightshot", "crystaldiskinfo", "crystaldiskmark", "cpu z", "gpu z", "cpuz", "hwinfo", "hwinfo64", "hwmonitor", "msi afterburner", "msiafterburner", "rivatuner", "afterburner", "furmark", "cinebench", "3dmark", "occt", "aida64", "amd software", "ryzen master", "amd ryzen master", "amd privacy view", "nvidia", "nvidia app", "geforce experience", "armoury crate", "msi center", "gigabyte control center", "logitech", "logi options", "logitech g hub", "g hub", "=ghub", "lghub", "razer", "razer synapse", "corsair", "icue", "steelseries", "steelseries gg", "=nzxt cam", "signalrgb", "openrgb", "fancontrol", "fan control", "redragon", "keychron", "keychron assistant", "wootility", "=via", "wooting", "sound blaster command", "sound blaster", "realtek", "voicemeeter", "equalizer apo", "peacemaker", "=peace", "peacegui", "nahimic", "stream deck", "elgato wave link", "monitor control center", "ktc monitor control center", "twinkle tray", "displayfusion", "balenaetcher", "etcher", "rufus", "ventoy", "treesize", "wiztree", "windirstat", "macrium", "macrium reflect", "acronis", "easeus", "recuva", "ddu", "display driver uninstaller", "epson", "=canon", "just another icon organizer"]),
    ];

    static readonly (string Category, string[] Phrases)[] Publishers =
    [
        ("games", ["mihoyo", "cognosphere", "hoyoverse", "kuro games", "hypergryph", "gryphline", "yostar", "square enix", "nexon", "ncsoft", "bandai namco", "capcom", "sega", "atlus", "falcom", "fromsoftware", "electronic arts", "ubisoft entertainment", "activision", "blizzard entertainment", "rockstar games", "bethesda", "cd projekt red", "project moon", "shift up", "sunborn", "smilegate", "krafton", "wargaming", "gaijin", "mojang", "riot games", "2k games", "konami", "koei tecmo", "paradox interactive", "larian studios"]),
        ("dev", ["jetbrains", "github", "docker inc", "unity technologies"]),
        ("creative", ["blackmagic design", "autodesk", "celsys", "serif europe", "image line"]),
        ("system", ["advanced micro devices", "nvidia corporation", "intel corporation", "logitech", "razer inc", "corsair", "creative technology", "realtek semiconductor", "asustek", "micro star"]),
    ];

    // Weaker hints from what a program says about itself. Checked last.
    static readonly (string Category, string[] Phrases)[] Hints =
    [
        ("internet", ["web browser", "browser", "vpn", "torrent", "download manager", "ftp client", "file transfer", "cloud storage"]),
        ("gametools", ["game launcher", "launcher for games", "emulator", "mod manager", "game library", "save editor"]),
        ("chat", ["messenger", "chat", "video conferencing", "voice chat", "email client"]),
        ("dev", ["ide", "code editor", "text editor", "compiler", "debugger", "database", "sql", "sdk", "terminal", "game engine", "devkit"]),
        ("creative", ["image editor", "photo editor", "video editor", "audio editor", "3d modeling", "digital painting", "drawing", "screen recorder", "transcoder"]),
        ("media", ["media player", "music player", "video player", "audio player", "media center", "manga", "ebook"]),
        ("office", ["spreadsheet", "word processor", "pdf", "note taking", "notes", "office", "calendar", "flashcards"]),
        ("system", ["driver", "utility", "monitoring", "overclocking", "backup", "antivirus", "password manager", "firmware", "disk", "keyboard", "mouse"]),
        ("games", ["game"]),
    ];

    static readonly string[] GameFolders =
    [
        @"\steamapps\", @"\epic games\", @"\gog games\", @"\gog galaxy\games\", @"\xboxgames\", @"\riot games\",
        @"\ea games\", @"\origin games\", @"\ubisoft game launcher\games\", @"\amazon games\library\", @"\hoyoplay\games\", @"\games\",
    ];

    static readonly string[] GameSchemes =
        ["com.epicgames.launcher://", "uplay://", "goggalaxy://", "battlenet://", "origin2://", "roblox", "heroic://", "playnite://", "amazon-games://"];

    public static Classification Classify(AppInfo app, IReadOnlyDictionary<string, string>? overrides = null, IReadOnlyList<CustomGroup>? groups = null)
    {
        if (overrides is not null && overrides.TryGetValue(app.Key, out var chosen) && (Category.BuiltIn.Any(c => c.Id == chosen) || groups?.Any(g => g.Id == chosen) == true))
            return new(chosen, "You chose this");
        foreach (var group in groups ?? [])
            foreach (var rule in group.Rules)
                if (rule.Match(app) is { } found) return new(group.Id, $"Your rule: {rule.Describe(found)}");
        if (app.Key.StartsWith("::", StringComparison.Ordinal)) return new("system", "Windows desktop item");
        if (app.IsFolder) return new("folders", "Folder");

        var ext = Path.GetExtension(app.Key).ToLowerInvariant();
        if (ext is not (".lnk" or ".url" or ".exe" or ".appref-ms"))
            return new("files", ext.Length > 0 ? $"{ext[1..].ToUpperInvariant()} file" : "File");

        var name = Words(VersionTail().Replace(app.Name, ""));
        if (Find(Known, name) is var (cat, hit)) return new(cat, $"Known app: {hit}");

        // Web apps are started by a browser, so the program behind them says nothing about them.
        var isAddress = AddressScheme().IsMatch(app.Target);
        var isWebApp = app.Arguments.Contains("--app-id=", StringComparison.OrdinalIgnoreCase) || app.Arguments.Contains("--app=", StringComparison.OrdinalIgnoreCase);
        if (isWebApp) return new("internet", "Web app");

        if (isAddress)
        {
            if (app.Target.StartsWith("steam://", StringComparison.OrdinalIgnoreCase)) return new("games", "Steam game");
            if (GameSchemes.Any(s => app.Target.StartsWith(s, StringComparison.OrdinalIgnoreCase))) return new("games", "Opens in a game launcher");
            return new("internet", "Web link");
        }

        // A launcher started with arguments usually starts one of its games.
        var target = app.Target.Length > 0 ? app.Target : app.Key;
        if (LaunchesGame().IsMatch(app.Arguments)) return new("games", "Starts a game through its launcher");

        var exe = Words(Path.GetFileNameWithoutExtension(target));
        if (Find(Known, exe) is var (exeCat, exeHit)) return new(exeCat, $"Known program: {exeHit}");
        if (app.GameEngine is not null) return new("games", $"{app.GameEngine} found next to it");
        if (GameFolders.Any(f => target.Contains(f, StringComparison.OrdinalIgnoreCase))) return new("games", "Installed in a games folder");
        if (Find(Known, Words(app.Product)) is var (prodCat, prodHit)) return new(prodCat, $"Known product: {prodHit}");
        if (Find(Publishers, Words(app.Company)) is var (pubCat, _)) return new(pubCat, $"Made by {app.Company.Trim()}");
        if (Find(Hints, Words($"{app.Description} {app.Product} {app.Name}")) is var (hintCat, hintHit)) return new(hintCat, $"Describes itself with \"{hintHit}\"");
        return new(Category.Other, "Not recognised yet");
    }

    /// <summary>Finds the longest matching phrase, so "visual studio code" wins over a shorter accidental match.</summary>
    static (string Category, string Phrase)? Find((string Category, string[] Phrases)[] rules, string words)
    {
        if (words.Length == 0) return null;
        (string, string)? best = null;
        var length = 0;
        var padded = $" {words} ";
        foreach (var (category, phrases) in rules)
            foreach (var phrase in phrases)
            {
                var text = phrase.TrimStart('=');
                if (text.Length <= length) continue;
                var match = phrase[0] == '=' ? words == text : padded.Contains($" {Words(text)} ", StringComparison.Ordinal);
                if (!match) continue;
                best = (category, text);
                length = text.Length;
            }
        return best;
    }

    static string Words(string text) => NotWord().Replace(text.ToLowerInvariant(), " ").Trim();

    [GeneratedRegex(@"[^\p{L}\p{N}+]+")] private static partial Regex NotWord();
    /// <summary>" 4.4.1", " v2", " (x64)" and " - Shortcut" at the end of a name.</summary>
    [GeneratedRegex(@"(\s*(-\s*shortcut|\(?(x64|x86|64-bit|32-bit)\)?|[ _-]v?\d+(\.\d+)*\w*|\(\d+\)))+$", RegexOptions.IgnoreCase)] private static partial Regex VersionTail();
    /// <summary>Two or more letters before the colon, so a drive letter isn't an address.</summary>
    [GeneratedRegex(@"^[a-z][a-z0-9+.\-]+:", RegexOptions.IgnoreCase)] private static partial Regex AddressScheme();
    [GeneratedRegex(@"(-applaunch\s+\d+|steam://run|--launch-product=|/command=runGame|--exec=""?launch|com\.epicgames\.launcher://)", RegexOptions.IgnoreCase)] private static partial Regex LaunchesGame();
}
