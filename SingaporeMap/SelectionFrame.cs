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
internal readonly record struct ResizeHandle(int X, int Y)
{
    public Cursor Cursor => X == 0 ? Cursors.SizeNS : Y == 0 ? Cursors.SizeWE :
        X == Y ? Cursors.SizeNWSE : Cursors.SizeNESW;
}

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
        InvalidateVisual();
        if (selection == null || box != null || selection.Group.Count == 0)
        {
            MeasureGraphic(selection?.Selected, true);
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

    private void MeasureGraphic(Graphic? graphic, bool padded)
    {
        visible = false;
        count = 0;
        if (graphic?.Geometry is not { IsEmpty: false } geometry || view.SpatialReference == null) return;
        if (geometry is MapPoint point)
        {
            Center = view.LocationToScreen(point);
            if (graphic.Symbol is TextSymbol text)
            {
                var font = new Typeface(string.IsNullOrWhiteSpace(text.FontFamily) ? "Segoe UI" : text.FontFamily);
                var layout = new FormattedText(text.Text, CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight, font, text.Size, Brushes.Black,
                    VisualTreeHelper.GetDpi(this).PixelsPerDip);
                var angle = text.Angle * Math.PI / 180;
                right = new Vector(Math.Cos(angle), Math.Sin(angle)) * (layout.Width / 2 + text.HaloWidth + (padded ? 4 : 0));
                down = new Vector(-Math.Sin(angle), Math.Cos(angle)) * (layout.Height / 2 + text.HaloWidth + (padded ? 3 : 0));
            }
            else if (graphic.Symbol is SimpleMarkerSymbol marker)
            {
                var half = marker.Size / 2 + (padded ? 6 : 0);
                right = new Vector(half, 0);
                down = new Vector(0, half);
                count = 4;
            }
            else return;
        }
        else
        {
            if (geometry.Extent is not { } box) return;
            Point Screen(double x, double y) => view.LocationToScreen(new MapPoint(x, y, box.SpatialReference));
            var topLeft = Screen(box.XMin, box.YMax);
            var bottomRight = Screen(box.XMax, box.YMin);
            Center = topLeft + (bottomRight - topLeft) / 2;
            // Follow the map's rotation. Keep a gap for the stroke and small shapes.
            var horizontal = Screen(box.XMax, box.YMax) - topLeft;
            var vertical = Screen(box.XMin, box.YMin) - topLeft;
            var width = horizontal.Length;
            var height = vertical.Length;
            if (width == 0) horizontal = new Vector(vertical.Y, -vertical.X);
            if (height == 0) vertical = new Vector(-horizontal.Y, horizontal.X);
            horizontal.Normalize();
            vertical.Normalize();
            right = horizontal * (padded ? Math.Max(13, width / 2 + 5) : width / 2);
            down = vertical * (padded ? Math.Max(13, height / 2 + 5) : height / 2);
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
