using System.Globalization;
using SarifDesk.Web.Api;

namespace SarifDesk.Web.Components;

/// <summary>
/// Pure SVG coordinate mapping for a findings trend chart (open/total, new, fixed series).
/// </summary>
public sealed class TrendChartGeometry
{
    /// <summary>SVG viewBox width.</summary>
    public const int Width = 600;
    /// <summary>SVG viewBox height.</summary>
    public const int Height = 220;
    /// <summary>Left plot margin.</summary>
    public const double Left = 12;
    /// <summary>Right plot margin.</summary>
    public const double Right = 20;
    /// <summary>Top plot margin.</summary>
    public const double Top = 20;
    /// <summary>Bottom plot margin.</summary>
    public const double Bottom = 32;
    /// <summary>Inner plot width.</summary>
    public const double PlotWidth = Width - Left - Right;
    /// <summary>Inner plot height.</summary>
    public const double PlotHeight = Height - Top - Bottom;

    /// <summary>Fixed SVG viewBox attribute value.</summary>
    public string ViewBox => $"0 0 {Width} {Height}";
    /// <summary>True when there are no trend points.</summary>
    public bool IsEmpty { get; }
    /// <summary>True when there is exactly one trend point (rendered as a dot).</summary>
    public bool IsSinglePoint { get; }
    /// <summary>Maximum Y value across all series.</summary>
    public int MaxY { get; }
    /// <summary>Polyline points for the open/total series.</summary>
    public string OpenPoints { get; }
    /// <summary>Polyline points for the new series.</summary>
    public string NewPoints { get; }
    /// <summary>Polyline points for the fixed series.</summary>
    public string FixedPoints { get; }
    /// <summary>Single-point dot for the open/total series.</summary>
    public ChartPoint? OpenDot { get; }
    /// <summary>Single-point dot for the new series.</summary>
    public ChartPoint? NewDot { get; }
    /// <summary>Single-point dot for the fixed series.</summary>
    public ChartPoint? FixedDot { get; }
    /// <summary>Whole-number Y-axis ticks starting at 0.</summary>
    public IReadOnlyList<YAxisTick> YTicks { get; }

    private TrendChartGeometry(
        bool isEmpty,
        bool isSinglePoint,
        int maxY,
        string openPoints,
        string newPoints,
        string fixedPoints,
        ChartPoint? openDot,
        ChartPoint? newDot,
        ChartPoint? fixedDot,
        IReadOnlyList<YAxisTick> yTicks)
    {
        IsEmpty = isEmpty;
        IsSinglePoint = isSinglePoint;
        MaxY = maxY;
        OpenPoints = openPoints;
        NewPoints = newPoints;
        FixedPoints = fixedPoints;
        OpenDot = openDot;
        NewDot = newDot;
        FixedDot = fixedDot;
        YTicks = yTicks;
    }

    /// <summary>Maps ordered (oldest-first) trend points into SVG coordinates.</summary>
    public static TrendChartGeometry From(IReadOnlyList<TrendPoint> points)
    {
        if (points.Count == 0)
        {
            return new TrendChartGeometry(
                isEmpty: true,
                isSinglePoint: false,
                maxY: 0,
                openPoints: string.Empty,
                newPoints: string.Empty,
                fixedPoints: string.Empty,
                openDot: null,
                newDot: null,
                fixedDot: null,
                yTicks: []);
        }

        var maxVal = 0;
        foreach (var p in points)
        {
            if (p.Total > maxVal) maxVal = p.Total;
            if (p.New > maxVal) maxVal = p.New;
            if (p.Fixed > maxVal) maxVal = p.Fixed;
        }

        var ticks = BuildTicks(maxVal);
        var scaleMax = maxVal == 0 ? 1 : maxVal;

        double MapY(int value) =>
            maxVal == 0
                ? Top + PlotHeight
                : Top + PlotHeight - ((double)value / scaleMax * PlotHeight);

        if (points.Count == 1)
        {
            var p = points[0];
            var cx = Left + (PlotWidth / 2.0);
            var openDot = new ChartPoint(cx, MapY(p.Total));
            var newDot = new ChartPoint(cx, MapY(p.New));
            var fixedDot = new ChartPoint(cx, MapY(p.Fixed));
            return new TrendChartGeometry(
                isEmpty: false,
                isSinglePoint: true,
                maxY: maxVal,
                openPoints: openDot.Pair,
                newPoints: newDot.Pair,
                fixedPoints: fixedDot.Pair,
                openDot: openDot,
                newDot: newDot,
                fixedDot: fixedDot,
                yTicks: ticks);
        }

        var openList = new List<string>(points.Count);
        var newList = new List<string>(points.Count);
        var fixedList = new List<string>(points.Count);
        var step = PlotWidth / (points.Count - 1);

        for (var i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var x = Left + (i * step);
            openList.Add(FormatPair(x, MapY(p.Total)));
            newList.Add(FormatPair(x, MapY(p.New)));
            fixedList.Add(FormatPair(x, MapY(p.Fixed)));
        }

        return new TrendChartGeometry(
            isEmpty: false,
            isSinglePoint: false,
            maxY: maxVal,
            openPoints: string.Join(' ', openList),
            newPoints: string.Join(' ', newList),
            fixedPoints: string.Join(' ', fixedList),
            openDot: null,
            newDot: null,
            fixedDot: null,
            yTicks: ticks);
    }

    /// <summary>Formats a number with invariant culture so SVG attributes never use a comma decimal.</summary>
    public static string Fmt(double value) =>
        value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string FormatPair(double x, double y) =>
        $"{Fmt(x)},{Fmt(y)}";

    private static List<YAxisTick> BuildTicks(int maxVal)
    {
        var bottomY = Top + PlotHeight;
        if (maxVal <= 0)
        {
            return [MakeTick(0, bottomY)];
        }

        if (maxVal == 1)
        {
            return
            [
                MakeTick(0, bottomY),
                MakeTick(1, Top),
            ];
        }

        var mid = maxVal / 2;
        var midY = Top + PlotHeight - ((double)mid / maxVal * PlotHeight);
        return
        [
            MakeTick(0, bottomY),
            MakeTick(mid, midY),
            MakeTick(maxVal, Top),
        ];
    }

    private static YAxisTick MakeTick(int value, double y) =>
        new(value, Fmt(y), $"{Fmt(y / Height * 100.0)}%");

    /// <summary>A 2D point in SVG coordinates formatted with invariant culture.</summary>
    public sealed record ChartPoint(double X, double Y)
    {
        /// <summary>Invariant-culture X coordinate.</summary>
        public string XText => Fmt(X);
        /// <summary>Invariant-culture Y coordinate.</summary>
        public string YText => Fmt(Y);
        /// <summary>Invariant-culture "x,y" pair.</summary>
        public string Pair => $"{XText},{YText}";
    }

    /// <summary>A whole-number Y-axis tick, its SVG Y coordinate, and its percentage Y position.</summary>
    public sealed record YAxisTick(int Value, string YText, string YPercentText);
}
