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
    private GraphicsOverlay? storeOverlay;
    private readonly string storeDirectory = StoreReader.ResolveDirectory(AppContext.BaseDirectory);
    private int saveVersion;
    private bool writing;
    private bool disposed;

    public MapViewModel()
    {
        OpenCommand = new AsyncCommand(OpenAsync);
        SaveCommand = new AsyncCommand(SaveAsync, CanWrite);
        PublishCommand = new AsyncCommand(PublishAsync, CanWrite);
        CloseCommand = new DelegateCommand(Dispose);
    }

    public AsyncCommand OpenCommand { get; }
    public AsyncCommand SaveCommand { get; }
    public AsyncCommand PublishCommand { get; }
    public string? SaveStatus
    {
        get => GetValue<string?>();
        private set => SetValue(value);
    }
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

    private bool CanWrite() => !disposed && storeOverlay != null && !writing;

    private void SetWriting(bool value)
    {
        writing = value;
        SaveCommand.RaiseCanExecuteChanged();
        PublishCommand.RaiseCanExecuteChanged();
    }

    private Task PublishAsync() => WriteAsync("Publishing…", "publish", async () =>
    {
        var count = await Task.Run(() => StorePublisher.PublishAsync(storeDirectory));
        return $"Published {count} graphics to store.json";
    });

    private Task SaveAsync() => WriteAsync("Saving…", "save local.json", async () =>
    {
        // Snapshot only committed graphics on the UI thread. Exclude sketch overlays.
        var snapshot = storeOverlay!.Graphics.Concat(Annotations.Overlay.Graphics).Select(graphic =>
        {
            var source = graphic.Attributes.TryGetValue("StoreIndex", out var index) && index is int i
                ? Items[i].Styles : null;
            return StoreWriter.Capture(graphic, source);
        }).ToArray();
        var path = Path.Combine(storeDirectory, "local.json");
        await Task.Run(() => StoreWriter.WriteAsync(path, snapshot));
        return $"Saved {snapshot.Length} graphics to local.json";
    });

    private async Task WriteAsync(string progress, string action, Func<Task<string>> write)
    {
        if (!CanWrite()) return;
        SetWriting(true);
        var version = ++saveVersion;
        SaveStatus = progress;
        try
        {
            SaveStatus = await write();
            _ = ClearSaveStatusAsync(version);
        }
        catch (Exception ex)
        {
            SaveStatus = $"Could not {action}. {ex.Message}";
        }
        finally { SetWriting(false); }
    }

    private async Task ClearSaveStatusAsync(int version)
    {
        await Task.Delay(3500);
        if (!disposed && version == saveVersion) SaveStatus = null;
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

            var items = await StoreReader.ReadStartupAsync(storeDirectory);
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
                // Store data can be geographic while drawings use the map projection.
                var reference = maps[0].SpatialReference!;
                var bounds = GeometryEngine.CombineExtents(overlay.Graphics.Select(g =>
                    GeometryEngine.Project(g.Geometry!.Extent!, reference)));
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
            storeOverlay = overlay;
            SetWriting(false);
        }
        catch (Exception ex)
        {
            Overlays.Clear();
            Annotations.Overlay.Graphics.Clear();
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

