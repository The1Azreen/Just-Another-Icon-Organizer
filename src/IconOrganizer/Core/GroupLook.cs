namespace IconOrganizer.Core;

/// <summary>What the user changed about a group the app comes with; null is as it was.</summary>
public sealed class GroupLook
{
    public string? Name { get; set; }
    public string? Color { get; set; }
}
