namespace IconOrganizer.Core;

public sealed record Category(string Id, string Name, string Color)
{
    public const string Other = "other";

    /// <summary>The groups the app comes with, in the default sorting order. <see cref="AppData.AllGroups"/> has the user's own as well, and new names and colours.</summary>
    public static readonly IReadOnlyList<Category> BuiltIn =
    [
        new("system", "System & Hardware", "#8FA3FF"),
        new("internet", "Internet", "#6DE0F6"),
        new("chat", "Chat", "#7CF5B0"),
        new("office", "Office & Notes", "#FFE08A"),
        new("dev", "Development", "#4FA8FF"),
        new("creative", "Creative", "#FF9BDD"),
        new("media", "Music & Video", "#FF8A5C"),
        new("gametools", "Game Launchers & Tools", "#B48CFF"),
        new("games", "Games", "#FF6FF2"),
        new("folders", "Folders", "#F7C948"),
        new("files", "Files", "#FFE3F7"),
        new(Other, "Everything else", "#9A93B8"),
    ];
}
