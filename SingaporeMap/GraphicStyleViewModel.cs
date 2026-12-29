using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using DevExpress.Mvvm;
using Esri.ArcGISRuntime.UI;
using SingaporeMap.Store;
using MediaColor = System.Windows.Media.Color;

namespace SingaporeMap;

public abstract class GraphicStyleViewModel(Graphic graphic) : BindableBase
{
    internal Graphic Graphic { get; } = graphic;
    internal UndoHistory? History { get; init; }

    // Pass no property for a one-off change which should always be its own undo step.
    protected void BeforeEdit(string? property = null) => History?.RecordStyle(Graphic, property);

    // Gallery entries are shared. Keep the applied preset with the graphic across selections.
    private static readonly ConditionalWeakTable<Graphic, SymbolPreset> presets = new();

    internal static void RememberPreset(Graphic graphic, SymbolPreset preset) =>
        presets.AddOrUpdate(graphic, preset);

    internal static void RestorePreset(Graphic graphic, SymbolPreset? preset)
    {
        if (preset == null) presets.Remove(graphic);
        else RememberPreset(graphic, preset);
    }

    internal static SymbolPreset? PresetFor(Graphic graphic) =>
        presets.TryGetValue(graphic, out var preset) ? preset : null;

    public SymbolPreset? SelectedPreset
    {
        get => PresetFor(Graphic);
        protected set
        {
            if (value == null || value == SelectedPreset) return;
            RememberPreset(Graphic, value);
            RaisePropertyChanged(nameof(SelectedPreset));
        }
    }
    public abstract string Title { get; }
    public virtual string SizeLabel => "Size (pt)";
    public virtual decimal MinimumSize => 0.01m;
    public virtual string ColorLabel => "Color";
    internal abstract double SizeInDips { get; set; }
    protected abstract Color SymbolColor { get; set; }

    public decimal Size
    {
        get => RoundPoints((decimal)(SizeInDips / StoreSymbols.DipsPerPoint));
        set
        {
            value = RoundPoints(value);
            if (value < MinimumSize || value == Size) return;
            BeforeEdit(nameof(Size));
            SizeInDips = (double)value * StoreSymbols.DipsPerPoint;
        }
    }

    private static decimal RoundPoints(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    internal static double RoundSizeInDips(double size) =>
        (double)RoundPoints((decimal)(size / StoreSymbols.DipsPerPoint)) * StoreSymbols.DipsPerPoint;

    public MediaColor Swatch
    {
        get
        {
            var color = SymbolColor;
            return color.A == 0 ? System.Windows.Media.Colors.Transparent :
                MediaColor.FromRgb(color.R, color.G, color.B);
        }
        set
        {
            if (value == Swatch) return;
            BeforeEdit(nameof(Swatch));
            var color = SymbolColor;
            SymbolColor = Color.FromArgb(color.A == 0 ? 255 : color.A, value.R, value.G, value.B);
            RaisePropertyChanged(nameof(Swatch));
        }
    }
}
