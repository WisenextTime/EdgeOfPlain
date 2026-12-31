using System;
using System.Collections.Generic;
using EdgeOfPlain.MapEditor.Models;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>Bounded undo/redo history for tile edits and map resizes.</summary>
public sealed class MapUndoHistory
{
    private const int MaxEntries = 64;

    private readonly List<HistoryEntry> _undo = [];
    private readonly List<HistoryEntry> _redo = [];

    public event EventHandler? Changed;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public void RecordTileChanges(IReadOnlyList<TileCellChange> changes)
    {
        if (changes.Count == 0)
        {
            return;
        }

        var copy = new TileCellChange[changes.Count];
        for (var i = 0; i < changes.Count; i++)
        {
            copy[i] = changes[i];
        }

        Push(HistoryEntry.FromCells(copy));
    }

    public void RecordResize(ushort[,] oldTiles, ushort[,] newTiles)
    {
        ArgumentNullException.ThrowIfNull(oldTiles);
        ArgumentNullException.ThrowIfNull(newTiles);
        Push(HistoryEntry.FromResize(Clone(oldTiles), Clone(newTiles)));
    }

    public bool Undo(MapDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (_undo.Count == 0)
        {
            return false;
        }

        var entry = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        Apply(document, entry, undo: true);
        _redo.Add(entry);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Redo(MapDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (_redo.Count == 0)
        {
            return false;
        }

        var entry = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        Apply(document, entry, undo: false);
        _undo.Add(entry);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void Clear()
    {
        if (_undo.Count == 0 && _redo.Count == 0)
        {
            return;
        }

        _undo.Clear();
        _redo.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Push(HistoryEntry entry)
    {
        _undo.Add(entry);
        if (_undo.Count > MaxEntries)
        {
            _undo.RemoveAt(0);
        }

        _redo.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static void Apply(MapDocument document, HistoryEntry entry, bool undo)
    {
        if (entry.Cells is { } cells)
        {
            if (undo)
            {
                for (var i = cells.Length - 1; i >= 0; i--)
                {
                    var cell = cells[i];
                    document.Set(cell.X, cell.Y, cell.OldGid);
                }
            }
            else
            {
                for (var i = 0; i < cells.Length; i++)
                {
                    var cell = cells[i];
                    document.Set(cell.X, cell.Y, cell.NewGid);
                }
            }

            document.IsDirty = true;
            return;
        }

        var grid = undo ? entry.OldGrid! : entry.NewGrid!;
        document.ReplaceTiles(Clone(grid));
    }

    private static ushort[,] Clone(ushort[,] source)
    {
        var copy = new ushort[source.GetLength(0), source.GetLength(1)];
        Buffer.BlockCopy(source, 0, copy, 0, Buffer.ByteLength(source));
        return copy;
    }

    private readonly record struct HistoryEntry(TileCellChange[]? Cells, ushort[,]? OldGrid, ushort[,]? NewGrid)
    {
        public static HistoryEntry FromCells(TileCellChange[] cells) => new(cells, null, null);

        public static HistoryEntry FromResize(ushort[,] oldGrid, ushort[,] newGrid) => new(null, oldGrid, newGrid);
    }
}
