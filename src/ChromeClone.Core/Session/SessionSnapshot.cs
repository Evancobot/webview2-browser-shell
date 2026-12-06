namespace ChromeClone.Core.Session;

/// <summary>Persisted state of a single tab.</summary>
public sealed class TabSnapshot
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Url { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public bool IsNewTab { get; set; }
}

/// <summary>
/// On-disk session snapshot. <see cref="LastExitClean"/> is written as false on
/// startup and only flipped to true during a graceful shutdown, so a true value
/// found on launch proves the previous run was clean; false means a crash/force-kill.
/// </summary>
public sealed class SessionSnapshot
{
    public int Version { get; set; } = 1;
    public DateTimeOffset SavedAt { get; set; }
    public bool LastExitClean { get; set; }
    public int ActiveTabIndex { get; set; }
    public List<TabSnapshot> Tabs { get; set; } = new();
    public List<ClosedTabEntrySnapshot> RecentlyClosed { get; set; } = new();
}

public sealed class ClosedTabEntrySnapshot
{
    public string Title { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public DateTimeOffset ClosedAt { get; set; }
}
