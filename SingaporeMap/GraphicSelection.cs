using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.UI;

namespace SingaporeMap;

public sealed class GraphicSelection
{
    public Graphic? Selected { get; private set; }
    private Geometry? original;
    private MapPoint? anchor;

    public void Begin(Graphic? hit, MapPoint location)
    {
        Clear();
        if (hit?.Geometry is not { } geometry) return;
        anchor = InReference(location, geometry.SpatialReference);
        original = geometry;
        Selected = hit;
        hit.IsSelected = true;
    }

    public void Move(MapPoint location)
    {
        if (Selected == null || original == null || anchor == null) return;
        var current = InReference(location, original.SpatialReference);
        // Translate from the original grab point on each frame to avoid accumulated drift.
        Selected.Geometry = GeometryEngine.Move(original, current.X - anchor.X, current.Y - anchor.Y);
    }

    public void End(bool cancel = false)
    {
        if (cancel && Selected != null && original != null) Selected.Geometry = original;
        original = null;
        anchor = null;
    }

    public void Clear()
    {
        End(cancel: true);
        if (Selected != null) Selected.IsSelected = false;
        Selected = null;
    }

    private static MapPoint InReference(MapPoint point, SpatialReference? sr) =>
        sr == null || sr.Equals(point.SpatialReference)
            ? point : (MapPoint)GeometryEngine.Project(point, sr);
}
