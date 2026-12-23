using System;
using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;
using Esri.ArcGISRuntime.UI.Controls;

namespace SingaporeMap;

// Handle coordinates are relative to the center, in screen directions.
internal readonly record struct ResizeHandle(int X, int Y);

internal sealed class SelectionFrame : Adorner
{
    private static readonly ResizeHandle[] Handles =
    [
        new(-1, -1), new(1, -1), new(1, 1), new(-1, 1),
        new(0, -1), new(1, 0), new(0, 1), new(-1, 0)
    ];
    private static readonly Pen Border = new(Brushes.MidnightBlue, 1.8) { DashStyle = DashStyles.Dot };
    private static readonly Pen Contrast = new(Brushes.White, 2.5);
    private static readonly Pen Outline = new(Brushes.MidnightBlue, 1.5);
    private static readonly Brush MarqueeFill = new SolidColorBrush(Color.FromArgb(42, 0, 145, 210));
    private Rect? marquee;
    private readonly MapView view;
    private Vector right, down;
    private int count;
    private bool visible;
    private bool canRotate;
    private Point RotationHandle => Center - down - down / down.Length * 28;
    public bool HitsRotation(Point point) =>
        visible && canRotate && (point - RotationHandle).LengthSquared <= 100;

    public Vector HandleDirection(ResizeHandle handle) =>
        right / right.Length * handle.X + down / down.Length * handle.Y;

    public Cursor? CursorAt(Point point)
    {
        if (HitsRotation(point)) return Cursors.Hand;
        if (Hit(point) is not { } handle) return null;
        var direction = HandleDirection(handle);
        var sector = (int)Math.Round(Math.Atan2(direction.Y, direction.X) * 4 / Math.PI);
        return ((sector + 4) % 4) switch
        {
            0 => Cursors.SizeWE, 1 => Cursors.SizeNWSE,
            2 => Cursors.SizeNS, _ => Cursors.SizeNESW
        };
    }
    public Point Center { get; private set; }

    public SelectionFrame(MapView view) : base(view)
    {
        this.view = view;
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    public void Refresh(GraphicSelection? selection, Rect? box = null)
    {
        marquee = box;
        canRotate = selection?.Selected != null && box == null;
        InvalidateVisual();
        if (selection == null || box != null || selection.Group.Count == 0)
        {
            MeasureGraphic(selection?.Selected, true, selection?.CurrentFrame);
            return;
        }

        var bounds = Rect.Empty;
        foreach (var member in selection.Group) bounds.Union(ScreenBounds(member));
        count = 0;
        visible = !bounds.IsEmpty;
        if (!visible) return;
        Center = bounds.TopLeft + (bounds.BottomRight - bounds.TopLeft) / 2;
        right = new Vector(bounds.Width / 2 + 5, 0);
        down = new Vector(0, bounds.Height / 2 + 5);
    }

    // Use symbol dimensions for labels and markers. Their geometry alone is a point.
    public Rect ScreenBounds(Graphic graphic)
    {
        MeasureGraphic(graphic, false);
        if (!visible) return Rect.Empty;
        var offset = new Vector(Math.Abs(right.X) + Math.Abs(down.X), Math.Abs(right.Y) + Math.Abs(down.Y));
        return new Rect(Center - offset, Center + offset);
    }

    private void MeasureGraphic(Graphic? graphic, bool padded, GraphicSelection.ShapeFrame? frame = null)
    {
        visible = false;
        count = 0;
        if (graphic?.Geometry is not { IsEmpty: false } geometry || view.SpatialReference == null) return;
        if (geometry is MapPoint point)
        {
            Center = view.LocationToScreen(point);
            if (graphic.Symbol is TextSymbol text)
            {
                var family = new FontFamily(string.IsNullOrWhiteSpace(text.FontFamily) ? "Segoe UI" : text.FontFamily);
                var font = new Typeface(family,
                    text.FontStyle == Esri.ArcGISRuntime.Symbology.FontStyle.Italic ? FontStyles.Italic : FontStyles.Normal,
                    text.FontWeight == Esri.ArcGISRuntime.Symbology.FontWeight.Bold ? FontWeights.Bold : FontWeights.Normal,
                    FontStretches.Normal);
                var layout = new FormattedText(text.Text, CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight, font, text.Size, Brushes.Black,
                    VisualTreeHelper.GetDpi(this).PixelsPerDip);
                var angle = text.Angle * Math.PI / 180;
                right = new Vector(Math.Cos(angle), Math.Sin(angle)) * (layout.Width / 2 + text.HaloWidth + (padded ? 4 : 0));
                down = new Vector(-Math.Sin(angle), Math.Cos(angle)) * (layout.Height / 2 + text.HaloWidth + (padded ? 3 : 0));
            }
            else
            {
                double size, degrees;
                if (graphic.Symbol is SimpleMarkerSymbol marker)
                {
                    size = marker.Size;
                    degrees = !padded && marker.Style == SimpleMarkerSymbolStyle.Circle ? 0 : marker.Angle;
                }
                else if (graphic.Symbol is MultilayerPointSymbol multi)
                {
                    size = multi.Size;
                    degrees = -multi.Angle;
                }
                else return;
                var half = size / 2 + (padded ? 6 : 0);
                var angle = degrees * Math.PI / 180;
                right = new Vector(Math.Cos(angle), Math.Sin(angle)) * half;
                down = new Vector(-Math.Sin(angle), Math.Cos(angle)) * half;
                count = 4;
            }
        }
        else
        {
            if ((frame?.Local.Extent ?? geometry.Extent) is not { } box) return;
            Point Screen(double x, double y)
            {
                var point = new MapPoint(x, y, box.SpatialReference);
                return view.LocationToScreen(frame == null ? point : (MapPoint)frame.ToMap(point));
            }
            var topLeft = Screen(box.XMin, box.YMax);
            var bottomRight = Screen(box.XMax, box.YMin);
            Center = topLeft + (bottomRight - topLeft) / 2;
            // Follow the map's rotation. Keep a gap for the stroke and small shapes.
            var horizontal = Screen(box.XMax, box.YMax) - topLeft;
            var vertical = Screen(box.XMin, box.YMin) - topLeft;
            var width = horizontal.Length;
            var height = vertical.Length;
            if (width < 1e-6) horizontal = new Vector(vertical.Y, -vertical.X);
            if (height < 1e-6) vertical = new Vector(-horizontal.Y, horizontal.X);
            horizontal.Normalize();
            vertical.Normalize();
            var stroke = graphic.Symbol switch
            {
                LineSymbol line => line.Width,
                MultilayerPolylineSymbol multi => LineWidths.Get(multi),
                SimpleFillSymbol or MultilayerPolygonSymbol => PolygonOutline.Width(graphic.Symbol),
                _ => 0
            };
            var margin = 5 + stroke / 2;
            right = horizontal * (padded ? Math.Max(13, width / 2 + margin) : width / 2);
            down = vertical * (padded ? Math.Max(13, height / 2 + margin) : height / 2);
            count = 8;
        }
        visible = double.IsFinite(Center.X + Center.Y + right.Length + down.Length);
    }

    private Point Position(ResizeHandle handle) => Center + right * handle.X + down * handle.Y;

    public ResizeHandle? Hit(Point point)
    {
        if (!visible) return null;
        for (int i = 0; i < count; i++)
            if ((point - Position(Handles[i])).LengthSquared <= 49) return Handles[i];
        return null;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (marquee is { } box)
        {
            dc.DrawRectangle(MarqueeFill, Contrast, box);
            dc.DrawRectangle(null, Border, box);
            return;
        }
        if (!visible) return;
        if (canRotate)
        {
            var knob = RotationHandle;
            dc.DrawLine(Contrast, Center - down, knob);
            dc.DrawLine(Outline, Center - down, knob);
            dc.DrawEllipse(Brushes.White, Outline, knob, 9, 9);
            var arrow = new FormattedText("\u21BB", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, new Typeface("Segoe UI Symbol"), 15,
                Brushes.MidnightBlue, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(arrow, knob - new Vector(arrow.Width / 2, arrow.Height / 2));
        }
        for (int i = 0; i < 4; i++)
        {
            var a = Position(Handles[i]);
            var b = Position(Handles[(i + 1) % 4]);
            dc.DrawLine(Contrast, a, b);
            dc.DrawLine(Border, a, b);
        }
        for (int i = 0; i < count; i++)
        {
            var p = Position(Handles[i]);
            dc.DrawRectangle(Brushes.White, Outline, new Rect(p.X - 4, p.Y - 4, 8, 8));
        }
    }
}
