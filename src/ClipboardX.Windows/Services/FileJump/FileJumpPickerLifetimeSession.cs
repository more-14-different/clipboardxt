namespace ClipboardManager;

internal readonly record struct FileJumpPickerLifetime(
    FileJumpPickerOpenTicket OpenTicket,
    FileJumpCandidateCollectionTicket? CollectionTicket);

/// <summary>
/// Associates one concrete picker identity with the exact open and candidate
/// collection lifetimes that authorized it.
/// </summary>
internal sealed class FileJumpPickerLifetimeSession
{
    private readonly object _gate = new();
    private object? _pickerIdentity;
    private FileJumpPickerLifetime _lifetime;

    internal bool TryBegin(
        object pickerIdentity,
        FileJumpPickerOpenTicket openTicket,
        FileJumpCandidateCollectionTicket? collectionTicket)
    {
        ArgumentNullException.ThrowIfNull(pickerIdentity);

        lock (_gate)
        {
            if (_pickerIdentity != null) return false;

            _pickerIdentity = pickerIdentity;
            _lifetime = new FileJumpPickerLifetime(openTicket, collectionTicket);
            return true;
        }
    }

    internal bool TryEnd(object pickerIdentity, out FileJumpPickerLifetime lifetime)
    {
        ArgumentNullException.ThrowIfNull(pickerIdentity);

        lock (_gate)
        {
            if (!ReferenceEquals(_pickerIdentity, pickerIdentity))
            {
                lifetime = default;
                return false;
            }

            lifetime = _lifetime;
            _pickerIdentity = null;
            _lifetime = default;
            return true;
        }
    }

    internal bool IsCurrent(object pickerIdentity)
    {
        ArgumentNullException.ThrowIfNull(pickerIdentity);

        lock (_gate)
            return ReferenceEquals(_pickerIdentity, pickerIdentity);
    }
}
