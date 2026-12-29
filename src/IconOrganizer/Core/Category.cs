namespace IconOrganizer.Core;

public sealed record Category(string Id, string Name, string Color)
{
    public const string Other = "other";

    /// <summary>All categories, in the default sorting order.</summary>
    public static readonly IReadOnlyList<Category> All =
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

    public static Category Get(string id) => All.FirstOrDefault(c => c.Id == id) ?? All[^1];
}
