namespace IconOrganizer.Core;

/// <summary>A set of groups to show together, such as "Work". The other icons are away until another page is shown.</summary>
public sealed class IconPage
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public List<string> Groups { get; set; } = [];
}
