using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Meridian.Manager.ViewModels;

namespace Meridian.Manager.Views;

/// <summary>
/// The Play page's hero: install health drawn as a meridian. One line runs through numbered points
/// (MD-1 game, MD-2 hook, MD-3 loader, MD-4+ mods) and leaves the control's right edge at mid-height,
/// where the Play button sits. A filled point works; an open point is off or not reached; where
/// something blocks, the line breaks and continues only as a faint dotted trace.
/// </summary>
public sealed class ChannelView : Control
{
    public static readonly StyledProperty<IReadOnlyList<ChannelPoint>?> PointsProperty =
        AvaloniaProperty.Register<ChannelView, IReadOnlyList<ChannelPoint>?>(nameof(Points));

    public IReadOnlyList<ChannelPoint>? Points
    {
        get => GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    private const double HighY = 40, LowY = 80, EndY = 60, LeftPad = 18, LabelTop = 118;

    static ChannelView()
    {
        AffectsRender<ChannelView>(PointsProperty);
        AffectsMeasure<ChannelView>(PointsProperty);
    }

    public ChannelView()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 800 : availableSize.Width, 210);

    private IBrush Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out object? value) && value is IBrush brush ? brush : Brushes.Gray;

    private FontFamily Font => this.TryFindResource("UiFont", ActualThemeVariant, out object? f) && f is FontFamily family ? family : FontFamily.Default;

    public override void Render(DrawingContext context)
    {
        IReadOnlyList<ChannelPoint> points = Points ?? [];
        if (points.Count == 0)
            return;

        double width = Bounds.Width;
        double spacing = points.Count == 1 ? 0 : Math.Min(240, (width - LeftPad - 120) / (points.Count - 1));
        var pos = new Point[points.Count];
        for (int i = 0; i < points.Count; i++)
            pos[i] = new Point(LeftPad + i * spacing, i % 2 == 0 ? LowY : HighY);
        var end = new Point(width, EndY);

        IBrush primary = Brush("PrimaryBrush"), faint = Brush("FaintBrush"), line = Brush("LineBrush"), bg = Brush("BgBrush");
        var solid = new Pen(primary, 3);
        var dotted = new Pen(faint, 2, new DashStyle([1, 3.5], 0), PenLineCap.Round);
        bool checking = points.All(p => p.Kind == PointKind.Waiting);
        if (checking)
            dotted = new Pen(line, 3);

        // The first point the channel can't pass: everything after it is only a trace.
        int stop = -1;
        for (int i = 0; i < points.Count; i++)
            if (points[i].Kind is PointKind.Blocked or PointKind.Missing or PointKind.Waiting)
            {
                stop = i;
                break;
            }

        for (int i = 0; i < points.Count; i++)
        {
            Point a = pos[i];
            Point b = i + 1 < points.Count ? pos[i + 1] : end;
            int target = i + 1 < points.Count ? i + 1 : -1;
            (Point c1, Point c2) = Controls(a, b);

            if (stop >= 0 && i >= stop)
            {
                context.DrawGeometry(null, dotted, Curve(a, c1, c2, b, 0, 1));
                continue;
            }
            if (stop >= 0 && target == stop)
            {
                // Flows most of the way, then breaks short of the blocked point; a trace bridges the gap.
                context.DrawGeometry(null, solid, Curve(a, c1, c2, b, 0, 0.62));
                context.DrawGeometry(null, dotted, Curve(a, c1, c2, b, 0.62, 1));
                continue;
            }
            double from = points[i].Kind == PointKind.Failed ? 0.16 : 0;
            double to = target >= 0 && points[target].Kind == PointKind.Failed ? 0.84 : 1;
            context.DrawGeometry(null, solid, Curve(a, c1, c2, b, from, to));
        }

        for (int i = 0; i < points.Count; i++)
            DrawPoint(context, points[i], pos[i], bg, primary, faint);

        double labelWidth = Math.Max(90, (points.Count == 1 ? width : spacing) - 14);
        for (int i = 0; i < points.Count; i++)
            DrawLabel(context, points[i], new Point(pos[i].X - 10, LabelTop), labelWidth);
    }

    private void DrawPoint(DrawingContext context, ChannelPoint p, Point at, IBrush bg, IBrush primary, IBrush faint)
    {
        switch (p.Kind)
        {
            case PointKind.Healthy:
                context.DrawEllipse(primary, new Pen(bg, 3), at, 10.5, 10.5);
                break;
            case PointKind.Off:
            case PointKind.Waiting:
                context.DrawEllipse(bg, new Pen(faint, 2), at, 7, 7);
                break;
            case PointKind.Failed:
            case PointKind.Missing:
                context.DrawEllipse(bg, new Pen(Brush("ErrorBrush"), 3), at, 8, 8);
                break;
            case PointKind.Blocked:
                context.DrawEllipse(bg, new Pen(Brush("AttentionBrush"), 3), at, 8, 8);
                break;
        }
    }

    private void DrawLabel(DrawingContext context, ChannelPoint p, Point origin, double width)
    {
        string codeKey = p.Kind switch
        {
            PointKind.Healthy => "PrimaryBrush",
            PointKind.Blocked => "AttentionBrush",
            PointKind.Failed or PointKind.Missing => "ErrorBrush",
            _ => "FaintBrush",
        };
        string titleKey = p.Kind is PointKind.Waiting or PointKind.Off ? "MutedBrush" : "TextBrush";

        double y = origin.Y;
        y += Text(context, p.Code, 12, FontWeight.SemiBold, codeKey, origin.X, y, width) + 8;
        // Narrow columns (many mods) get a slightly smaller title that may wrap to two lines.
        double titleSize = width < 170 ? 15 : 16;
        y += Text(context, p.Title, titleSize, FontWeight.SemiBold, titleKey, origin.X, y, width, lines: 2) + 4;
        if (p.Detail.Length > 0)
            y += Text(context, p.Detail, 13, FontWeight.Normal, Tones.Key(p.DetailTone), origin.X, y, width) + 2;
        if (p.Detail2.Length > 0)
            Text(context, p.Detail2, 13, FontWeight.Normal, "MutedBrush", origin.X, y, width);
    }

    private double Text(DrawingContext context, string text, double size, FontWeight weight, string brushKey, double x, double y, double width, int lines = 1)
    {
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(Font, FontStyle.Normal, weight), size, Brush(brushKey))
        {
            MaxTextWidth = width,
            MaxLineCount = lines,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        context.DrawText(formatted, new Point(x, y));
        return formatted.Height;
    }

    /// <summary>Horizontal tangents at both ends: the gentle wave of a channel on a chart.</summary>
    private static (Point, Point) Controls(Point a, Point b)
    {
        double dx = (b.X - a.X) / 2;
        return (new Point(a.X + dx, a.Y), new Point(b.X - dx, b.Y));
    }

    /// <summary>The part of a cubic Bezier between t0 and t1.</summary>
    private static Geometry Curve(Point p0, Point p1, Point p2, Point p3, double t0, double t1)
    {
        var g = new StreamGeometry();
        using StreamGeometryContext ctx = g.Open();
        const int steps = 48;
        ctx.BeginFigure(At(p0, p1, p2, p3, t0), false);
        for (int i = 1; i <= steps; i++)
            ctx.LineTo(At(p0, p1, p2, p3, t0 + (t1 - t0) * i / steps));
        ctx.EndFigure(false);
        return g;
    }

    private static Point At(Point p0, Point p1, Point p2, Point p3, double t)
    {
        double u = 1 - t;
        return new Point(
            u * u * u * p0.X + 3 * u * u * t * p1.X + 3 * u * t * t * p2.X + t * t * t * p3.X,
            u * u * u * p0.Y + 3 * u * u * t * p1.Y + 3 * u * t * t * p2.Y + t * t * t * p3.Y);
    }
}
