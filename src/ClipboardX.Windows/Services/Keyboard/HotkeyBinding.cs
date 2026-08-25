namespace ClipboardManager;

/// <summary>A configured virtual-key chord represented as one cohesive value.</summary>
internal readonly record struct HotkeyBinding(uint Modifiers, uint Key)
{
    public bool HasModifier(uint modifier) => (Modifiers & modifier) != 0;

    public bool MatchesKey(uint key) => Key == key;
}
