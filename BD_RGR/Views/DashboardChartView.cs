using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using BD_RGR.Models;
using BD_RGR.Services;
using BD_RGR.ViewModels;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.Drawing;
using LiveChartsCore.Kernel;
using LiveChartsCore.Kernel.Sketches;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.SKCharts;
using LiveChartsCore.SkiaSharpView.VisualElements;
using LiveChartsCore.SkiaSharpView.WPF;
using SkiaSharp;
using ChartMargin = LiveChartsCore.Measure.Margin;

namespace BD_RGR.Views;

public sealed class DashboardChartView : ContentControl
{
    private const float DonutInnerRadius = 58;
    private sealed record Slice(int Index, double Value);

    private sealed class DonutLabel(float verticalOffset) : DrawnLabelVisual
    {
        protected override void Measure(Chart chart)
        {
            Label.X = chart.DrawMarginLocation.X + chart.DrawMarginSize.Width / 2;
            Label.Y = chart.DrawMarginLocation.Y + chart.DrawMarginSize.Height / 2 + verticalOffset;
        }
    }

    public static readonly DependencyProperty PlotProperty = Register<DashboardPlot>(nameof(Plot));
    public static readonly DependencyProperty HeatMapProperty = Register<DashboardHeatMap>(nameof(HeatMap));
    public static readonly DependencyProperty ScopeProperty = Register(nameof(Scope), "");
    private static readonly DependencyProperty[] Accents =
    [
        Register<Brush>("ChartBar"), Register<Brush>("ChartSecond"),
        Register<Brush>("ChartThird"), Register<Brush>("ChartFourth")
    ];
    private static readonly SKTypeface Typeface = SKTypeface.FromFamilyName("Segoe UI") ?? SKTypeface.Default;
    private static readonly SKTypeface BoldTypeface = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold) ?? Typeface;
    private DispatcherOperation? _update;
    private int _heatOffset;
    private int _heatColumnCount;

    public DashboardChartView()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        SetResourceReference(BackgroundProperty, "PaperBrush");
        SetResourceReference(ForegroundProperty, "InkBrush");
        SetResourceReference(BorderBrushProperty, "BorderBrush");
        SetResourceReference(FontSizeProperty, "UiFontSize");
        SetResourceReference(Accents[0], "ChartBarBrush");
        SetResourceReference(Accents[1], "ChartSecondBrush");
        SetResourceReference(Accents[2], "ChartThirdBrush");
        SetResourceReference(Accents[3], "ChartFourthBrush");
        Loaded += (_, _) => ScheduleUpdate();
    }

    public DashboardPlot? Plot { get => (DashboardPlot?)GetValue(PlotProperty); set => SetValue(PlotProperty, value); }
    public DashboardHeatMap? HeatMap { get => (DashboardHeatMap?)GetValue(HeatMapProperty); set => SetValue(HeatMapProperty, value); }
    public string Scope { get => (string)GetValue(ScopeProperty); set => SetValue(ScopeProperty, value); }
    public bool CanExport => Plot is { HasValues: true } || HeatMap is { IsEmpty: false };
    public event Action<string, string>? DrillRequested;

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == LanguageProperty || e.Property == BackgroundProperty || e.Property == ForegroundProperty ||
            e.Property == BorderBrushProperty || e.Property == FontSizeProperty)
            ScheduleUpdate();
    }

    private void ScheduleUpdate()
    {
        if (!IsLoaded || _update?.Status == DispatcherOperationStatus.Pending)
            return;
        _update = Dispatcher.InvokeAsync(() =>
        {
            if (IsLoaded)
                BuildChart();
        }, DispatcherPriority.Loaded);
    }

    private void BuildChart()
    {
        if (Plot is { HasValues: true } plot)
        {
            ContentControl control = plot.Kind == "donut" ? new PieChart() : new CartesianChart();
            control.Background = Background;
            control.Height = PlotHeight(plot, ActualWidth);
            var chart = (IChartView)control;
            ConfigurePlot(chart, plot, ActualWidth);
            if (plot.Kind == "donut")
                control.SizeChanged += (_, e) =>
                {
                    if (e.WidthChanged)
                        control.Height = PlotHeight(plot, e.NewSize.Width);
                };
            if (plot.Horizontal && control is CartesianChart rows && rows.YAxes.Single() is Axis categories)
            {
                var labels = plot.Labels.Select(DashboardFormatting.Label).ToArray();
                rows.SizeChanged += (_, e) =>
                {
                    if (e.WidthChanged)
                        categories.Labels = RowLabels(labels, e.NewSize.Width);
                };
            }
            chart.DataPointerDown += PointClicked;
            Content = control;
        }
        else if (HeatMap is { IsEmpty: false } heat)
        {
            Content = BuildHeatChart(heat);
        }
        else
        {
            var empty = new StackPanel { Margin = new Thickness(8) };
            if ((Plot?.TitleKey ?? HeatMap?.TitleKey) is { } title)
                empty.Children.Add(new TextBlock { Text = Translation.Current[title], FontWeight = FontWeights.SemiBold });
            empty.Children.Add(new TextBlock { Text = Translation.Current["AnalyticsEmpty"], TextWrapping = TextWrapping.Wrap });
            Content = empty;
        }
    }

    private void PointClicked(IChartView chart, IEnumerable<ChartPoint> points)
    {
        if (Plot is not { Filter: { } filter } plot || points.FirstOrDefault() is not { } point)
            return;
        var index = point.Context.DataSource is Slice slice ? slice.Index : point.Index;
        if ((uint)index < (uint)plot.Labels.Length && plot.Labels[index].Choice is { } choice)
            DrillRequested?.Invoke(filter, choice);
    }

    public void Export(Stream target, bool pdf)
    {
        if (!CanExport)
            return;

        using var image = Plot is { HasValues: true } plot ? RenderPlot(plot) : RenderHeat(HeatMap!);
        if (pdf)
            ChartPdf.Write(target, image);
        else
        {
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            png.SaveTo(target);
        }
    }

    private SKImage RenderPlot(DashboardPlot plot)
    {
        var width = Math.Max(660, (int)Math.Ceiling(ActualWidth));
        var height = Math.Max(340, (int)Math.Ceiling(PlotHeight(plot, width)));
        InMemorySkiaSharpChart imageChart;
        if (plot.Kind == "donut")
            imageChart = new SKPieChart { Width = width, Height = height, Background = Paper };
        else
            imageChart = new SKCartesianChart { Width = width, Height = height, Background = Paper };
        ConfigurePlot((IChartView)imageChart, plot, width);
        return imageChart.GetImage();
    }

    private SKImage RenderHeat(DashboardHeatMap table)
    {
        var width = Math.Max(660, (int)Math.Ceiling(ActualWidth));
        var dayCount = table.Columns.Length;
        var start = Math.Clamp(_heatOffset, 0, dayCount - 1);
        var count = _heatColumnCount > 0 ? Math.Min(_heatColumnCount, dayCount - start) : HeatColumns(width, table);
        var chart = new SKCartesianChart
        {
            Width = width, Height = (int)Math.Ceiling(HeatHeight(table)), Background = Paper
        };
        var first = table.Columns[start];
        var last = table.Columns[start + count - 1];
        var subtitle = first.Localized ? Scope : DashboardFormatting.Label(first);
        if (!first.Localized && count > 1)
            subtitle += $" – {DashboardFormatting.Label(last)}";
        Configure(chart, Translation.Current[table.TitleKey], subtitle, false, width);
        ConfigureHeat(chart, table, start, count, HeatPeak(table));
        return chart.GetImage();
    }

    private void ConfigurePlot(IChartView chart, DashboardPlot plot, double width)
    {
        var text = Translation.Current;
        var unit = text[plot.UnitKey];
        var subtitle = plot.Kind == "donut" ? (Scope.Length > 0 ? $"{Scope} · {unit}" : unit) : Scope;
        Configure(chart, text[plot.TitleKey], subtitle,
            plot.Kind == "donut" || plot.Series.Length > 1, width);
        if (chart is ICartesianChartView cartesian)
        {
            var labels = plot.Labels.Select(DashboardFormatting.Label).ToArray();
            var axis = CategoryAxis(plot.Horizontal ? RowLabels(labels, width) : labels.Select(label => Shorten(label, 15)).ToArray(),
                forceStep: plot.Horizontal);
            if (plot.CategoryKey is { } category)
                NameAxis(axis, text[category]);
            var longLabels = plot.CategoryKey is "FieldDate" or "DashboardMonthAxis" or "DashboardWeekAxis" ||
                labels.Any(label => label.Length > 10);
            axis.IsInverted = plot.Horizontal;
            axis.LabelsRotation = !plot.Horizontal && (labels.Length > 8 || (labels.Length >= 4 && longLabels)) ? -35 : 0;
            if (axis.LabelsRotation != 0 && longLabels)
                chart.DrawMargin = new ChartMargin((float)(LabelSize * 6.5), ChartMargin.Auto, ChartMargin.Auto, ChartMargin.Auto);
            axis.LabelsDensity = 1.4f;
            cartesian.FindingStrategy = FindingStrategy.CompareAllTakeClosest;
            var values = NameAxis(new Axis
            {
                TextSize = LabelSize, LabelsPaint = TextPaint(), SeparatorsPaint = new SolidColorPaint(GridColor),
                MinStep = plot.UnitKey == "DashboardCountUnit" ? 1 : 0,
                MinLimit = plot.Horizontal && plot.Series.All(series => series.Values.All(value => !(value < 0))) ? 0 : null,
                Labeler = value => DashboardFormatting.Number((decimal)value)
            }, unit);
            cartesian.XAxes = [plot.Horizontal ? values : axis];
            cartesian.YAxes = [plot.Horizontal ? axis : values];
            chart.Series = plot.Series.Select((series, index) => CartesianSeries(plot, series, index, labels, unit)).ToArray();
        }
        else
        {
            var slices = plot.Labels.Select((label, index) => (label, index, value: plot.Series[0].Values[index] ?? 0))
                .Where(slice => slice.value > 0).ToArray();
            // Group all slices at X = 0 and retain the original label index for click-through.
            chart.Series = slices.Select(slice =>
            {
                var label = DashboardFormatting.Label(slice.label);
                var value = DashboardFormatting.Number(slice.value);
                return new PieSeries<Slice>
                {
                    Name = $"{Shorten(label, 20)} · {value}",
                    Values = [new Slice(slice.index, (double)slice.value)],
                    Mapping = (point, _) => new Coordinate(0, point.Value),
                    Fill = new SolidColorPaint(Accent(slice.index)),
                    InnerRadius = DonutInnerRadius,
                    HoverPushout = 4,
                    ToolTipLabelFormatter = _ => $"{label} · {value} {unit}"
                };
            }).ToArray();
            AddDonutTotal(chart, slices.Sum(slice => slice.value), unit);
        }
    }

    private void AddDonutTotal(IChartView chart, decimal total, string unit)
    {
        var value = DashboardFormatting.Number(total);
        var valueSize = DonutTextSize(value, BoldTypeface, (float)FontSize * 1.85f);
        var unitSize = DonutTextSize(unit, Typeface, (float)LabelSize);
        const float gap = 3;
        chart.VisualElements =
        [
            CreateDonutLabel(value, BoldTypeface, valueSize, -(unitSize + gap) / 2),
            CreateDonutLabel(unit, Typeface, unitSize, (valueSize + gap) / 2)
        ];
    }

    private DonutLabel CreateDonutLabel(string text, SKTypeface typeface, float size, float offset) => new(offset)
    {
        AnimationSpeed = TimeSpan.Zero,
        Label =
        {
            Text = text,
            TextSize = size,
            Paint = new SolidColorPaint(BrushColor(Foreground, SKColors.Black)) { SKTypeface = typeface },
            HorizontalAlign = Align.Middle,
            VerticalAlign = Align.Middle
        }
    };

    private static float DonutTextSize(string text, SKTypeface typeface, float size)
    {
        using var font = new SKFont(typeface, size);
        return size * Math.Min(1, DonutInnerRadius * 1.6f / Math.Max(1, font.MeasureText(text)));
    }

    private ISeries CartesianSeries(DashboardPlot plot, DashboardSeries series, int index, string[] labels, string unit)
    {
        var accent = Accent(index);
        var name = series.TitleKey is { } key ? Translation.Current[key] : unit;
        var values = series.Values.Select(value => (double?)value).ToArray();
        string Caption(ChartPoint point) => $"{name} · {DashboardFormatting.Number((decimal)point.Coordinate.PrimaryValue)}";
        string Category(ChartPoint point) => (uint)point.Index < (uint)labels.Length ? labels[point.Index] : "";
        return (plot.Kind, plot.Horizontal) switch
        {
            ("line", _) => new LineSeries<double?>
            {
                Name = name, Values = values, LineSmoothness = 0, Fill = null, Stroke = new SolidColorPaint(accent, 2),
                GeometrySize = labels.Length <= 45 ? 6 : 0, GeometryFill = new SolidColorPaint(accent), GeometryStroke = null,
                EnableNullSplitting = true, XToolTipLabelFormatter = Category, YToolTipLabelFormatter = Caption
            },
            ("stack", true) => new StackedRowSeries<double?>
            {
                Name = name, Values = values, Fill = new SolidColorPaint(accent), MaxBarWidth = 30,
                XToolTipLabelFormatter = Caption, YToolTipLabelFormatter = Category
            },
            ("stack", false) => new StackedColumnSeries<double?>
            {
                Name = name, Values = values, Fill = new SolidColorPaint(accent), MaxBarWidth = 45,
                XToolTipLabelFormatter = Category, YToolTipLabelFormatter = Caption
            },
            (_, true) => new RowSeries<double?>
            {
                Name = name, Values = values, Fill = new SolidColorPaint(accent), MaxBarWidth = 30,
                XToolTipLabelFormatter = Caption, YToolTipLabelFormatter = Category
            },
            _ => new ColumnSeries<double?>
            {
                Name = name, Values = values, Fill = new SolidColorPaint(accent), MaxBarWidth = 45,
                XToolTipLabelFormatter = Category, YToolTipLabelFormatter = Caption
            }
        };
    }

    private double PlotHeight(DashboardPlot plot, double width)
    {
        if (plot.Kind == "donut")
        {
            var sliceCount = plot.Series[0].Values.Count(value => value > 0);
            var legendColumns = Math.Max(1, (int)((width - 30) / (LabelSize * 8 + 96)));
            var legendRows = (sliceCount + legendColumns - 1) / legendColumns;
            var legendHeight = legendRows * (LabelSize * 3 + 16);
            return Math.Max(320, 2 * DonutInnerRadius + 28 + FontSize * 4 + legendHeight);
        }
        return plot.Horizontal
            ? Math.Max(320, 135 + plot.Labels.Length * Math.Max(LabelSize * 2 + 8, plot.Kind == "group" ? 54 : 32))
            : 320;
    }

    private string[] RowLabels(string[] labels, double chartWidth)
    {
        var width = (float)Math.Max(60, chartWidth * .48);
        using var font = new SKFont(Typeface, (float)LabelSize);
        return labels.Select(label => FitRowLabel(label, font, width)).ToArray();
    }

    private static string FitRowLabel(string label, SKFont font, float width)
    {
        var fit = font.BreakText(label, width, out _);
        if (fit >= label.Length)
            return label;

        var space = label.LastIndexOf(' ', (int)fit);
        var split = space > 0 ? space : (int)fit;
        var remainder = label[split..].TrimStart();
        var second = font.BreakText(remainder, width - font.MeasureText("…"), out _);
        return label[..split] + "\n" + (font.MeasureText(remainder) <= width ? remainder : remainder[..(int)second] + "…");
    }

    private FrameworkElement BuildHeatChart(DashboardHeatMap table)
    {
        var chart = new CartesianChart
        {
            Background = Background,
            Height = HeatHeight(table)
        };
        Configure(chart, Translation.Current[table.TitleKey], "", false, ActualWidth);

        var dayCount = table.Columns.Length;
        var peak = HeatPeak(table);
        var scroll = new ScrollBar { Orientation = Orientation.Horizontal, SmallChange = 1, Visibility = Visibility.Collapsed };
        var panel = new DockPanel();
        DockPanel.SetDock(scroll, Dock.Bottom);
        panel.Children.Add(scroll);
        panel.Children.Add(new ScrollViewer
        {
            Content = chart,
            Background = Background,
            MaxHeight = 360,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });

        _heatOffset = _heatColumnCount = 0;
        var visibleDays = 0;
        void Refresh()
        {
            if (!ReferenceEquals(Content, panel))
                return;
            _heatOffset = (int)scroll.Value;
            _heatColumnCount = visibleDays;
            ConfigureHeat(chart, table, _heatOffset, visibleDays, peak);
        }

        scroll.ValueChanged += (_, _) => Refresh();
        chart.SizeChanged += (_, e) =>
        {
            var count = HeatColumns(e.NewSize.Width, table);
            if (count == visibleDays)
                return;
            visibleDays = count;
            scroll.ViewportSize = scroll.LargeChange = count;
            scroll.Maximum = dayCount - count;
            scroll.Visibility = scroll.Maximum > 0 ? Visibility.Visible : Visibility.Collapsed;
            Refresh();
        };
        return panel;
    }

    private double HeatHeight(DashboardHeatMap table) => Math.Max(200, 95 + table.Rows.Length * Math.Max(26, FontSize + 10));

    private int HeatColumns(double width, DashboardHeatMap table)
    {
        var columnWidth = table.Columns[0].Localized ? Math.Max(39, FontSize * 3) : Math.Max(80, FontSize * 6);
        return Math.Clamp((int)((width - Math.Max(105, FontSize * 8)) / columnWidth), 1, table.Columns.Length);
    }

    private static double HeatPeak(DashboardHeatMap table) =>
        Math.Max(1, table.Rows.SelectMany(row => row.Values).Max());

    private void ConfigureHeat(ICartesianChartView chart, DashboardHeatMap table, int start, int count, double peak)
    {
        var days = table.Columns.Skip(start).Take(count).Select(DashboardFormatting.Label).ToArray();
        var trucks = table.Rows.Select(row => row.Label).ToArray();
        var points = table.Rows.SelectMany((row, y) => row.Values.Skip(start).Take(count).Select((value, x) =>
            new WeightedPoint(x, y, value))).ToArray();
        var dateKey = table.Columns[0].Localized ? "DashboardWeekdayAxis" : "FieldDate";
        chart.XAxes = [NameAxis(CategoryAxis(days, true), Translation.Current[dateKey])];
        var truckAxis = NameAxis(CategoryAxis(trucks, true), Translation.Current["Truck"]);
        truckAxis.IsInverted = true;
        chart.YAxes = [truckAxis];
        chart.Series =
        [
            new HeatSeries<WeightedPoint>
            {
                Values = points,
                MinValue = 0,
                MaxValue = peak,
                HeatMap = [Color(Blend(Paper, Accent(0), .04f)), Color(Blend(Paper, Accent(0), .46f))],
                PointPadding = new LiveChartsCore.Drawing.Padding(2),
                DataLabelsPaint = TextPaint(),
                DataLabelsSize = LabelSize,
                DataLabelsFormatter = point => DashboardFormatting.Number((decimal)point.Coordinate.TertiaryValue),
                XToolTipLabelFormatter = point => days[(int)point.Coordinate.SecondaryValue],
                YToolTipLabelFormatter = point => $"{trucks[(int)point.Coordinate.PrimaryValue]} · {DashboardFormatting.Number((decimal)point.Coordinate.TertiaryValue)}"
            }
        ];
    }

    private void Configure(IChartView chart, string title, string subtitle, bool legend, double width)
    {
        chart.AnimationsSpeed = TimeSpan.Zero;
        chart.LegendPosition = legend ? LegendPosition.Bottom : LegendPosition.Hidden;
        chart.LegendTextSize = LabelSize;
        chart.LegendTextPaint = TextPaint();
        chart.TooltipTextSize = LabelSize;
        chart.TooltipTextPaint = TextPaint();
        chart.TooltipBackgroundPaint = new SolidColorPaint(Paper);
        var heading = new DrawnLabelVisual
        {
            Label =
            {
                Text = string.IsNullOrEmpty(subtitle) ? title : $"{title}\n{subtitle}",
                TextSize = (float)FontSize, Paint = TextPaint(),
                MaxWidth = TitleWidth(width),
                Padding = new LiveChartsCore.Drawing.Padding(8)
            }
        };
        chart.Title = heading;
        if (chart is FrameworkElement element)
            element.SizeChanged += (_, e) =>
            {
                if (e.WidthChanged)
                    heading.Label.MaxWidth = TitleWidth(e.NewSize.Width);
            };
    }

    private static float TitleWidth(double width) => width > 0 ? (float)Math.Max(1, width - 24) : float.MaxValue;

    private Axis CategoryAxis(string[] labels, bool forceStep = false) => new()
    {
        Labels = labels, TextSize = LabelSize, LabelsPaint = TextPaint(),
        MinStep = 1, ForceStepToMin = forceStep, ShowSeparatorLines = false
    };

    private Axis NameAxis(Axis axis, string name)
    {
        axis.Name = name;
        axis.NamePaint = TextPaint();
        axis.NameTextSize = LabelSize;
        return axis;
    }

    private double LabelSize => Math.Max(11, FontSize - 2);
    private SKColor Paper => BrushColor(Background, SKColors.White);
    private SKColor GridColor => BrushColor(BorderBrush, SKColors.LightGray);
    private SKColor Accent(int index) => BrushColor(GetValue(Accents[index % Accents.Length]) as Brush, SKColors.SeaGreen);
    private SolidColorPaint TextPaint() => new(BrushColor(Foreground, SKColors.Black)) { SKTypeface = Typeface };
    private static SKColor BrushColor(Brush? brush, SKColor fallback) =>
        brush is SolidColorBrush solid ? new SKColor(solid.Color.R, solid.Color.G, solid.Color.B, solid.Color.A) : fallback;
    private static LvcColor Color(SKColor color) => new(color.Red, color.Green, color.Blue, color.Alpha);
    private static SKColor Blend(SKColor background, SKColor accent, float fraction) => new(
        (byte)(background.Red + (accent.Red - background.Red) * fraction),
        (byte)(background.Green + (accent.Green - background.Green) * fraction),
        (byte)(background.Blue + (accent.Blue - background.Blue) * fraction));
    private static string Shorten(string value, int length) => value.Length <= length ? value : value[..(length - 1)] + "…";

    private static DependencyProperty Register<T>(string name, T? initial = default) =>
        DependencyProperty.Register(name, typeof(T), typeof(DashboardChartView),
            new PropertyMetadata(initial, (sender, _) => ((DashboardChartView)sender).ScheduleUpdate()));
}
