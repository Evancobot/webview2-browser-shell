namespace ChromeClone.Core.Tabs;

/// <summary>
/// Bounded LIFO stack of recently closed tabs (Chrome keeps 25 by default).
/// Push evicts the oldest entry once <see cref="Capacity"/> is exceeded;
/// <see cref="Reopen"/> pops the most recently closed tab. Pure logic, no UI.
/// </summary>
public sealed class ClosedTabRegistry
{
    public const int Capacity = 25;

    private readonly LinkedList<ClosedTabEntry> _entries = new();

    public int Count => _entries.Count;

    public IReadOnlyList<ClosedTabEntry> Entries => _entries.ToList();

    public void Push(ClosedTabEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        _entries.AddLast(entry);
        while (_entries.Count > Capacity)
        {
            _entries.RemoveFirst();
        }
    }

    public ClosedTabEntry? Reopen()
    {
        if (_entries.Last is null)
        {
            return null;
        }

        var entry = _entries.Last.Value;
        _entries.RemoveLast();
        return entry;
    }

    public void Clear() => _entries.Clear();
}
