namespace ChromeClone.Core.Tabs;

/// <summary>
/// One entry in the recently-closed list. Only the last URL is restored in M1
/// (full history reopening arrives with M3 back/forward stack work).
/// </summary>
public sealed record ClosedTabEntry(string Title, string Url, DateTimeOffset ClosedAt);
