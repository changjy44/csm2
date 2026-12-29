using System;
using System.Collections.Generic;
using System.Linq;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;

namespace SingaporeMap;

// Each entry reverses one user action. Entries run newest first, so the map is
// always in the state that immediately followed the action being reversed.
public sealed class UndoHistory
{
    // Typing, spinning a value or dragging in the color gradient raises many small edits.
    private static readonly TimeSpan MergeWindow = TimeSpan.FromSeconds(1);
    private readonly Stack<Action> steps = new();
    private (Graphic Graphic, string Property)? lastEdit;
    private long lastEditTime;

    public bool CanUndo => steps.Count > 0;
    public event EventHandler? Changed;

    public void Undo()
    {
        if (!steps.TryPop(out var revert)) return;
        lastEdit = null;
        revert();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Push(Action revert)
    {
        lastEdit = null;
        steps.Push(revert);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Add(GraphicsOverlay overlay, Graphic graphic)
    {
        overlay.Graphics.Add(graphic);
        Push(() => overlay.Graphics.Remove(graphic));
    }

    public void Delete(IEnumerable<Graphic> graphics)
    {
        // Positions determine the drawing order and the order in the saved file.
        var removed = graphics.Where(g => g.GraphicsOverlay != null)
            .Select(g => (Graphic: g, g.GraphicsOverlay!.Graphics, Index: g.GraphicsOverlay.Graphics.IndexOf(g)))
            .OrderBy(entry => entry.Index).ToArray();
        if (removed.Length == 0) return;
        foreach (var (graphic, owner, _) in removed) owner.Remove(graphic);
        Push(() =>
        {
            foreach (var (graphic, owner, index) in removed) owner.Insert(index, graphic);
        });
    }

    internal void Record(GraphicState[] before) => Push(() =>
    {
        foreach (var state in before) state.Restore();
    });

    // Call before changing the style. Quick successive edits to a property form one step.
    internal void RecordStyle(Graphic graphic, string? property)
    {
        var now = Environment.TickCount64;
        var merge = property != null && lastEdit == (graphic, property) &&
            now - lastEditTime < MergeWindow.TotalMilliseconds;
        if (!merge) Record([GraphicState.Capture(graphic)]);
        lastEdit = property == null ? null : (graphic, property);
        lastEditTime = now;
    }
}

internal sealed record GraphicState(Graphic Graphic, Geometry? Geometry, double Rotation,
    Symbol? Symbol, SymbolPreset? Preset)
{
    // Symbols are edited in place, so keep a copy. Moves do not need one.
    public static GraphicState Capture(Graphic graphic, bool includeSymbol = true) =>
        new(graphic, graphic.Geometry, GraphicSelection.RotationOf(graphic),
            includeSymbol ? Copy(graphic.Symbol) : null, GraphicStyleViewModel.PresetFor(graphic));

    private static Symbol? Copy(Symbol? symbol)
    {
        var copy = symbol?.Clone();
        // Clone shares the outline object, which the style editor changes in place.
        if (copy is SimpleFillSymbol { Outline: { } outline } fill)
            fill.Outline = (LineSymbol)outline.Clone();
        return copy;
    }

    public void Restore()
    {
        Graphic.Geometry = Geometry;
        GraphicSelection.RestoreRotation(Graphic, Rotation);
        if (Symbol == null) return;
        Graphic.Symbol = Symbol;
        GraphicStyleViewModel.RestorePreset(Graphic, Preset);
    }
}
