using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DevExpress.Mvvm;
using Esri.ArcGISRuntime.Mapping;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.UI;
using SingaporeMap.Store;

namespace SingaporeMap;

public sealed class MapViewModel : ViewModelBase, IDisposable
{
    private MobileMapPackage? package;
    private bool disposed;

    public MapViewModel()
    {
        OpenCommand = new AsyncCommand(OpenAsync);
        CloseCommand = new DelegateCommand(Dispose);
    }

    public AsyncCommand OpenCommand { get; }
    public DelegateCommand CloseCommand { get; }
    public AnnotationViewModel Annotations { get; } = new();
    public GraphicsOverlayCollection Overlays { get; } = new();
    public StoreGeometry[] Items { get; private set; } = [];
    public PolygonPreset[][] PolygonPresetRows
    {
        get => GetValue<PolygonPreset[][]>();
        private set => SetValue(value);
    }

    public LinePreset[][] LinePresetRows
    {
        get => GetValue<LinePreset[][]>();
        private set => SetValue(value);
    }

    public TextPreset[][] TextPresetRows
    {
        get => GetValue<TextPreset[][]>();
        private set => SetValue(value);
    }

    public PointPreset[][] PointPresetRows
    {
        get => GetValue<PointPreset[][]>();
        private set => SetValue(value);
    }

    public Map[] Maps
    {
        get => GetValue<Map[]>();
        private set => SetValue(value);
    }

    public Map? SelectedMap
    {
        get => GetValue<Map?>();
        set => SetValue(value);
    }

    public string? Error
    {
        get => GetValue<string?>();
        private set => SetValue(value);
    }

    private async Task OpenAsync()
    {
        if (disposed || package != null) return;
        Error = null;
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Singapore.mmpk");
            if (!File.Exists(path))
                throw new FileNotFoundException($"Map package missing at {path}");

            var items = await StoreReader.ReadAsync(Path.Combine(AppContext.BaseDirectory, "store.json"));
            if (disposed) return;
            var catalog = await MobileStyleCatalog.OpenAsync(Path.Combine(AppContext.BaseDirectory, "MobileStyles.stylx"));
            if (disposed) return;
            var overlay = await StoreGraphics.CreateOverlayAsync(items, catalog);
            if (disposed) return;
            var opened = await MobileMapPackage.OpenAsync(path);
            if (disposed)
            {
                opened.Close();
                return;
            }

            // Keep the package open while the map view reads its vector tiles.
            package = opened;
            var maps = opened.Maps.ToArray();
            if (maps.Length == 0)
                throw new InvalidDataException("Singapore.mmpk contains no maps.");

            foreach (var map in maps)
            {
                await map.LoadAsync();
                if (disposed) return;
                var basemap = map.Basemap ?? throw new InvalidDataException("The map has no basemap.");
                foreach (var layer in basemap.BaseLayers)
                {
                    await layer.LoadAsync();
                    if (disposed) return;
                }
            }

            if (items.Length > 0)
            {
                var bounds = GeometryEngine.CombineExtents(overlay.Graphics.Select(g => g.Geometry!));
                var padded = new Envelope(bounds.GetCenter(), Math.Max(bounds.Width, 0.001) * 1.2,
                    Math.Max(bounds.Height, 0.001) * 1.2);
                foreach (var map in maps)
                    map.InitialViewpoint = new Viewpoint(padded);
            }
            Items = items;
            PointPresetRows = catalog.PointRows;
            LinePresetRows = catalog.LineRows;
            PolygonPresetRows = catalog.PolygonRows;
            TextPresetRows = catalog.TextRows;
            Overlays.Add(overlay);
            Overlays.Add(Annotations.Overlay);
            Overlays.Add(Annotations.Sketch.Overlay);
            Overlays.Add(Annotations.Circle.Overlay);
            Overlays.Add(Annotations.Ellipse.Overlay);
            Maps = maps;
            SelectedMap = maps.FirstOrDefault(m =>
                m.Item?.Title?.Contains("Day", StringComparison.OrdinalIgnoreCase) == true) ?? maps[0];
        }
        catch (Exception ex)
        {
            Overlays.Clear();
            package?.Close();
            package = null;
            Error = ex.Message;
        }
    }

    public void Dispose()
    {
        disposed = true;
        Annotations.CancelCommand.Execute(null);
        SelectedMap = null;
        Overlays.Clear();
        package?.Close();
        package = null;
    }
}

