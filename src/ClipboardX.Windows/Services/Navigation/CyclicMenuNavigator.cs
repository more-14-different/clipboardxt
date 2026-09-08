using System.Diagnostics.CodeAnalysis;

namespace ClipboardManager;

/// <summary>
/// Owns cyclic selection state for a dynamically rebuilt menu without taking
/// a dependency on WPF controls or input events.
/// </summary>
internal sealed class CyclicMenuNavigator<T>
{
    private readonly List<T> _items = new();

    public IReadOnlyList<T> Items => _items;

    public int Count => _items.Count;

    public int SelectedIndex { get; private set; }

    public void Add(T item) => _items.Add(item);

    public void Clear()
    {
        _items.Clear();
        SelectedIndex = 0;
    }

    public bool IsSelected(int index) => _items.Count > 0 && index == SelectedIndex;

    public void SelectIndex(int index)
    {
        if (index >= 0 && index < _items.Count)
            SelectedIndex = index;
    }

    public bool Move(int delta)
    {
        if (_items.Count == 0)
            return false;

        SelectedIndex = (SelectedIndex + (delta % _items.Count) + _items.Count) % _items.Count;
        return true;
    }

    public bool TryGetSelected([MaybeNullWhen(false)] out T item)
    {
        if (SelectedIndex < 0 || SelectedIndex >= _items.Count)
        {
            item = default;
            return false;
        }

        item = _items[SelectedIndex];
        return true;
    }
}
