namespace QuaiPdf.Core.Pdf;

/// <summary>
/// Historique « annuler / rétablir » : les contenus successifs du document, gardés en mémoire.
/// Borné à <see cref="Capacity"/> étapes et à <see cref="MaxBytes"/> octets (les plus anciennes étapes sont oubliées,
/// mais la dernière modification s'annule toujours, quelle que soit la taille du document).
/// </summary>
public sealed class PdfHistory
{
    public const int Capacity = 30;

    /// <summary>Mémoire que l'historique d'un document peut occuper (1 Go).</summary>
    public const long DefaultMaxBytes = 1L << 30;

    private readonly LinkedList<byte[]> _undo = new();
    private readonly Stack<byte[]> _redo = new();
    private long _bytes;

    public PdfHistory(long maxBytes = DefaultMaxBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        MaxBytes = maxBytes;
    }

    /// <summary>Mémoire au-delà de laquelle les étapes les plus anciennes sont oubliées.</summary>
    public long MaxBytes { get; }

    /// <summary>Mémoire occupée par les contenus gardés (annuler et rétablir).</summary>
    public long Bytes => _bytes;

    /// <summary>Nombre d'étapes que « Annuler » peut défaire.</summary>
    public int UndoCount => _undo.Count;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>Contenu que rétablirait « Annuler », ou <c>null</c>.</summary>
    public byte[]? UndoTarget => _undo.Last?.Value;

    /// <summary>Contenu que rétablirait « Rétablir », ou <c>null</c>.</summary>
    public byte[]? RedoTarget => _redo.TryPeek(out var next) ? next : null;

    /// <summary>Une modification vient d'être faite : <paramref name="previous"/> est le contenu d'avant.</summary>
    public void Record(byte[] previous)
    {
        ArgumentNullException.ThrowIfNull(previous);
        foreach (var content in _redo)
        {
            _bytes -= content.Length;
        }

        _redo.Clear();
        _undo.AddLast(previous);
        _bytes += previous.Length;
        Trim();
    }

    /// <summary>« Annuler » a été appliqué : <see cref="UndoTarget"/> est affiché, <paramref name="current"/> part dans « Rétablir ».</summary>
    public void Undone(byte[] current)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (_undo.Last is not { } last)
        {
            throw new InvalidOperationException("Rien à annuler.");
        }

        _bytes -= last.Value.Length;
        _undo.RemoveLast();
        _redo.Push(current);
        _bytes += current.Length;
    }

    /// <summary>« Rétablir » a été appliqué : <see cref="RedoTarget"/> est affiché, <paramref name="current"/> repart dans « Annuler ».</summary>
    public void Redone(byte[] current)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (!_redo.TryPop(out var next))
        {
            throw new InvalidOperationException("Rien à rétablir.");
        }

        _bytes -= next.Length;
        _undo.AddLast(current);
        _bytes += current.Length;
        Trim();
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        _bytes = 0;
    }

    /// <summary>Oublie les étapes les plus anciennes au-delà des bornes (jamais la dernière).</summary>
    private void Trim()
    {
        while (_undo.Count > Capacity || (_bytes > MaxBytes && _undo.Count > 1))
        {
            _bytes -= _undo.First!.Value.Length;
            _undo.RemoveFirst();
        }
    }
}
