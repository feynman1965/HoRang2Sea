using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using SciChart.Charting;
using SciChart.Charting.ChartModifiers;
using SciChart.Charting.Model.DataSeries;
using SciChart.Charting.Visuals;
using SciChart.Charting.Visuals.Annotations;
using SciChart.Charting.Visuals.Axes;
using SciChart.Charting.Visuals.Axes.LabelProviders;
using SciChart.Charting.Visuals.RenderableSeries;
using SciChart.Charting.Visuals.TradeChart;
using SciChart.Core.Utility.Mouse;
using SciChart.Data.Model;
using MahApps.Metro.IconPacks;
using HoRang2Sea.Models;
using HoRang2Sea.ViewModels;
using ColumnDefinition = System.Windows.Controls.ColumnDefinition;
using RowDefinition = System.Windows.Controls.RowDefinition;

namespace HoRang2Sea.Views
{
    /// <summary>Run 겹쳐 보기 창(v2.20). 결과 탭의 그래프는 Run 하나의 여러 변수를 그리고 다시 Run 하면 지워진다. 이 창은 여러 Run 의 같은 변수를 겹쳐 그린다
    /// (12/21 사용의견서 다섯 곳: 엘렉스, 홍익대, 하이어스, 공주대, 코오롱). 이 탭의 Run(지금 Run 과 지난 3개, 탭을 닫으면 없어짐), 다른 탭의 Run, 내보낸 CSV 를 고른다.
    /// 화면(12/23 검수 45번 Q76: 앱 테마에 맞추고 빠진 정보를 올림) — 앱 본 화면과 같은 차례다: 흰 단추 줄, 남색 테두리 안에 변수 줄, 그래프 카드(그래프와 그 숫자가 나란히),
    /// 시간 축 하나, Run 표(레이아웃, 프로파일, 시작, 길이, 바꾼 입력 수, 서로 다른 입력), 상태 줄. 견주는 기준은 늘 체크한 첫 Run 이다(숫자 표의 "vs", Run 표의 진한 글).
    /// 모든 Run 에서 결과가 같은(차이가 값 범위의 1% 안) 변수는 그래프 대신 이름만 보인다.
    /// 결과 탭의 그래프 VM 에는 손대지 않는다(실시간 그리기가 시리즈 이름으로 줄을 찾는다). 창은 하나만 띄운다.</summary>
    internal sealed class CompareRunsWindow : DevExpress.Xpf.Core.ThemedWindow
    {
        const int MaxVars = 4, MaxRuns = 5;      // 색 5개까지가 색약에서도 서로 갈린다(여섯째 색은 통과한 것이 없음)
        const double SameShare = 0.01;

        // Run 마다 색을 정해 두고 체크를 풀었다 다시 해도 같은 색(다른 Run 이 그 색을 쓰고 있지 않으면). 흰 바탕 대비 3:1 이상, 색약 구분 통과(12/23 검사).
        static readonly Color[] Palette =
        {
            Color.FromRgb(0x1D, 0x55, 0xBC), Color.FromRgb(0xE0, 0x66, 0x00), Color.FromRgb(0x00, 0xA6, 0x8E), Color.FromRgb(0xA8, 0x1E, 0x36), Color.FromRgb(0x8C, 0x6B, 0xD8),
        };
        static SolidColorBrush B(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
        static readonly Brush Ink = B(0x26, 0x32, 0x38), Muted = B(0x54, 0x6E, 0x7A), Faint = B(0x90, 0xA4, 0xAE), Slate = B(0x64, 0x78, 0x8C),
                              GridLine = B(0xEA, 0xEE, 0xF1), AxisLine = B(0xB0, 0xBE, 0xC5), Hair = B(0xEC, 0xEF, 0xF1), Navy = B(0x2D, 0x41, 0x5F), LinkBlue = B(0x2F, 0x55, 0x97);
        // 앱 본 화면의 색 그대로: 리본 바탕과 카드 테두리, 모드 줄, 문서 바탕, 부품 칩, 표 머리글, 상태 줄
        static readonly Brush RibbonBack = B(0xF9, 0xF9, 0xF9), CardLine = B(0xDD, 0xE1, 0xE6), BarBack = B(0xFA, 0xFA, 0xFA), BarLine = B(0xE0, 0xE0, 0xE0), PageBack = B(0xF1, 0xF3, 0xF6),
                              ChipBack = B(0xEE, 0xF2, 0xF6), ChipLine = B(0xC5, 0xCE, 0xD8), HeadBack = B(0xF6, 0xF7, 0xF9), StateBack = B(0xEC, 0xEF, 0xF1), StateLine = B(0xD5, 0xDA, 0xE0),
                              NumInk = B(0x37, 0x47, 0x4F), RowLine = B(0xEE, 0xF2, 0xF5), Divider = B(0xE1, 0xE7, 0xEB);

        static CompareRunsWindow _open;
        static readonly List<RunSnapshot> _csvRuns = new();                       // 앱을 끌 때까지 남는다
        static readonly ConditionalWeakTable<RunSnapshot, StrongBox<int>> _colorOf = new();
        static string _lastCsvDir;

        sealed class RunItem
        {
            public RunSnapshot Run;
            public string Group;
            public bool Live;
            public string FileLabel;                                       // CSV 파일 이름(같은 이름이 둘이면 폴더까지)
            public string Label => Run.FromFile ? FileLabel ?? Path.GetFileNameWithoutExtension(Run.FilePath) : $"{Group} #{Run.RunNo}";
            public string LegendText => Run.FromFile || string.IsNullOrEmpty(Run.Title) || Run.Title == Label ? Label : $"{Label}: {Run.Title}";
            /// <summary>Title("레이아웃 · 프로파일", 작업 모드는 "레이아웃 · Work · 파일")을 첫 구분점에서 나눈 것. _info.txt 가 없는 CSV 는 제목이 파일 이름뿐이라 비운다.</summary>
            public (string Layout, string Profile) Parts
            {
                get
                {
                    string t = Run.Title ?? "";
                    int cut = t.IndexOf(" · ", StringComparison.Ordinal);
                    if (cut >= 0) return (t.Substring(0, cut), t.Substring(cut + 3));
                    return Run.FromFile && t == Path.GetFileNameWithoutExtension(Run.FilePath) ? ("", "") : (t, "");
                }
            }
            public string Tip
            {
                get
                {
                    var sb = new StringBuilder(Label);
                    if (!string.IsNullOrEmpty(Run.Title) && Run.Title != Label) sb.Append('\n').Append(Run.Title);
                    sb.Append('\n').Append(Run.FromFile ? $"File: {Run.FilePath}" : $"Started {Run.StartedAt:HH:mm:ss}").Append($", 0 - {N(Run.EndTime)} s");
                    if (Run.ChangedCount == 0) sb.Append("\nAll inputs are the defaults");
                    else if (Run.ChangedCount > 0) sb.Append($"\n{Run.ChangedCount} input{(Run.ChangedCount == 1 ? "" : "s")} changed from the defaults\n").Append(Run.ChangedInputs);
                    return sb.ToString().TrimEnd();
                }
            }
        }

        public sealed class VarEntry
        {
            public string Key { get; set; }
            public string Name { get; set; }
            public string Unit { get; set; }
            public int Avail { get; set; }
            public int Total { get; set; }
            public bool Shown { get; set; }
            public string Mark => Shown ? "✓" : "";
            public string CountText => (Avail < Total ? $"({Avail}/{Total} runs)  " : "") + (string.IsNullOrEmpty(Unit) ? "" : $"[{Unit}]");   // 일부 Run 에만 있는 변수, 단위
        }

        /// <summary>변수 하나 × Run 하나의 숫자(그래프에 보이는 시간 구간).</summary>
        sealed class Stat
        {
            public string Key, Name, Unit, IntegralUnit;
            public RunItem Run;
            public int Count;
            public double From = double.NaN, To = double.NaN;             // 구간 안에서 값이 있는 처음과 끝 시각(먼저 끝난 Run 은 구간보다 짧다)
            public double First = double.NaN, Last = double.NaN, Min = double.NaN, Max = double.NaN, Mean = double.NaN, Integral = double.NaN;
            public double Change => Last - First;
        }

        sealed class Cell
        {
            public string Key, Name, Unit;
            public SciChartSurface Surface;
            public NumericAxis Y;
            public TextBlock Gap;                                         // 제목 줄 오른쪽: 가장 큰 차이나 견줄 수 없는 까닭
            public double GapTime = double.NaN;
            public readonly List<(RunItem Run, double[] T, double[] V)> Lines = new();
            public readonly List<IRenderableSeries> Dashes = new();
            public readonly List<Border> Tags = new();                    // Run 꼬리표(TagLayer 위)
            public readonly Canvas TagLayer = new() { IsHitTestVisible = false, ClipToBounds = true }, HoverLayer = new() { IsHitTestVisible = false, ClipToBounds = true };
            public readonly List<IAnnotation> Marks = new();              // 가장 많이 벌어진 때의 세로 점선과 치수선, 먼저 끝난 Run 의 ×
            public readonly Grid Nums = new();                            // 그래프 오른쪽의 숫자 표
        }

        sealed class InputDiff
        {
            public string Key, Name, Unit = "";
            public bool IsText;                                            // 레이아웃 · 프로파일
            public readonly List<(string Text, bool Changed)> Cells = new();   // Run 순서
            public string Full => Unit.Length > 0 ? $"{Key} [{Unit}]" : Key;
        }

        readonly List<RunItem> _runs = new();
        readonly HashSet<RunSnapshot> _checked = new();
        readonly List<string> _shown = new();                 // 고른 변수(정규화한 이름, 고른 순서)
        readonly HashSet<string> _forced = new();             // 직접 고른 변수: 결과가 같아도 그래프로
        readonly List<string> _charted = new();               // 지금 그래프로 그린 변수
        readonly Dictionary<string, (double Gap, double At)> _sameGap = new();
        readonly Dictionary<string, string> _names = new();   // 정규화 이름 → 처음 본 이름
        readonly Dictionary<(string, RunSnapshot), (double[] t, double[] y)> _data = new();   // 단위를 맞춘 값
        readonly Dictionary<(string, RunSnapshot), string> _unit = new();      // 그 값의 단위
        readonly Dictionary<string, string> _unitNote = new();                 // 변수 → 단위를 바꿨거나 못 바꾼 말
        readonly HashSet<string> _mixed = new();                               // 단위가 다르거나 몰라서 견줄 수 없는 변수
        readonly List<NumericAxis> _xAxes = new();
        readonly List<Cell> _cells = new();
        readonly string _group = "cmp" + Guid.NewGuid().ToString("N");
        readonly DispatcherTimer _summaryTimer;
        List<Stat> _stats = new();
        List<InputDiff> _diffs = new();
        string _diffNote = "";
        DoubleRange _xRange;
        double _fullMax;
        bool _syncing;

        readonly WrapPanel _bar = new();
        readonly Button _add;
        readonly Popup _pop = new();
        readonly TextBox _search = new();
        readonly ListBox _varList = new();
        readonly TextBlock _popNote = new();
        readonly Grid _charts = new();
        readonly ScrollViewer _chartScroll = new();
        readonly StackPanel _emptyBox = new();
        readonly TextBlock _empty = new();
        readonly TextBlock _mouseHint = new();
        readonly TextBlock _range = new();                    // 지금 보는 시간 구간(숫자도 이 구간)
        readonly StackPanel _rangeBox = new();                // 확대했을 때만: 구간과 되돌리기
        readonly Canvas _axis = new();                        // 그래프 밑의 시간 축
        readonly List<TextBlock> _axisTexts = new();
        readonly Button _fit, _refresh;
        readonly Grid _table = new();
        readonly ScrollViewer _tableScroll = new();
        readonly Border _runsCard = new();
        readonly TextBlock _count = new();
        readonly TextBlock _status = new();
        readonly PackIconIonicons _statusIcon = new();

        public static void ShowFor(DocumentViewModel doc)
        {
            if (_open != null)
            {
                _open.CheckDefaults(doc);
                _open.RefreshAll();
                if (_open.WindowState == WindowState.Minimized) _open.WindowState = WindowState.Normal;
                _open.Activate();
                return;
            }
            var w = new CompareRunsWindow();
            _open = w;
            w.Closed += (s, e) => { _open = null; w.ReleaseCharts(); };
            w.CheckDefaults(doc);
            w.PickDefaultVars(doc);
            w.RefreshAll();
            w.Show();
        }

        CompareRunsWindow()
        {
            DevExpress.Xpf.Core.ThemeManager.SetThemeName(this, "Win11Light");   // 본 창과 같은 테마(제목 줄, 스크롤 막대)
            Title = "Compare Runs";
            TitleAlignment = DevExpress.Xpf.Core.WindowTitleAlignment.Center;
            ShowIcon = false;
            var owner = Application.Current?.MainWindow;
            if (owner != null && owner.IsVisible) Owner = owner;
            Width = Math.Min(1480, Math.Max(960, (owner?.ActualWidth ?? 1400) - 60));
            Height = Math.Min(980, Math.Max(640, (owner?.ActualHeight ?? 900) - 60));
            MinWidth = 820; MinHeight = 520;
            WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            Background = RibbonBack;
            UseLayoutRounding = true;
            FontFamily = new FontFamily("Segoe UI, Malgun Gothic");
            FontSize = 12;
            Foreground = Ink;
            _add = ToolButton("Add Variable", PackIconIoniconsKind.AddCircleiOS, Brushes.DarkBlue, "Pick a variable to add a chart (up to 4)");
            _fit = FlatButton("Reset zoom", "Back to the whole time range (or double-click a chart)", Brushes.White, ChipLine, LinkBlue, bold: true);
            _refresh = ToolButton("Refresh", PackIconIoniconsKind.RefreshMD, Brushes.DarkSlateBlue, "A run is still going. Read its results so far.");
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            Activated += (s, e) => { if (IsLoaded) RefreshRuns(force: false); };
            // 탭을 닫으면 그 탭의 Run 을 바로 뺀다(창을 다시 누르지 않아도). 새 Run 은 창을 누르면 읽는다.
            try { _ws = App.Container.GetInstance<MainViewModel>()?.Workspaces; } catch { }
            if (_ws != null) _ws.CollectionChanged += OnWorkspacesChanged;
            Closed += (s, e) => { if (_ws != null) _ws.CollectionChanged -= OnWorkspacesChanged; _summaryTimer.Stop(); };
            _summaryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _summaryTimer.Tick += (s, e) => { _summaryTimer.Stop(); UpdateNumbers(); UpdateMarks(); DrawAxis(); };
            Content = BuildLayout();
        }

        // ───────────────────────── 모양 ─────────────────────────
        static readonly ControlTemplate FlatTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
            "<Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='4' Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'>" +
            "<ContentPresenter VerticalAlignment='Center' HorizontalAlignment='Center' RecognizesAccessKey='False'/></Border>" +
            "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.8'/></Trigger>" +
            "<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#2F5597'/></Trigger>" +
            "<Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='0.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");

        // 앱 리본의 단추처럼: 색 그림 + 글, 가리키면 옅은 바탕
        static readonly ControlTemplate ToolTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
            "<Border x:Name='b' Background='Transparent' BorderBrush='Transparent' BorderThickness='1' CornerRadius='4' Padding='8,0,9,0' SnapsToDevicePixels='True'>" +
            "<ContentPresenter VerticalAlignment='Center' HorizontalAlignment='Center' RecognizesAccessKey='False'/></Border>" +
            "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#EEF2F6'/></Trigger>" +
            "<Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Background' Value='#DDE3E8'/></Trigger>" +
            "<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#90A4AE'/></Trigger>" +
            "<Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='0.4'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");

        static Button ToolButton(string text, PackIconIoniconsKind icon, Brush color, string tip)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(new PackIconIonicons { Kind = icon, Foreground = color, Width = 15, Height = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) });
            p.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            return new Button { Template = ToolTemplate, Content = p, ToolTip = tip, Height = 28, MinHeight = 0, MinWidth = 0, FontSize = 12, Foreground = Ink, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 1, 0), VerticalAlignment = VerticalAlignment.Center };
        }

        // Run 색으로 칠하는 체크 상자(앱 기본 체크 상자는 동그란 빨강이라 Run 색과 섞인다)
        static readonly ControlTemplate CheckTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='CheckBox'>" +
            "<DockPanel Background='Transparent'><Border x:Name='b' DockPanel.Dock='Left' Width='16' Height='16' CornerRadius='3' BorderThickness='1.5' BorderBrush='#90A4AE' Background='White' Margin='0,0,10,0' VerticalAlignment='Center'>" +
            "<Path x:Name='m' Data='M 1,4.2 L 3.8,7 L 9,1.2' Stroke='White' StrokeThickness='1.9' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' HorizontalAlignment='Center' VerticalAlignment='Center' Visibility='Collapsed'/></Border>" +
            "<ContentPresenter VerticalAlignment='Center'/></DockPanel>" +
            "<ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='{Binding Background, RelativeSource={RelativeSource TemplatedParent}}'/>" +
            "<Setter TargetName='b' Property='BorderBrush' Value='{Binding Background, RelativeSource={RelativeSource TemplatedParent}}'/><Setter TargetName='m' Property='Visibility' Value='Visible'/></Trigger>" +
            "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.8'/></Trigger>" +
            "<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderThickness' Value='2.5'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");

        static Button FlatButton(string text, string tip, Brush back, Brush border, Brush fore, bool bold = false) => new Button
        {
            Template = FlatTemplate, Content = text, ToolTip = tip, Background = back, BorderBrush = border, Foreground = fore, FontSize = 12, Height = 26, MinHeight = 0, MinWidth = 0,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Padding = new Thickness(11, 0, 11, 0), Margin = new Thickness(0, 2, 6, 2), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center
        };

        UIElement BuildLayout()
        {
            var root = new DockPanel { Background = RibbonBack };

            // 단추 줄: 앱 리본과 같은 흰 둥근 카드
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            void Tool(Button b, Action run) { if (run != null) b.Click += (s, e) => run(); tools.Children.Add(b); }
            Tool(_add, null);
            tools.Children.Add(new Border { Width = 1, Background = BarLine, Margin = new Thickness(5, 0, 5, 0) });
            Tool(ToolButton("Add CSV", PackIconIoniconsKind.FolderiOS, Brushes.DarkOrange, "Add results exported to CSV (Export CSV). The _info.txt file next to it gives the layout, profile and units."), AddCsv);
            Tool(ToolButton("Save CSV", PackIconIoniconsKind.DownloadiOS, Brushes.Green, "Save the shown variables of the checked runs to one CSV file (one column per run and variable)"), SaveDataCsv);
            Tool(ToolButton("Copy Table", PackIconIoniconsKind.CopyiOS, Brushes.DarkSlateBlue, "Copy all numbers (start, end, change, min, max, mean, total) and the input differences. Paste into Excel."), CopyTable);
            _refresh.Visibility = Visibility.Collapsed;
            Tool(_refresh, RefreshAll);
            var ribbon = new Border { Child = tools, Background = Brushes.White, BorderBrush = CardLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Margin = new Thickness(6, 1, 6, 7), Padding = new Thickness(5, 3, 5, 3) };
            DockPanel.SetDock(ribbon, Dock.Top);
            root.Children.Add(ribbon);
            BuildPopup();

            // 앱의 문서처럼 테두리 안에
            var page = new DockPanel { Background = PageBack };
            root.Children.Add(new Border { Child = page, BorderBrush = Slate, BorderThickness = new Thickness(3) });   // 앱 문서의 테두리와 같은 색(#64788C)

            // 변수 줄. 오른쪽 = 확대했을 때 지금 보는 시간 구간과 되돌리는 단추
            var top = new DockPanel { Margin = new Thickness(11, 4, 9, 4) };
            _rangeBox.Orientation = Orientation.Horizontal; _rangeBox.VerticalAlignment = VerticalAlignment.Top; _rangeBox.Height = 30; _rangeBox.Margin = new Thickness(12, 0, 0, 0);
            _rangeBox.Visibility = _fit.Visibility = Visibility.Collapsed; _fit.Margin = new Thickness(0, 2, 2, 2);
            _fit.Click += (s, e) => { if (_xAxes.Count > 0) _xAxes[0].VisibleRange = new DoubleRange(0, _fullMax); };
            _range.FontWeight = FontWeights.SemiBold; _range.Foreground = Ink; _range.VerticalAlignment = VerticalAlignment.Center; _range.Margin = new Thickness(0, 0, 10, 0);
            _rangeBox.Children.Add(new TextBlock { Text = "Time range", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            _rangeBox.Children.Add(_range);
            _rangeBox.Children.Add(_fit);
            _rangeBox.Background = Brushes.Transparent; _rangeBox.ToolTip = "The charts and the numbers next to them are for this time range. Drag on a chart to zoom in.";
            DockPanel.SetDock(_rangeBox, Dock.Right);
            top.Children.Add(_rangeBox);
            top.Children.Add(_bar);
            var barBorder = new Border { Child = top, Background = BarBack, BorderBrush = BarLine, BorderThickness = new Thickness(0, 0, 0, 1) };
            DockPanel.SetDock(barBorder, Dock.Top);
            page.Children.Add(barBorder);

            // 상태 줄: 왼쪽 = 고른 Run 수와 알림, 오른쪽 = 마우스 쓰는 법
            var state = new DockPanel { Margin = new Thickness(9, 3, 11, 4) };
            _mouseHint.Text = "Drag or wheel: zoom   Right-drag: move   Double-click: reset";
            _mouseHint.Foreground = Slate; _mouseHint.IsHitTestVisible = false; _mouseHint.Visibility = Visibility.Collapsed; _mouseHint.VerticalAlignment = VerticalAlignment.Center; _mouseHint.Margin = new Thickness(16, 0, 0, 0);
            DockPanel.SetDock(_mouseHint, Dock.Right);
            state.Children.Add(_mouseHint);
            _count.Foreground = Muted; _count.VerticalAlignment = VerticalAlignment.Top; _count.Margin = new Thickness(0, 1, 0, 1);
            DockPanel.SetDock(_count, Dock.Left);
            state.Children.Add(_count);
            _statusIcon.Kind = PackIconIoniconsKind.InformationCircleiOS; _statusIcon.Foreground = LinkBlue; _statusIcon.Width = 13; _statusIcon.Height = 13;
            _statusIcon.VerticalAlignment = VerticalAlignment.Top; _statusIcon.Margin = new Thickness(18, 3, 6, 0); _statusIcon.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(_statusIcon, Dock.Left);
            state.Children.Add(_statusIcon);
            _status.Foreground = Ink; _status.Margin = new Thickness(0, 1, 0, 1); _status.TextWrapping = TextWrapping.Wrap; _status.Visibility = Visibility.Collapsed;
            state.Children.Add(_status);
            var stateBorder = new Border { Child = state, Background = StateBack, BorderBrush = StateLine, BorderThickness = new Thickness(0, 1, 0, 0) };
            DockPanel.SetDock(stateBorder, Dock.Bottom);
            page.Children.Add(stateBorder);

            // Run 표
            _tableScroll.Content = _table; _tableScroll.MaxHeight = 234; _tableScroll.Focusable = false; _tableScroll.Padding = new Thickness(0); _tableScroll.BorderThickness = new Thickness(0);
            _tableScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; _tableScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            _tableScroll.ScrollChanged += (s, e) => { if (e.ViewportWidthChange != 0) _table.MinWidth = Math.Max(0, e.ViewportWidth); };   // 표가 보이는 폭을 채운다. SizeChanged 때의 ViewportWidth 는 아직 옛 값이다
            _tableScroll.SizeChanged += (s, e) => { if (e.WidthChanged) { _table.MinWidth = 0; _summaryTimer.Stop(); _summaryTimer.Start(); } };   // 폭에 맞춰 입력 칸 수를 다시 정한다
            _runsCard.Child = _tableScroll; _runsCard.Background = Brushes.White; _runsCard.BorderBrush = CardLine; _runsCard.BorderThickness = new Thickness(1); _runsCard.CornerRadius = new CornerRadius(6);
            _runsCard.Margin = new Thickness(8, 0, 8, 8);
            DockPanel.SetDock(_runsCard, Dock.Bottom);
            page.Children.Add(_runsCard);

            // 그래프 카드와 그 밑의 시간 축
            var host = new Grid { Margin = new Thickness(8, 8, 8, 5), Background = Brushes.Transparent };
            host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _chartScroll.Content = _charts; _chartScroll.Focusable = false; _chartScroll.Padding = new Thickness(0); _chartScroll.BorderThickness = new Thickness(0);
            _chartScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled; _chartScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _chartScroll.SizeChanged += (s, e) => FitCharts();
            host.Children.Add(_chartScroll);
            _axis.Height = 20; _axis.Margin = new Thickness(0, -4, 0, 0); _axis.SizeChanged += (s, e) => DrawAxis();
            Grid.SetRow(_axis, 1); host.Children.Add(_axis);
            _emptyBox.HorizontalAlignment = HorizontalAlignment.Center; _emptyBox.VerticalAlignment = VerticalAlignment.Center; _emptyBox.IsHitTestVisible = false;
            _emptyBox.Children.Add(new PackIconIonicons { Kind = PackIconIoniconsKind.AnalyticsiOS, Foreground = AxisLine, Width = 44, Height = 44, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) });
            _empty.TextAlignment = TextAlignment.Center; _empty.TextWrapping = TextWrapping.Wrap; _empty.MaxWidth = 460; _empty.Foreground = Muted; _empty.FontSize = 13;
            _emptyBox.Children.Add(_empty);
            host.Children.Add(_emptyBox);
            page.Children.Add(host);
            return root;
        }

        /// <summary>창이 낮으면 그래프를 더 줄이지 않고 세로로 민다(Run 다섯의 숫자가 들어갈 높이까지). 시간 축은 밖에 있어 늘 보인다.</summary>
        void FitCharts()
        {
            int n = _charted.Count;
            double least = n == 0 ? 0 : n * Math.Max(104, 40 + 17 * _checked.Count);
            _charts.Height = Math.Max(_chartScroll.ActualHeight, least);
        }

        void BuildPopup()
        {
            var panel = new DockPanel { Margin = new Thickness(8) };
            var searchGrid = new Grid();
            _search.Padding = new Thickness(26, 4, 4, 4); _search.BorderThickness = new Thickness(0); _search.Background = Brushes.Transparent; _search.VerticalContentAlignment = VerticalAlignment.Center;
            var hint = new TextBlock { Text = "Search (e.g. soc, hydrogen, stack power)", Foreground = Faint, Margin = new Thickness(30, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            _search.TextChanged += (s, e) => { hint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; FillVarList(); };
            _search.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Down && _varList.Items.Count > 0) { _varList.SelectedIndex = Math.Max(0, _varList.SelectedIndex); (_varList.ItemContainerGenerator.ContainerFromIndex(_varList.SelectedIndex) as ListBoxItem)?.Focus(); e.Handled = true; }
                if (e.Key == Key.Enter && _varList.Items.Count > 0) { PickVar((_varList.SelectedItem ?? _varList.Items[0]) as VarEntry); e.Handled = true; }
                if (e.Key == Key.Escape) { _pop.IsOpen = false; e.Handled = true; }
            };
            searchGrid.Children.Add(new PackIconIonicons { Kind = PackIconIoniconsKind.SearchiOS, Foreground = Slate, Width = 14, Height = 14, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 0, 0), IsHitTestVisible = false });
            searchGrid.Children.Add(hint); searchGrid.Children.Add(_search);
            var searchBox = new Border { Child = searchGrid, Background = BarBack, BorderBrush = ChipLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 0, 6), MinHeight = 28 };
            DockPanel.SetDock(searchBox, Dock.Top);
            panel.Children.Add(searchBox);
            _popNote.Foreground = Muted; _popNote.TextWrapping = TextWrapping.Wrap; _popNote.Margin = new Thickness(4, 6, 4, 0); _popNote.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(_popNote, Dock.Bottom);
            panel.Children.Add(_popNote);

            VirtualizingPanel.SetIsVirtualizing(_varList, true);
            ScrollViewer.SetHorizontalScrollBarVisibility(_varList, ScrollBarVisibility.Disabled);
            // ✓ | 이름(길면 …, 가리키면 전체) | (3/4 runs) [단위]
            var dock = new FrameworkElementFactory(typeof(DockPanel));
            var mark = new FrameworkElementFactory(typeof(TextBlock));
            mark.SetBinding(TextBlock.TextProperty, new Binding(nameof(VarEntry.Mark)));
            mark.SetValue(WidthProperty, 18.0); mark.SetValue(TextBlock.ForegroundProperty, Navy); mark.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            mark.SetValue(DockPanel.DockProperty, Dock.Left);
            var cnt = new FrameworkElementFactory(typeof(TextBlock));
            cnt.SetBinding(TextBlock.TextProperty, new Binding(nameof(VarEntry.CountText)));
            cnt.SetValue(DockPanel.DockProperty, Dock.Right); cnt.SetValue(TextBlock.ForegroundProperty, Muted); cnt.SetValue(MarginProperty, new Thickness(6, 0, 2, 0));
            var name = new FrameworkElementFactory(typeof(TextBlock));
            name.SetBinding(TextBlock.TextProperty, new Binding(nameof(VarEntry.Name)));
            name.SetBinding(ToolTipProperty, new Binding(nameof(VarEntry.Name)));
            name.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            dock.AppendChild(mark); dock.AppendChild(cnt); dock.AppendChild(name);
            _varList.ItemTemplate = new DataTemplate { VisualTree = dock };
            _varList.ItemContainerStyle = RowStyle;
            _varList.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            _varList.BorderThickness = new Thickness(0); _varList.Background = Brushes.Transparent;
            _varList.PreviewMouseLeftButtonUp += (s, e) =>
            {
                for (var d = e.OriginalSource as DependencyObject; d != null && d != _varList; d = VisualTreeHelper.GetParent(d))
                    if (d is ListBoxItem li) { PickVar(li.DataContext as VarEntry); return; }
            };
            _varList.KeyDown += (s, e) => { if (e.Key == Key.Enter && _varList.SelectedItem is VarEntry v) { PickVar(v); e.Handled = true; } };
            panel.Children.Add(_varList);

            var box = new Border
            {
                Child = panel, Width = 350, Height = 392, Margin = new Thickness(8, 0, 10, 12), Background = Brushes.White, BorderBrush = ChipLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 3, Direction = 270, Opacity = 0.22, Color = Color.FromRgb(0x2D, 0x41, 0x5F) }
            };
            DevExpress.Xpf.Core.ThemeManager.SetThemeName(box, "Win11Light");   // 띄우는 상자는 창의 테마를 물려받지 않는다
            TextElement.SetFontFamily(box, FontFamily); TextElement.SetFontSize(box, 12); TextElement.SetForeground(box, Ink);
            _pop.Child = box;
            _pop.PlacementTarget = _add; _pop.Placement = PlacementMode.Bottom; _pop.StaysOpen = false; _pop.AllowsTransparency = true; _pop.VerticalOffset = 5; _pop.HorizontalOffset = -8;
            _add.Click += (s, e) => { _popNote.Visibility = Visibility.Collapsed; if (_search.Text.Length > 0) _search.Text = ""; else FillVarList(); _pop.IsOpen = true; _search.Focus(); };
        }

        static readonly Style RowStyle = (Style)XamlReader.Parse(
            "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ListBoxItem'>" +
            "<Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/>" +
            "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'><Border x:Name='b' Background='Transparent' CornerRadius='4' Padding='6,4,6,4'><ContentPresenter/></Border>" +
            "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#EEF2F6'/></Trigger>" +
            "<Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='#E1E7EA'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>");

        void PickVar(VarEntry v)
        {
            if (v == null) return;
            string no = ToggleVar(v.Key);
            if (no == null) { _pop.IsOpen = false; return; }
            _popNote.Text = no; _popNote.Visibility = Visibility.Visible;
        }

        void SetStatus(string text)
        {
            _status.Text = text ?? "";
            _status.Visibility = _statusIcon.Visibility = _status.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            FitHint();
        }

        /// <summary>마우스 쓰는 법은 늘 보인다. 좁은 창에서 알림이 있을 때만 자리를 내준다.</summary>
        void FitHint() => _mouseHint.Visibility = _cells.Count == 0 || _status.Text.Length > 0 && ActualWidth < 1250 ? Visibility.Collapsed : Visibility.Visible;

        // ───────────────────────── Run 목록 ─────────────────────────
        System.Collections.Specialized.INotifyCollectionChanged _ws;

        void OnWorkspacesChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (e.OldItems == null || e.OldItems.Count == 0) return;   // 탭을 닫았을 때만
            Dispatcher.BeginInvoke(new Action(() => { if (IsLoaded) RefreshRuns(force: false); }), DispatcherPriority.Background);
        }

        static List<(DocumentViewModel Doc, string Name)> OpenDocs()
        {
            var list = new List<(DocumentViewModel, string)>();
            try
            {
                var mv = App.Container.GetInstance<MainViewModel>();
                var docs = mv?.Workspaces?.OfType<DocumentViewModel>().Where(d => !d.IsClosed && d.ResultModel != null).ToList() ?? new List<DocumentViewModel>();
                var seen = new Dictionary<string, int>();
                foreach (var d in docs)
                {
                    string n = string.IsNullOrWhiteSpace(d.DisplayName) ? "Tab" : d.DisplayName;
                    seen[n] = seen.TryGetValue(n, out int k) ? k + 1 : 1;
                    list.Add((d, seen[n] > 1 ? $"{n} ({seen[n]})" : n));
                }
            }
            catch { }
            return list;
        }

        readonly ConditionalWeakTable<RunSnapshot, object> _seen = new();   // 한 번 목록에 나온 Run(사용자가 푼 체크를 되살리지 않게)

        /// <summary>창을 연 탭의 Run 을 체크한다(탭마다 지금 Run 까지 네 개를 넘지 않는다). 다시 누르면 그 뒤에 생긴 Run 만.</summary>
        void CheckDefaults(DocumentViewModel doc)
        {
            var now = new HashSet<RunSnapshot>(ListRuns(null).Select(x => x.Run));
            _checked.RemoveWhere(r => !now.Contains(r));   // 빠진 Run 이 자리를 차지하지 않게 먼저 뺀다
            var runs = doc?.ResultModel?.CompareRuns();
            if (runs == null) return;
            bool none = !runs.Any(_checked.Contains);
            foreach (var r in runs.Skip(Math.Max(0, runs.Count - MaxRuns)))
                if (!_checked.Contains(r) && (none || !_seen.TryGetValue(r, out _))) CheckIfRoom(r);
        }

        /// <summary>자리가 있으면 체크하고, 다섯이 다 찼으면 아래 알림 줄에 그렇다고 적는다.</summary>
        void CheckIfRoom(RunSnapshot r)
        {
            if (_checked.Count < MaxRuns) SetChecked(r, true);
            else _note = $"Up to {MaxRuns} runs at once. Uncheck one in the table to show another.";
        }

        /// <summary>열린 탭의 Run 과 더한 CSV. dropped = 크기 때문에 지난 Run 을 못 남긴 탭의 안내.</summary>
        static List<RunItem> ListRuns(List<string> dropped)
        {
            var items = new List<RunItem>();
            foreach (var (doc, name) in OpenDocs())
            {
                List<RunSnapshot> runs;
                try { runs = doc.ResultModel.CompareRuns(); } catch { continue; }
                bool active = doc.IsSimulationActive;
                for (int i = 0; i < runs.Count; i++)
                {
                    runs[i].Source = name;
                    items.Add(new RunItem { Run = runs[i], Group = name, Live = active && i == runs.Count - 1 });
                }
                int big = doc.ResultModel.EarlierRunsTooBig;
                if (big > 0) dropped?.Add($"{name}: {(big == 1 ? "an earlier run was" : big + " earlier runs were")} not kept, too much data at a record interval of {(doc.ResultModel.RunRecordInterval * 0.001).ToString("0.###", Inv)} s. To compare runs, set a longer Record interval in Settings.");
            }
            var files = _csvRuns.Select(r => new RunItem { Run = r, Group = "CSV files", FileLabel = Path.GetFileNameWithoutExtension(r.FilePath) }).ToList();
            foreach (var g in files.GroupBy(x => x.FileLabel, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).ToList())   // HR2Tester 결과는 모두 result.csv 라 폴더 이름으로 가른다
                foreach (var x in g) x.FileLabel = Path.Combine(Path.GetFileName(Path.GetDirectoryName(x.Run.FilePath) ?? ""), x.FileLabel);
            foreach (var g in files.GroupBy(x => x.FileLabel, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).ToList())
            {
                int n = 0;
                foreach (var x in g) if (++n > 1) x.FileLabel += $" ({n})";
            }
            items.AddRange(files);
            return items;
        }

        /// <summary>처음 보일 변수 = 그 탭의 y-t 그래프에 고른 변수(앞 4개). 없으면 속도 · SOC.</summary>
        void PickDefaultVars(DocumentViewModel doc)
        {
            var names = new List<string>();
            try
            {
                var chart = doc?.GetType().GetProperty("ChartViewModel")?.GetValue(doc);
                if (chart?.GetType().GetProperty("ChartYItems")?.GetValue(chart) is System.Collections.IEnumerable items)
                    foreach (var o in items) if (o is string s && s.Length > 0) names.Add(s);
            }
            catch { }
            if (names.Count == 0)
            {
                var runs = doc?.ResultModel?.CompareRuns();
                var heads = runs != null && runs.Count > 0 ? runs[runs.Count - 1].Headers.Skip(1).ToList() : new List<string>();
                foreach (var pat in new[] { "vehicle speed", "speed", "soc", "stack net power" })
                {
                    var h = heads.FirstOrDefault(x => x.ToLowerInvariant().Contains(pat));
                    if (h != null && !names.Contains(h) && !(pat == "speed" && names.Any(n => n.ToLowerInvariant().Contains("speed")))) names.Add(h);
                }
            }
            foreach (var n in names.Take(MaxVars)) { var k = Norm(n); if (!_shown.Contains(k)) { _shown.Add(k); _names[k] = n; } }
        }

        void RefreshAll() => RefreshRuns(force: true);

        string _sig = "", _note, _dropNote = "";   // _note = 다음 다시 그리기 때 한 번 보일 알림
        static readonly object _seenMark = new();

        /// <summary>열린 탭 · CSV 에서 Run 목록을 다시 읽는다. force = false(창을 다시 누를 때)면 Run 이 바뀌었을 때만 다시 그린다 —
        /// 늘 다시 그리면 누르던 체크 상자가 바뀌어 클릭이 사라진다.</summary>
        void RefreshRuns(bool force)
        {
            var dropped = new List<string>();
            var items = ListRuns(dropped);
            string sig = string.Join(";", items.Select(x => RuntimeHelpers.GetHashCode(x.Run) + x.Group + (x.Live ? "L" : "")));
            if (!force && sig == _sig) return;
            _sig = sig;
            var all = new HashSet<RunSnapshot>(items.Select(x => x.Run));
            var watched = new HashSet<string>(_runs.Concat(items).Where(x => !x.Run.FromFile && _checked.Contains(x.Run)).Select(x => x.Group));   // 보고 있던 탭(방금 빠진 Run 만 체크했던 탭도)
            _checked.RemoveWhere(r => !all.Contains(r));   // 탭을 닫았거나 오래되어 빠진 Run. 새 Run 의 자리를 차지하지 않게 먼저 뺀다
            foreach (var it in items)   // 창을 열어 둔 채 다시 Run 하면 새 Run 도 바로 겹친다(그 탭의 Run 을 보고 있을 때)
                if (!it.Run.FromFile && !_seen.TryGetValue(it.Run, out _) && watched.Contains(it.Group) && !_checked.Contains(it.Run)) CheckIfRoom(it.Run);
            foreach (var it in items) _seen.AddOrUpdate(it.Run, _seenMark);
            _runs.Clear(); _runs.AddRange(items);
            _dropNote = string.Join("\n", dropped);
            _refresh.Visibility = _runs.Any(x => x.Live) ? Visibility.Visible : Visibility.Collapsed;
            Redraw();
        }

        void SetChecked(RunSnapshot run, bool on)
        {
            if (!on) { _checked.Remove(run); return; }
            if (_checked.Contains(run)) return;
            var used = new HashSet<int>(_checked.Select(ColorIndex));
            if (!_colorOf.TryGetValue(run, out var box) || used.Contains(box.Value))
            {
                int free = Enumerable.Range(0, Palette.Length).FirstOrDefault(i => !used.Contains(i));
                _colorOf.AddOrUpdate(run, new StrongBox<int>(free));
            }
            _checked.Add(run);
        }

        static int ColorIndex(RunSnapshot r) => _colorOf.TryGetValue(r, out var b) ? b.Value : 0;
        static Color ColorOf(RunSnapshot r) => Palette[ColorIndex(r) % Palette.Length];

        async void AddCsv()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Add results (CSV saved with Export CSV)", Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*", Multiselect = true,
                InitialDirectory = Directory.Exists(_lastCsvDir) ? _lastCsvDir : Directory.Exists(GenericPortDllModel.LastExportDirectory) ? GenericPortDllModel.LastExportDirectory : ""
            };
            if (dlg.ShowDialog(this) != true) return;
            var errors = new List<string>();
            foreach (var f in dlg.FileNames)
            {
                try
                {
                    SetStatus($"Reading {Path.GetFileName(f)}...");
                    var run = await System.Threading.Tasks.Task.Run(() => RunSnapshot.FromCsv(f));   // 큰 파일을 읽는 동안 화면이 멈추지 않게
                    var old = _csvRuns.FirstOrDefault(x => string.Equals(x.FilePath, f, StringComparison.OrdinalIgnoreCase));
                    if (old != null) { _csvRuns.Remove(old); _checked.Remove(old); }   // 다시 고르면 새로 읽는다(못 읽으면 앞의 것이 남는다)
                    _csvRuns.Add(run);
                    CheckIfRoom(run);
                    _lastCsvDir = Path.GetDirectoryName(f);
                }
                catch (Exception ex) { errors.Add($"{Path.GetFileName(f)}: {ex.Message}"); }
            }
            if (!ReferenceEquals(_open, this)) return;   // 읽는 동안 창을 닫았다(읽은 파일은 다음에 열 때 목록에 있다)
            if (errors.Count > 0)
                MessageBox.Show(this, "Some files could not be read:\n\n" + string.Join("\n", errors), "Add CSV", MessageBoxButton.OK, MessageBoxImage.Warning);
            RefreshAll();
        }

        // ───────────────────────── 변수 ─────────────────────────
        static string Norm(string s) => new string((s ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

        List<RunItem> CheckedRuns() => _runs.Where(x => _checked.Contains(x.Run)).ToList();
        string NameOf(string key) => _names.TryGetValue(key, out var n) ? n : key;

        void FillVarList()
        {
            var runs = CheckedRuns();
            var order = new List<string>();
            var avail = new Dictionary<string, int>();
            var units = new Dictionary<string, string>();
            var src = runs.Count > 0 ? runs : _runs.Take(1).ToList();
            foreach (var it in src)
                foreach (var h in it.Run.Headers.Skip(1).Distinct())
                {
                    var k = Norm(h);
                    if (k.Length == 0) continue;
                    if (!avail.ContainsKey(k)) { avail[k] = 0; order.Add(k); if (!_names.ContainsKey(k)) _names[k] = h; }
                    avail[k]++;
                    string u = CleanUnit(it.Run.Unit(h));
                    if (u.Length > 0 && !units.ContainsKey(k)) units[k] = u;
                }
            var words = _search.Text.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            _varList.ItemsSource = order.Where(k => { var low = _names[k].ToLowerInvariant(); return words.All(w => low.Contains(w)); })
                .Select(k => new VarEntry { Key = k, Name = _names[k], Unit = units.TryGetValue(k, out var u) ? u : "", Avail = avail[k], Total = src.Count, Shown = _charted.Contains(k) }).ToList();
        }

        /// <summary>그래프를 더하거나 뺀다. 못 더하면 까닭을 돌려준다(되면 null).</summary>
        string ToggleVar(string key)
        {
            foreach (var k in _charted) _forced.Add(k);   // 지금 보이는 그래프는 그대로 둔다(고른 변수가 모두 같아 앞의 둘만 그렸을 때도)
            if (_charted.Contains(key)) { _shown.Remove(key); _forced.Remove(key); }
            else
            {
                if (!_shown.Contains(key))
                {
                    while (_shown.Count >= MaxVars)
                    {
                        var same = _shown.LastOrDefault(k => !_charted.Contains(k));   // 결과가 같아 그래프가 없는 변수부터 자리를 비운다
                        if (same == null) return $"Up to {MaxVars} charts at once. Click a variable at the top to remove its chart first.";
                        _shown.Remove(same);
                    }
                    _shown.Add(key);
                }
                _forced.Add(key);   // 직접 고른 변수는 결과가 같아도 그래프로
            }
            Redraw();
            return null;
        }

        void BuildBar(List<RunItem> runs)
        {
            _bar.Children.Clear();
            TextBlock Label(string text, Thickness m) => new TextBlock { Text = text, Foreground = Slate, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = m };
            _bar.Children.Add(Label("Variables", new Thickness(0, 0, 10, 0)));
            foreach (var key in _charted)
            {
                var b = FlatButton("✓  " + NameOf(key), "Click to remove this chart", Navy, Navy, Brushes.White, bold: true);
                b.Click += (s, e) => ToggleVar(key);
                _bar.Children.Add(b);
            }
            _add.IsEnabled = _runs.Count > 0;
            var same = _shown.Where(k => !_charted.Contains(k)).ToList();
            if (same.Count == 0) return;
            if (_charted.Count > 0) _bar.Children.Add(new Border { Width = 1, Height = 18, Background = ChipLine, Margin = new Thickness(6, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center });
            _bar.Children.Add(Label(runs.Count == 2 ? "Not drawn (same in both runs within 1%)" : $"Not drawn (same in all {runs.Count} runs within 1%)", new Thickness(0, 0, 8, 0)));
            foreach (var key in same)
            {
                string unit = UnitOf(key, runs), gap = _sameGap.TryGetValue(key, out var g) && g.Gap > 0 ? $"Largest difference {Sig(g.Gap)}{(unit.Length > 0 ? " " + unit : "")} at {N(g.At)} s." : "The runs give the same values.";
                var b = FlatButton(NameOf(key), gap + " Click to show the chart anyway.", ChipBack, ChipLine, Ink);
                b.Click += (s, e) => ToggleVar(key);
                _bar.Children.Add(b);
            }
        }

        // ───────────────────────── 그래프 ─────────────────────────
        static int Col(RunSnapshot r, string key)
        {
            for (int i = 1; i < r.Headers.Length; i++) if (Norm(r.Headers[i]) == key) return i;
            return -1;
        }

        static string UnitOf(string key, List<RunItem> runs) =>
            runs.Select(r => r.Run.Unit(r.Run.Headers.ElementAtOrDefault(Col(r.Run, key)) ?? "")).FirstOrDefault(u => u.Length > 0 && u != "-") ?? "";

        // 모델이 다르면 이름이 같은 변수도 단위가 다르다(배터리 출력 kW / W, 냉각수펌프 압력 kPa / Pa, 스택 온도 K / ℃). 한 그래프에는 한 단위로 바꿔 그린다(12/23).
        static readonly Dictionary<string, (string Kind, double Factor, double Offset)> UnitTable = new(StringComparer.Ordinal)
        {
            ["W"] = ("power", 1, 0), ["kW"] = ("power", 1000, 0),
            ["Pa"] = ("pressure", 1, 0), ["kPa"] = ("pressure", 1000, 0), ["MPa"] = ("pressure", 1e6, 0), ["bar"] = ("pressure", 1e5, 0),
            ["K"] = ("temperature", 1, 0), ["\u2103"] = ("temperature", 1, 273.15), ["\u00B0C"] = ("temperature", 1, 273.15),
            ["m/s"] = ("speed", 1, 0), ["km/h"] = ("speed", 1 / 3.6, 0),
            ["kg/s"] = ("mass flow", 1, 0), ["g/s"] = ("mass flow", 1e-3, 0), ["kg/h"] = ("mass flow", 1 / 3600.0, 0),
        };

        static string CleanUnit(string u) { u = (u ?? "").Trim(); return u == "-" ? "" : u; }

        /// <summary>글자만 다른 단위(cm^2, cm2, cm²)를 같은 것으로.</summary>
        static string UnitKey(string u) => CleanUnit(u).Replace("^", "").Replace("²", "2").Replace("³", "3");

        /// <summary>from 단위의 값을 to 단위로 바꾸는 (곱, 더하기). 같거나 한쪽 단위를 모르면 (1, 0), 바꿀 수 없으면 null.</summary>
        static (double Mul, double Add)? UnitScale(string from, string to)
        {
            if (from.Length == 0 || to.Length == 0 || from == to) return (1, 0);
            bool a = UnitTable.TryGetValue(from, out var f), b = UnitTable.TryGetValue(to, out var t);
            if (a && b && f.Kind == t.Kind) return (f.Factor / t.Factor, (f.Offset - t.Offset) / t.Factor);
            return !a && !b && string.Equals(from, to, StringComparison.OrdinalIgnoreCase) ? (1, 0) : null;   // RPM = rpm
        }

        /// <summary>변수 하나를 체크한 Run 마다 읽어 한 단위로 맞춘다(_data, _unit, _unitNote, _mixed). 기준은 단위가 적힌 첫 Run.</summary>
        void ReadVar(string key, List<RunItem> runs)
        {
            string to = UnitOf(key, runs);
            var conv = new List<string>(); var odd = new List<string>(); var none = new List<string>();
            foreach (var it in runs)
            {
                int c = Col(it.Run, key);
                if (c < 0) continue;
                it.Run.Read(c, out var t, out var y);
                string u = CleanUnit(it.Run.Unit(it.Run.Headers[c])), who = it.Run.FromFile ? it.Label : it.Group;
                var k = UnitScale(u, to);
                if (k == null) odd.Add($"{who} is in {u}");
                else if (u.Length == 0)
                {
                    if (to.Length > 0 && (!it.Run.FromFile || it.Run.Units.Count > 0)) none.Add(who);
                    else if (to.Length > 0) { conv.Add($"no unit in {who}, drawn as {to}"); u = to; }   // _info.txt 가 없는 CSV: 대개 같은 모델이라 견주되(합도 이 단위로) 그렇다고 적는다
                }
                else
                {
                    if (k.Value.Mul != 1 || k.Value.Add != 0)
                    {
                        for (int i = 0; i < y.Length; i++) y[i] = y[i] * k.Value.Mul + k.Value.Add;
                        conv.Add($"{who} converted from {u}");
                    }
                    u = to;
                }
                _unit[(key, it.Run)] = u;
                _data[(key, it.Run)] = (t, y);
            }
            if (odd.Count > 0) { _mixed.Add(key); conv.Insert(0, "Different units: " + string.Join(", ", odd.Distinct())); }
            if (none.Count > 0) { _mixed.Add(key); conv.Insert(odd.Count > 0 ? 1 : 0, "No unit given for " + string.Join(", ", none.Distinct()) + ": the scale may differ"); }
            if (conv.Count > 0) _unitNote[key] = string.Join("   \u00B7   ", conv.Distinct());
        }

        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        /// <summary>시각 x 의 값(두 행 사이는 직선으로). 범위 밖이면 NaN. i 는 찾던 자리(시각이 커지는 순서로 부른다).</summary>
        static double At(double[] t, double[] y, double x, ref int i)
        {
            int n = t.Length;
            if (n == 0 || x < t[0] - 1e-9 || x > t[n - 1] + 1e-9) return double.NaN;
            while (i < n - 1 && t[i + 1] <= x + 1e-9) i++;
            if (i >= n - 1 || Math.Abs(t[i] - x) < 1e-9) return y[i];
            return y[i] + (x - t[i]) / (t[i + 1] - t[i]) * (y[i + 1] - y[i]);
        }

        /// <summary>같은 시각에 Run 끼리 가장 많이 벌어진 값과 그 시각. 견줄 Run 이 둘이 안 되면 Gap = -1.
        /// 시간을 Run 이 시작하고 끝나는 곳에서 나누고, 구간마다 거기 있는 Run 가운데 기록 간격이 가장 넓은 것의 행에서 견준다. 촘촘한 Run 의 행에서 견주면
        /// 넓은 Run 의 두 행을 이은 직선과의 차이가 섞인다. 12/23 전에는 행이 가장 적은 Run 의 시간까지만 견줘, 먼저 끝난 Run 이 있으면 그 뒤의 차이를 놓쳤다.</summary>
        static (double Gap, double At) LargestGap(List<(double[] T, double[] V)> ds, double x0, double x1)
        {
            double best = -1, at = double.NaN;
            ds = ds.Where(d => d.T.Length > 0).ToList();
            if (ds.Count < 2) return (best, at);
            static double Step((double[] T, double[] V) d) => d.T.Length > 1 ? (d.T[d.T.Length - 1] - d.T[0]) / (d.T.Length - 1) : 0;
            var cuts = ds.SelectMany(d => new[] { d.T[0], d.T[d.T.Length - 1] }).Distinct().OrderBy(t => t).ToList();
            for (int pass = 0; pass < 2 && best < 0; pass++)   // 확대한 구간이 넓은 Run 의 행 간격보다 좁아 행이 하나도 없으면 가장 촘촘한 Run 의 행에서
            {
                var idx = new int[ds.Count];
                for (int c = 0; c + 1 < cuts.Count; c++)
                {
                    double a = cuts[c], b = cuts[c + 1];
                    if (b < x0 - 1e-9 || a > x1 + 1e-9) continue;
                    var on = ds.Where(d => d.T[0] <= a + 1e-9 && d.T[d.T.Length - 1] >= b - 1e-9).OrderByDescending(Step).ToList();
                    if (on.Count < 2) continue;
                    foreach (var t in on[pass == 0 ? 0 : on.Count - 1].T)
                    {
                        if (t < Math.Max(a, x0) - 1e-9) continue;
                        if (t > Math.Min(b, x1) + 1e-9) break;
                        double mn = double.MaxValue, mx = double.MinValue; int n = 0;
                        for (int k = 0; k < ds.Count; k++)
                        {
                            double v = At(ds[k].T, ds[k].V, t, ref idx[k]);
                            if (!Finite(v)) continue;
                            n++; if (v < mn) mn = v; if (v > mx) mx = v;
                        }
                        if (n >= 2 && mx - mn > best) { best = mx - mn; at = t; }
                    }
                }
            }
            return (best, at);
        }

        bool SameInAll(string key, List<RunItem> runs)
        {
            if (_mixed.Contains(key)) return false;
            var ds = new List<(double[], double[])>();
            double lo = double.MaxValue, hi = double.MinValue, end0 = double.MaxValue, end1 = 0;
            foreach (var it in runs)
            {
                if (!_data.TryGetValue((key, it.Run), out var d) || d.t.Length == 0) return false;   // 이 변수가 없는 Run 이 있으면 그래프로
                ds.Add((d.t, d.y));
                foreach (var v in d.y) if (Finite(v)) { if (v < lo) lo = v; if (v > hi) hi = v; }
                end0 = Math.Min(end0, d.t[d.t.Length - 1]); end1 = Math.Max(end1, d.t[d.t.Length - 1]);
            }
            if (lo > hi || end1 - end0 > 0.01 * end1) return false;   // 먼저 끝난 Run 이 있으면 그래프로
            var g = LargestGap(ds, 0, double.MaxValue);
            _sameGap[key] = g;
            return g.Gap >= 0 && g.Gap <= SameShare * (hi - lo);
        }

        /// <summary>아래 알림 줄: 방금 한 일의 알림(한 번), 크기 때문에 못 남긴 지난 Run, Run 이 하나뿐일 때의 안내.</summary>
        string StatusLine()
        {
            var s = new List<string>();
            if (_note != null) { s.Add(_note); _note = null; }
            if (_dropNote.Length > 0) s.Add(_dropNote);
            else if (_runs.Count == 1 && !_runs[0].Live && _checked.Count > 0) s.Add("One run so far. Change an input or the layout and press Run again to compare. The last 4 runs of each tab are kept until the tab is closed.");
            return string.Join("\n", s);
        }

        void Redraw()
        {
            SetStatus(StatusLine());
            var runs = CheckedRuns();
            _data.Clear(); _sameGap.Clear(); _unit.Clear(); _unitNote.Clear(); _mixed.Clear();
            foreach (var key in _shown) ReadVar(key, runs);
            _charted.Clear();
            _charted.AddRange(_shown.Where(k => runs.Count < 2 || _forced.Contains(k) || !SameInAll(k, runs)));
            if (_charted.Count == 0) _charted.AddRange(_shown.Take(2));   // 고른 변수가 모두 같으면 빈 창 대신 앞의 둘을 그린다

            ReleaseCharts();
            _charts.RowDefinitions.Clear();
            BuildBar(runs);
            (_diffs, _diffNote) = InputDiffs(runs);
            if (_runs.Count == 0) _empty.Text = "No results yet. Run a simulation in a model tab, or add a CSV file that was saved with Export CSV.";
            else if (runs.Count == 0) _empty.Text = "Check the runs to compare in the table below.";
            else if (_shown.Count == 0) _empty.Text = "Pick a variable with \"Add Variable\" at the top.";
            else _empty.Text = "";
            _emptyBox.Visibility = _empty.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_empty.Text.Length > 0) { UpdateNumbers(); return; }

            double tMax = 0;
            foreach (var v in _data.Values) if (v.t.Length > 0) tMax = Math.Max(tMax, v.t[v.t.Length - 1]);
            if (tMax <= 0) tMax = 1;
            bool zoomed = IsZoomed && _xRange.Min < tMax;
            var range = zoomed ? new DoubleRange(_xRange.Min, Math.Min(_xRange.Max, tMax)) : new DoubleRange(0, tMax);   // 사용자가 확대해 둔 구간은 유지
            _xRange = range;
            _fullMax = tMax;

            for (int i = 0; i < _charted.Count; i++)
            {
                _charts.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                var cell = BuildChart(_charted[i], runs, range);
                Grid.SetRow(cell, i);
                _charts.Children.Add(cell);
            }
            FitCharts();
            UpdateNumbers();
            _summaryTimer.Stop(); _summaryTimer.Start();   // 꼬리표 · 점선은 그래프 크기가 정해진 뒤에
        }

        bool IsZoomed => _xRange != null && _xRange.Max > _xRange.Min && (_xRange.Min > 1e-9 || _xRange.Max < _fullMax - 1e-9);

        static Style MakeStyle(Type t, params (DependencyProperty P, object V)[] set) { var s = new Style(t); foreach (var (p, v) in set) s.Setters.Add(new Setter(p, v)); return s; }

        const double CardHead = 28, NumberHead = 28, NumberRow = 22;

        UIElement BuildChart(string key, List<RunItem> runs, DoubleRange range)
        {
            var c = new Cell { Key = key, Name = NameOf(key), Unit = UnitOf(key, runs) };
            var surface = new SciChartSurface { Padding = new Thickness(0, 3, 4, 0), BorderThickness = new Thickness(0) };
            try { ThemeManager.SetTheme(surface, "BrightSpark"); } catch { }
            try { VisualXcceleratorEngine.SetIsEnabled(surface, HoRang2Sea.Services.ChartGpu.Enabled); } catch { }
            surface.Background = Brushes.White;
            surface.GridLinesPanelStyle = MakeStyle(typeof(GridLinesPanel), (Control.BackgroundProperty, Brushes.White), (Control.BorderThicknessProperty, new Thickness(0)), (Control.BorderBrushProperty, Brushes.Transparent));
            SciChartGroup.SetVerticalChartGroup(surface, _group);
            c.Surface = surface;
            var grid = MakeStyle(typeof(System.Windows.Shapes.Line), (System.Windows.Shapes.Shape.StrokeProperty, GridLine), (System.Windows.Shapes.Shape.StrokeThicknessProperty, 1.0));

            var tick = MakeStyle(typeof(NumericTickLabel), (Control.FontSizeProperty, 11.0), (Control.ForegroundProperty, Muted));
            var x = new NumericAxis   // 글자는 그래프 밑의 시간 축 하나에만(DrawAxis). 여기서는 세로줄 자리만 쓴다
            {
                AutoRange = AutoRange.Never, MinimalZoomConstrain = MinSpan, VisibleRange = new DoubleRange(range.Min, range.Max), TextFormatting = "0.##' s'", CursorTextFormatting = "0.##' s'",
                DrawMajorBands = false, DrawMinorGridLines = false, DrawMinorTicks = false, DrawMajorTicks = false, MajorGridLineStyle = grid, Visibility = Visibility.Collapsed
            };
            SetTicks(x, _tick);
            x.VisibleRangeChanged += (s, e) => OnXRange(x, e.NewVisibleRange as DoubleRange);
            _xAxes.Add(x);
            var y = new NumericAxis
            {
                AutoRange = AutoRange.Always, GrowBy = new DoubleRange(0.08, 0.10), TextFormatting = "G6", CursorTextFormatting = "G6", TickLabelStyle = tick, MaxAutoTicks = 5,
                AxisAlignment = AxisAlignment.Left, DrawMajorBands = false, DrawMinorGridLines = false, DrawMinorTicks = false, DrawMajorTicks = false,
                MajorGridLineStyle = grid
            };
            y.LabelProvider = new TickLabels(y);
            surface.XAxis = x;
            surface.YAxis = y;
            c.Y = y;

            double lo = double.MaxValue, hi = double.MinValue;
            foreach (var it in runs)   // 오래된 Run 부터 그린다(최근 Run 이 위)
            {
                if (!_data.TryGetValue((key, it.Run), out var d) || d.t.Length == 0) continue;
                var ds = new XyDataSeries<double, double> { SeriesName = it.Label, AcceptsUnsortedData = true };
                ds.Append(d.t, d.y);
                foreach (var v in d.y) if (Finite(v)) { if (v < lo) lo = v; if (v > hi) hi = v; }
                surface.RenderableSeries.Add(new FastLineRenderableSeries { DataSeries = ds, Stroke = ColorOf(it.Run), StrokeThickness = 2, AntiAliasing = true });
                c.Lines.Add((it, d.t, d.y));
            }
            if (lo <= hi && hi - lo < 1e-12 * Math.Max(1.0, Math.Abs(hi)))   // 값이 일정하면 AutoRange 폭이 0 이라 축이 안 보인다
            {
                double pad = Math.Abs(hi) < 1e-12 ? 1 : 0.1 * Math.Abs(hi);
                y.AutoRange = AutoRange.Never; y.VisibleRange = new DoubleRange(lo - pad, hi + pad);
            }

            var mg = new ModifierGroup();
            mg.ChildModifiers.Add(new RubberBandXyZoomModifier { IsXAxisOnly = true, ExecuteOn = ExecuteOn.MouseLeftButton, RubberBandFill = new SolidColorBrush(Color.FromArgb(0x33, 0x46, 0x82, 0xB4)), RubberBandStroke = new SolidColorBrush(Color.FromArgb(0xAA, 0x46, 0x82, 0xB4)) });
            mg.ChildModifiers.Add(new ZoomPanModifier { ExecuteOn = ExecuteOn.MouseRightButton, XyDirection = XyDirection.XDirection, ClipModeX = ClipMode.None });
            mg.ChildModifiers.Add(new MouseWheelZoomModifier { XyDirection = XyDirection.XDirection });
            mg.ChildModifiers.Add(new ZoomExtentsModifier { ExecuteOn = ExecuteOn.MouseDoubleClick, XyDirection = XyDirection.XDirection });
            MouseManager.SetMouseEventGroup(mg, _group);
            surface.ChartModifier = mg;
            surface.SizeChanged += (s, e) =>   // 꼬리표와 시간 축은 새 크기로 다시 그린다
            {
                ClearHover(); c.TagLayer.Children.Clear(); _summaryTimer.Stop(); _summaryTimer.Start();
                if (_cells.Count > 0 && ReferenceEquals(c, _cells[0])) Dispatcher.BeginInvoke(new Action(DrawAxis), DispatcherPriority.Loaded);
            };

            // 카드: 왼쪽 = 이름 · 단위 · 가장 큰 차이와 그래프, 오른쪽 = 이 변수의 숫자(Run 마다 한 줄)
            var cell = new Grid();
            cell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(CardHead) });
            cell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var title = new TextBlock { FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            title.Inlines.Add(new Run(c.Name) { FontWeight = FontWeights.SemiBold });
            if (c.Unit.Length > 0) title.Inlines.Add(new Run($"  [{c.Unit}]") { Foreground = Muted, FontSize = 12 });
            title.ToolTip = c.Unit.Length > 0 ? $"{c.Name} [{c.Unit}]" : c.Name;
            c.Gap = new TextBlock { MaxWidth = 400, Foreground = Muted, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 10, 0) };
            var headBar = new Grid { Margin = new Thickness(11, 1, 0, 0) };
            // 가장 큰 차이가 먼저 자리를 잡고(머리의 60%까지) 이름은 남는 폭에서 줄인다(가리키면 전체)
            headBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headBar.SizeChanged += (s, e) => c.Gap.MaxWidth = Math.Max(60, 0.6 * e.NewSize.Width);
            headBar.Children.Add(title);
            Grid.SetColumn(c.Gap, 1); headBar.Children.Add(c.Gap);
            cell.Children.Add(headBar);
            var plot = new Border { Child = surface, Padding = new Thickness(5, 0, 0, 5) };
            plot.PreviewMouseMove += (s, e) => OnHover(c, e);
            plot.MouseLeave += (s, e) => ClearHover();
            Grid.SetRow(plot, 1); cell.Children.Add(plot);
            foreach (var layer in new[] { c.TagLayer, c.HoverLayer }) { Grid.SetRowSpan(layer, 2); cell.Children.Add(layer); }
            if (c.Lines.Count == 0)
            {
                var none = new TextBlock { Text = "Not in the checked runs", Foreground = Muted, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
                Grid.SetRow(none, 1); cell.Children.Add(none);
            }
            var nums = new Border { Child = c.Nums, BorderBrush = Divider, BorderThickness = new Thickness(1, 0, 0, 0) };
            Grid.SetColumn(nums, 1); Grid.SetRowSpan(nums, 2); cell.Children.Add(nums);
            _cells.Add(c);
            return new Border { Child = cell, Background = Brushes.White, BorderBrush = CardLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 0, 7) };
        }

        const double MinSpan = 0.01;                          // 가장 좁은 확대 폭(s). 1 step = 0.001 s

        // ── 시간 축: 그래프 밑에 하나. 그래프를 세로로 밀어도 남고, 카드 높이가 모두 같다. 눈금 간격을 여기서 정해 모든 그래프의 세로줄과 글자가 같은 시각에 온다 ──
        double _tick = double.NaN;
        Border _axisMark;                                     // 마우스가 가리키는 시각

        /// <summary>1, 2, 5 × 10의 거듭제곱 가운데 눈금 사이가 least(px)를 넘는 가장 작은 간격.</summary>
        static double TickStep(double span, double px, double least)
        {
            double raw = span / Math.Max(1, px / least), p = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            foreach (var m in new[] { 1.0, 2, 5 }) if (m * p >= raw * (1 - 1e-9)) return m * p;
            return 10 * p;
        }

        static void SetTicks(NumericAxis x, double step) { if (step > 0) { x.AutoTicks = false; x.MajorDelta = step; x.MinorDelta = step / 5; } }

        static string TimeText(double t) => (Math.Abs(t) < 1e-9 ? 0.0 : t).ToString("0.###", Inv) + " s";

        void DrawAxis()
        {
            _axis.Children.Clear(); _axisTexts.Clear(); _axisMark = null;
            if (_cells.Count == 0 || _xRange == null) return;
            var box = PlotBox(_cells[0], _axis);
            double span = _xRange.Max - _xRange.Min;
            if (box.IsEmpty || !(span > 0)) return;
            _tick = TickStep(span, box.Width, Math.Max(48, TextWidth(TimeText(Math.Round(_xRange.Max, span < 1 ? 3 : span < 10 ? 2 : span < 50 ? 1 : 0)), 11, FontWeights.Normal) + 18));
            foreach (var x in _xAxes) SetTicks(x, _tick);
            double k0 = Math.Ceiling(_xRange.Min / _tick - 1e-9);
            for (int i = 0; i < 200 && (k0 + i) * _tick <= _xRange.Max + 1e-9 * span; i++)   // 200: 폭이 아주 좁아 더해도 값이 바뀌지 않을 때 끝나게
            {
                double k = k0 + i;
                var b = new TextBlock { Text = TimeText(k * _tick), FontSize = 11, Foreground = Muted };
                _axis.Children.Add(b);   // 창의 글꼴을 물려받은 뒤에 잰다
                b.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(b, Math.Round(box.X + (k * _tick - _xRange.Min) / span * box.Width - b.DesiredSize.Width / 2)); Canvas.SetTop(b, 3);
                _axisTexts.Add(b);
            }
            if (!double.IsNaN(_hoverAt)) MarkAxis(_hoverAt);
        }

        /// <summary>시간 축에 마우스가 가리키는 시각을 남색 네모로(닿는 눈금 글자는 숨김). NaN 이면 지운다.</summary>
        void MarkAxis(double t)
        {
            if (_axisMark != null) _axis.Children.Remove(_axisMark);
            _axisMark = null;
            foreach (var b in _axisTexts) b.Visibility = Visibility.Visible;
            if (double.IsNaN(t) || _cells.Count == 0 || _xRange == null) return;
            var box = PlotBox(_cells[0], _axis);
            if (box.IsEmpty) return;
            _axisMark = new Border { Background = Navy, CornerRadius = new CornerRadius(3), Padding = new Thickness(6, 0, 6, 1), Child = new TextBlock { Text = TimeText(t), Foreground = Brushes.White, FontSize = 11, FontWeight = FontWeights.SemiBold } };
            _axis.Children.Add(_axisMark);
            _axisMark.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = _axisMark.DesiredSize.Width, x = Math.Round(box.X + (t - _xRange.Min) / (_xRange.Max - _xRange.Min) * box.Width);
            double left = Math.Max(box.X - 16, Math.Min(box.Right + 16 - w, Math.Round(x - w / 2)));
            Canvas.SetLeft(_axisMark, left); Canvas.SetTop(_axisMark, 2);
            foreach (var b in _axisTexts) if (Canvas.GetLeft(b) < left + w + 3 && Canvas.GetLeft(b) + b.DesiredSize.Width > left - 3) b.Visibility = Visibility.Hidden;
        }

        /// <summary>눈금 글자: -0(음의 0)과 범위에 비해 아주 작은 값을 0 으로(그대로 두면 "-0", "1E-17" 이 보인다).</summary>
        sealed class TickLabels : NumericLabelProvider
        {
            readonly NumericAxis _axis;
            public TickLabels(NumericAxis axis) { _axis = axis; }
            public override string FormatLabel(IComparable dataValue) => base.FormatLabel(Clean(dataValue));
            public override string FormatCursorLabel(IComparable dataValue) => base.FormatCursorLabel(Clean(dataValue));
            IComparable Clean(IComparable v)
            {
                if (!(v is double d)) return v;
                double span = 0;
                try { if (_axis?.VisibleRange is DoubleRange r) span = Math.Abs(r.Max - r.Min); } catch { }
                return d == 0 || Math.Abs(d) < span * 1e-9 ? 0.0 : d;
            }
        }

        void OnXRange(NumericAxis src, DoubleRange r)
        {
            if (_syncing || r == null) return;
            _syncing = true;
            try { foreach (var ax in _xAxes) if (!ReferenceEquals(ax, src)) ax.VisibleRange = new DoubleRange(r.Min, r.Max); }
            finally { _syncing = false; }
            _xRange = new DoubleRange(r.Min, r.Max);
            ClearHover();
            DrawAxis();
            foreach (var c in _cells) c.TagLayer.Children.Clear();
            _summaryTimer.Stop(); _summaryTimer.Start();
        }

        void ReleaseCharts()
        {
            foreach (var c in _cells) { try { c.Surface.Annotations.Clear(); c.Surface.RenderableSeries.Clear(); c.Surface.ChartModifier = null; } catch { } }
            _cells.Clear(); _hoverAt = double.NaN; _hoverCell = null;
            _charts.Children.Clear();
            _xAxes.Clear();
            _axis.Children.Clear(); _axisTexts.Clear(); _axisMark = null;
        }

        // ── 겹친 선과 꼬리표 ──
        void UpdateMarks()
        {
            var tabs = _cells.SelectMany(c => c.Lines).Select(l => l.Run).Where(r => !r.Run.FromFile).Select(r => r.Group).Distinct().Count();
            foreach (var c in _cells)
            {
                foreach (var s in c.Dashes) c.Surface.RenderableSeries.Remove(s);
                c.Dashes.Clear();
                c.TagLayer.Children.Clear(); c.Tags.Clear();
                foreach (var a in c.Marks) c.Surface.Annotations.Remove(a);
                c.Marks.Clear();
                double w = 0, h = 0;
                try { w = c.Surface.RenderSurface.ActualWidth; h = c.Surface.RenderSurface.ActualHeight; } catch { }
                if (c.Lines.Count < 2 || _xRange == null || !(c.Y.VisibleRange is DoubleRange yr) || w < 80 || h < 40 || yr.Max <= yr.Min) continue;
                try
                {
                    DrawHidden(c, yr, w, h);
                    var (bracket, px) = DrawGap(c, yr, w, h);
                    DrawEnds(c, yr, w, h);
                    if (px >= 4 || _mixed.Contains(c.Key)) DrawTags(c, yr, w, h, tabs > 1, bracket);   // 모두 한 줄로 겹치면 꼬리표가 선만 가린다(누가 누구인지는 옆 표의 색)
                }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Compare Runs marks: " + ex.Message); }
            }
        }

        /// <summary>나중에 그린 Run 밑에 가려진 구간(1.5 px 안)에 앞 Run 의 색을 점선으로 다시 그린다 — 선이 겹쳐도 어느 Run 들이 같은지 보인다.</summary>
        void DrawHidden(Cell c, DoubleRange yr, double w, double h)
        {
            double tol = 1.5 / h * (yr.Max - yr.Min), minLen = 8 / w * (_xRange.Max - _xRange.Min);
            const double period = 12;   // 선 굵기(2 px)의 배수
            int n = c.Lines.Count;
            for (int k = n - 2; k >= 0; k--)
            {
                var (run, t, v) = c.Lines[k];
                var idx = new int[n];
                var tt = new List<double>(); var yy = new List<double>();
                int start = -1; bool any = false;
                for (int i = 0; i <= t.Length; i++)
                {
                    bool hid = false;
                    if (i < t.Length && t[i] >= _xRange.Min - 1e-9 && t[i] <= _xRange.Max + 1e-9 && Finite(v[i]))
                        for (int j = k + 1; j < n; j++)
                            if (Math.Abs(At(c.Lines[j].T, c.Lines[j].V, t[i], ref idx[j]) - v[i]) < tol) hid = true;   // NaN 이면 거짓
                    if (hid) { if (start < 0) start = i; continue; }
                    if (start < 0) continue;
                    if (t[i - 1] - t[start] >= minLen)
                    {
                        for (int m = start; m < i; m++) { tt.Add(t[m]); yy.Add(v[m]); }
                        tt.Add(t[i - 1]); yy.Add(double.NaN);   // 끊는다
                        any = true;
                    }
                    start = -1;
                }
                if (!any) continue;
                double on = period * (k + 1) / n;
                var ds = new XyDataSeries<double, double> { AcceptsUnsortedData = true };
                ds.Append(tt, yy);
                var s = new FastLineRenderableSeries { DataSeries = ds, Stroke = ColorOf(run.Run), StrokeThickness = 2, AntiAliasing = true, StrokeDashArray = new[] { on, period - on }, DrawNaNAs = LineDrawMode.Gaps };
                c.Surface.RenderableSeries.Add(s);
                c.Dashes.Add(s);
            }
        }

        // ── 마우스를 올렸을 때: 모든 그래프에 같은 시각의 세로줄과 점, 그래프마다 값 카드 하나(큰 값부터, 맨 아래는 벌어진 폭) ──
        double _hoverAt = double.NaN;
        Cell _hoverCell;                                      // 마우스가 있는 그래프(그 카드에만 시각을 적는다)

        /// <summary>그래프가 그려지는 네모(to 의 좌표, 안 주면 겹쳐 놓은 층의 좌표). 아직 크기가 없으면 Empty.</summary>
        static Rect PlotBox(Cell c, UIElement to = null)
        {
            try
            {
                if (c.Surface.RenderSurface is FrameworkElement r && r.ActualWidth > 0 && r.ActualHeight > 0) return new Rect(r.TranslatePoint(new Point(0, 0), to ?? c.TagLayer), new Size(r.ActualWidth, r.ActualHeight));
            }
            catch { }
            return Rect.Empty;
        }

        void OnHover(Cell c, MouseEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed || e.RightButton == MouseButtonState.Pressed) { ClearHover(); return; }   // 끌어서 확대하거나 미는 중
            HoverAt(c, e.GetPosition(c.TagLayer).X);
        }

        void HoverAt(Cell c, double x)
        {
            var box = PlotBox(c);
            if (box.IsEmpty || _xRange == null || x < box.X || x > box.Right) { ClearHover(); return; }
            ShowHover(c, _xRange.Min + (x - box.X) / box.Width * (_xRange.Max - _xRange.Min));
        }

        /// <summary>time 에서 가장 가까운 기록 행의 값을 보인다(행이 가장 촘촘한 Run 기준). 행이 다른 Run 은 두 행 사이를 직선으로.</summary>
        void ShowHover(Cell under, double time)
        {
            double[] rows = null;
            foreach (var l in _cells.SelectMany(c => c.Lines))
                if (l.T.Length > 0 && time >= l.T[0] && time <= l.T[l.T.Length - 1] && (rows == null || l.T.Length > rows.Length)) rows = l.T;
            if (rows == null) { ClearHover(); return; }
            int k = Array.BinarySearch(rows, time);
            if (k < 0) k = Math.Min(rows.Length - 1, ~k);
            if (k > 0 && time - rows[k - 1] < rows[k] - time) k--;
            double t = Math.Max(_xRange.Min, Math.Min(_xRange.Max, rows[k]));
            if (t == _hoverAt && ReferenceEquals(under, _hoverCell)) return;
            _hoverAt = t; _hoverCell = under;
            foreach (var c in _cells) DrawHover(c, t);
            MarkAxis(t);
        }

        void ClearHover()
        {
            if (double.IsNaN(_hoverAt)) return;
            _hoverAt = double.NaN; _hoverCell = null;
            foreach (var c in _cells) { c.HoverLayer.Children.Clear(); c.TagLayer.Visibility = Visibility.Visible; }
            MarkAxis(double.NaN);
        }

        void DrawHover(Cell c, double t)
        {
            c.HoverLayer.Children.Clear();
            c.TagLayer.Visibility = Visibility.Hidden;
            var box = PlotBox(c);
            if (box.IsEmpty || !(c.Y.VisibleRange is DoubleRange yr) || yr.Max <= yr.Min) return;
            void Place(FrameworkElement e, double left, double top) { Canvas.SetLeft(e, left); Canvas.SetTop(e, top); }
            void Put(FrameworkElement e, double left, double top) { Place(e, left, top); c.HoverLayer.Children.Add(e); }
            double x = Math.Round(box.X + (t - _xRange.Min) / (_xRange.Max - _xRange.Min) * box.Width);
            Put(new Border { Width = 1, Height = box.Height, Background = Slate }, x, box.Y);
            var at = new List<(RunItem Run, double V, double Y)>();
            foreach (var l in c.Lines)
            {
                int i = Array.BinarySearch(l.T, t); if (i < 0) i = Math.Max(0, ~i - 1);
                double v = At(l.T, l.V, t, ref i);
                if (Finite(v)) at.Add((l.Run, v, box.Y + Math.Max(0, Math.Min(box.Height, (yr.Max - v) / (yr.Max - yr.Min) * box.Height))));
            }
            foreach (var p in at) Put(new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Fill = new SolidColorBrush(ColorOf(p.Run.Run)), Stroke = Brushes.White, StrokeThickness = 1.5 }, x - 4, p.Y - 4.5);
            if (at.Count == 0) return;
            var card = HoverCard(c, at, box.Width);
            c.HoverLayer.Children.Add(card);   // 창의 글꼴을 물려받은 뒤에 잰다
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = card.DesiredSize.Width, h = card.DesiredSize.Height, mid = at.Average(p => p.Y);
            Place(card, x + 12 + w <= box.Right - 1 ? x + 12 : Math.Max(box.X + 1, x - 11 - w), Math.Round(Math.Max(3, Math.Min(box.Bottom - h - 2, mid - h / 2))));
        }

        Border HoverCard(Cell c, List<(RunItem Run, double V, double Y)> at, double room)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int row = -1;
            void Put(UIElement e, int col) { Grid.SetRow(e, row); Grid.SetColumn(e, col); g.Children.Add(e); }
            void NewRow() { g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(15) }); row++; }
            TextBlock Text(string s, Brush fore, bool bold = false, bool right = false)
            {
                var b = new TextBlock { Text = s, FontSize = 11, Foreground = fore, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(right ? 14 : 0, 0, 0, 0) };
                Typography.SetNumeralAlignment(b, FontNumeralAlignment.Tabular);
                return b;
            }
            bool longName = _cells.SelectMany(q => q.Lines).Where(l => !l.Run.Run.FromFile).Select(l => l.Run.Group).Distinct().Count() > 1, vs = at.Count > 1 && !_mixed.Contains(c.Key);
            var vals = at.Select(p => p.V).ToList();
            if (vs) vals.Add(at.Max(p => p.V) - at.Min(p => p.V));
            var text = vs ? Column(vals, digits: 5) : vals.Select((v, i) => Column(new List<double> { v }, digits: 5)[0] + Own(at[i].Run)).ToList();   // 견줄 수 없는 변수는 값마다 제 단위로
            string Own(RunItem r) => _mixed.Contains(c.Key) && _unit.TryGetValue((c.Key, r.Run), out var u) && u.Length > 0 ? " " + u : "";
            foreach (int i in Enumerable.Range(0, at.Count).OrderByDescending(i => at[i].V))
            {
                NewRow();
                var who = new StackPanel { Orientation = Orientation.Horizontal };
                who.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(ColorOf(at[i].Run.Run)), Margin = new Thickness(0, 1, 6, 0), VerticalAlignment = VerticalAlignment.Center });
                who.Children.Add(Text(TagText(at[i].Run, longName, room < 260 ? 14 : 22), Muted));
                Put(who, 0); Put(Text(text[i], Ink, true, true), 1);
            }
            if (vs) { NewRow(); Put(Text("Difference", Muted), 0); Put(Text(text[at.Count], Ink, false, true), 1); }
            return new Border { Child = g, Background = HoverBack, BorderBrush = ChipLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 3, 8, 4), SnapsToDevicePixels = true };
        }
        static readonly Brush HoverBack = new SolidColorBrush(Color.FromArgb(0xF7, 0xFF, 0xFF, 0xFF));

        void MarkLine(Cell c, double x1, double y1, double x2, double y2, Brush stroke, double thick, params double[] dash)
        {
            var a = new LineAnnotation { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = stroke, StrokeThickness = thick, IsEditable = false, IsHitTestVisible = false, AnnotationCanvas = AnnotationCanvas.AboveChart };
            if (dash.Length > 0) a.StrokeDashArray = new DoubleCollection(dash);
            c.Surface.Annotations.Add(a);
            c.Marks.Add(a);
        }

        /// <summary>가장 많이 벌어진 때: 그래프 높이의 세로 점선과, 맨 아래 Run 에서 맨 위 Run 까지의 치수선(8 px 넘게 벌어졌을 때). 치수선이 차지한 자리(꼬리표가 피하게)와 벌어진 px 를 돌려준다.</summary>
        (Rect Bracket, double Px) DrawGap(Cell c, DoubleRange yr, double w, double h)
        {
            double t = c.GapTime, lo = double.MaxValue, hi = double.MinValue;
            if (double.IsNaN(t) || t < _xRange.Min - 1e-9 || t > _xRange.Max + 1e-9) return (Rect.Empty, 0);
            foreach (var l in c.Lines) { int i = 0; double v = At(l.T, l.V, t, ref i); if (Finite(v)) { lo = Math.Min(lo, v); hi = Math.Max(hi, v); } }
            if (lo > hi) return (Rect.Empty, 0);
            double sec = (_xRange.Max - _xRange.Min) / w, val = (yr.Max - yr.Min) / h, px = (hi - lo) / val;   // sec, val = 1 px
            MarkLine(c, t, yr.Min, t, yr.Max, Faint, 1, 3, 3);
            if (px < 8) return (Rect.Empty, px);
            double at = Math.Max(_xRange.Min + 4 * sec, Math.Min(_xRange.Max - 4 * sec, t));   // 맨 끝이면 끝 가로줄이 잘리지 않게
            MarkLine(c, at, lo, at, hi, Navy, 1.5);
            MarkLine(c, at - 4 * sec, lo, at + 4 * sec, lo, Navy, 1.5);
            MarkLine(c, at - 4 * sec, hi, at + 4 * sec, hi, Navy, 1.5);
            return (new Rect(new Point((at - _xRange.Min) / sec - 6, (yr.Max - hi) / val), new Point((at - _xRange.Min) / sec + 6, (yr.Max - lo) / val)), px);
        }

        /// <summary>다른 Run 보다 먼저 끝난 Run 의 선 끝에 그 색의 ×. 없으면 선이 다른 선 밑으로 들어간 것처럼 보인다.</summary>
        void DrawEnds(Cell c, DoubleRange yr, double w, double h)
        {
            double sec = (_xRange.Max - _xRange.Min) / w, val = (yr.Max - yr.Min) / h, last = c.Lines.Max(l => l.T.Length > 0 ? l.T[l.T.Length - 1] : 0);
            foreach (var l in c.Lines)
            {
                int i = l.T.Length - 1;
                while (i >= 0 && !Finite(l.V[i])) i--;
                if (i < 0 || l.T[i] >= 0.99 * last || l.T[i] < _xRange.Min || l.T[i] > _xRange.Max) continue;
                var color = new SolidColorBrush(ColorOf(l.Run.Run));
                double x = l.T[i], y = l.V[i], dx = 3.5 * sec, dy = 3.5 * val;
                MarkLine(c, x - dx, y - dy, x + dx, y + dy, color, 2);
                MarkLine(c, x - dx, y + dy, x + dx, y - dy, color, 2);
            }
        }

        /// <summary>Run 꼬리표(#1, #2 …)를 가장 많이 벌어진 때 가까이에 단다. 선이 붙어 있으면 한 줄로 나란히.
        /// 그래프 밖으로 잘리거나 다른 꼬리표, 다른 선, 치수선을 가리는 자리는 쓰지 않는다. 맞는 자리가 없으면 달지 않는다(누가 누구인지는 옆 숫자 표의 색에 늘 있다).</summary>
        void DrawTags(Cell c, DoubleRange yr, double w, double h, bool longName, Rect gapAt)
        {
            const double tagH = 18, off = 4, gap = 3;
            var box = PlotBox(c);
            if (box.IsEmpty) return;
            double sec = (_xRange.Max - _xRange.Min) / w, val = (yr.Max - yr.Min) / h;   // 1 px
            int W = (int)w;
            // 선마다 가로 1 px 에 하나씩 세로 자리(위가 0)
            var ys = c.Lines.Select(l =>
            {
                var a = new double[W + 1]; int i = 0;
                for (int x = 0; x <= W; x++) { double v = At(l.T, l.V, _xRange.Min + x * sec, ref i); a[x] = Finite(v) ? (yr.Max - v) / val : double.NaN; }
                return a;
            }).ToList();
            double tg = double.IsNaN(c.GapTime) ? (_xRange.Min + _xRange.Max) / 2 : c.GapTime;
            int gx = Math.Max(0, Math.Min(W, (int)Math.Round((tg - _xRange.Min) / sec)));
            var pts = Enumerable.Range(0, ys.Count).Where(k => !double.IsNaN(ys[k][gx])).OrderBy(k => ys[k][gx]).ToList();   // 위에서 아래로
            var groups = new List<(List<int> Lines, int X)>();
            for (int a = 0, b; a < pts.Count; a = b + 1)
            {
                for (b = a; b + 1 < pts.Count && ys[pts[b + 1]][gx] - ys[pts[b]][gx] < 16;) b++;   // a..b 는 한 덩이
                groups.Add((pts.Skip(a).Take(b - a + 1).OrderBy(k => k).ToList(), gx));
            }
            for (int k = 0; k < ys.Count; k++)   // 그 시각에 값이 없는 Run(먼저 끝난 Run)은 제 선에서 가장 가까운 자리에 따로
            {
                if (!double.IsNaN(ys[k][gx])) continue;
                int near = -1;
                for (int x = 0; x <= W; x++) if (!double.IsNaN(ys[k][x]) && (near < 0 || Math.Abs(x - gx) < Math.Abs(near - gx))) near = x;
                if (near >= 0) groups.Add((new List<int> { k }, near));
            }
            var placed = new List<Rect>();
            foreach (var (mine, px) in groups)
            {
                var texts = mine.Select(k => TagText(c.Lines[k].Run, longName)).ToList();
                var wide = texts.Select(TagWidth).ToList();
                double total = wide.Sum() + gap * (wide.Count - 1), best = double.MaxValue;
                if (total + 4 > w) continue;   // 그래프보다 넓은 묶음은 달지 않는다
                var at = Rect.Empty;
                for (int step = 0; step <= 40; step++)
                {
                    double cx = Math.Max(total / 2 + 2, Math.Min(w - total / 2 - 2, px + (step % 2 == 0 ? 1 : -1) * ((step + 1) / 2) * 16));
                    int x0 = Math.Max(0, (int)(cx - total / 2)), x1 = Math.Min(W, (int)(cx + total / 2)), xc = Math.Max(0, Math.Min(W, (int)cx));
                    double hi = double.MaxValue, lo = double.MinValue;   // 이 덩이의 선이 이 폭에서 지나는 맨 위 · 맨 아래
                    foreach (int k in mine) for (int x = x0; x <= x1; x++) if (!double.IsNaN(ys[k][x])) { hi = Math.Min(hi, ys[k][x]); lo = Math.Max(lo, ys[k][x]); }
                    if (hi > lo) continue;
                    double midHi = mine.Select(k => ys[k][xc]).Where(v => !double.IsNaN(v)).DefaultIfEmpty(hi).Min(), midLo = mine.Select(k => ys[k][xc]).Where(v => !double.IsNaN(v)).DefaultIfEmpty(lo).Max();
                    if (midLo - midHi > 24) continue;   // 여기서는 이 덩이의 선이 흩어진다
                    foreach (bool above in new[] { true, false })
                    {
                        var r = new Rect(cx - total / 2, above ? hi - off - tagH : lo + off, total, tagH);
                        if (r.Top < 1 || r.Bottom > h - 1 || placed.Any(o => r.Left < o.Right + 3 && o.Left < r.Right + 3 && r.Top < o.Bottom + 2 && o.Top < r.Bottom + 2)) continue;
                        int hides = 0;
                        for (int k = 0; k < ys.Count; k++) if (!mine.Contains(k)) for (int x = x0; x <= x1; x++) if (ys[k][x] > r.Top - 1 && ys[k][x] < r.Bottom + 1) hides++;   // 다른 선을 가리는 px
                        if (hides > 3 || !gapAt.IsEmpty && r.IntersectsWith(gapAt)) continue;
                        double cost = 0.5 * Math.Abs(cx - px) + 1.5 * (above ? midHi - off - r.Bottom : r.Top - midLo - off) + (above ? 0 : 1) + 2 * hides;
                        if (cost < best) { best = cost; at = r; }
                    }
                }
                if (at.IsEmpty) continue;
                placed.Add(at);
                double left = at.Left;
                for (int i = 0; i < texts.Count; i++)
                {
                    var tag = new Border
                    {
                        Width = wide[i], Height = tagH, Background = TagBack, BorderBrush = new SolidColorBrush(ColorOf(c.Lines[mine[i]].Run.Run)), BorderThickness = new Thickness(1.2), CornerRadius = new CornerRadius(3),
                        Child = new TextBlock { Text = texts[i], FontSize = TagFont, FontWeight = FontWeights.SemiBold, Foreground = Ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 1) }
                    };
                    Canvas.SetLeft(tag, box.X + left); Canvas.SetTop(tag, box.Y + at.Top);
                    c.TagLayer.Children.Add(tag);
                    c.Tags.Add(tag);
                    left += wide[i] + gap;
                }
            }
        }

        const double TagFont = 10.5;
        static readonly Brush TagBack = new SolidColorBrush(Color.FromArgb(0xF0, 0xFF, 0xFF, 0xFF));

        double TextWidth(string text, double size, FontWeight weight) =>
            new FormattedText(text ?? "", Inv, FlowDirection.LeftToRight, new Typeface(FontFamily, FontStyles.Normal, weight, FontStretches.Normal), size, Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip).WidthIncludingTrailingWhitespace;

        double TagWidth(string text) => Math.Ceiling(TextWidth(text, TagFont, FontWeights.SemiBold)) + 11;

        static string TagText(RunItem r, bool longName, int most = 22)
        {
            string s = r.Run.FromFile || longName ? r.Label : $"#{r.Run.RunNo}";
            int tail = most * 6 / 11;
            return s.Length > most ? s.Substring(0, most - 1 - tail) + "…" + s.Substring(s.Length - tail) : s;   // 긴 이름은 대개 앞이나 끝이 다르다
        }

        // ───────────────────────── 숫자 ─────────────────────────
        static (double Factor, string Unit) IntegralUnit(string u)
        {
            switch ((u ?? "").Trim())
            {
                case "kg/s": return (1, "kg");
                case "g/s": return (1, "g");
                case "kg/h": return (1 / 3600.0, "kg");
                case "kW": return (1 / 3600.0, "kWh");
                case "W": return (1 / 3600.0, "Wh");
                case "A": return (1 / 3600.0, "Ah");
                case "km/h": return (1 / 3600.0, "km");
                case "m/s": return (1, "m");
                case "L/m": case "L/min": case "LPM": return (1 / 60.0, "L");
                case "L/s": return (1, "L");
                default: return (0, null);
            }
        }

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string N(double v) => (Math.Abs(v) < 1e-9 ? 0.0 : v).ToString("0.##", Inv);
        // 음의 0(-0.0)은 .NET 이 "-0" 으로 적는다(고도 NED 처음 값 등) → 0
        static string F(double v) => double.IsNaN(v) ? "-" : (v == 0 ? 0.0 : v).ToString("G5", Inv);
        static int Decimals(double maxAbs, int digits) => maxAbs <= 0 || !Finite(maxAbs) ? 0 : Math.Max(0, Math.Min(8, digits - 1 - (int)Math.Floor(Math.Log10(maxAbs))));
        const double Tiny = 1e-4;                             // 이보다 작으면 8.612E-05 처럼. 소수로 적으면 앞의 0 이 길어 칸에서 잘린다
        static string Exp(double v, int digits) => v == 0 ? "0" : v.ToString("0." + new string('0', digits - 1) + "E+00", Inv);
        static string Sig(double v, int digits = 3) => !Finite(v) ? "-" : Math.Abs(v) >= 1e7 || v != 0 && Math.Abs(v) < Tiny ? Exp(v, digits) : v.ToString("F" + Decimals(Math.Abs(v), digits), Inv);

        /// <summary>한 칸(열)의 숫자들을 같은 소수 자리로(가장 큰 값이 네 자리). 부호를 붙이면 + 도 보인다. scale = 그 변수의 가장 큰 크기: 그것의 1조분의 1 이 안 되는
        /// 값(2.22E-16 같은 계산 찌꺼기)은 0 으로 적는다. 원래 값은 풍선 도움말과 복사하는 표에 있다.</summary>
        static List<string> Column(List<double> vs, bool sign = false, int digits = 4, double scale = 0)
        {
            vs = vs.Select(v => Finite(v) && Math.Abs(v) < 1e-12 * scale ? 0.0 : v).ToList();
            double mx = vs.Where(Finite).Select(Math.Abs).DefaultIfEmpty(0).Max();
            int d = Decimals(mx, digits);
            return vs.Select(v =>
            {
                if (!Finite(v)) return "-";
                string s = mx >= 1e7 || mx > 0 && mx < Tiny ? Exp(v, digits) : v.ToString("F" + d, Inv);
                if (s.TrimStart('-').All(ch => ch == '0' || ch == '.')) s = s.TrimStart('-');   // -0.00
                return sign && v > 0 && !s.All(ch => ch == '0' || ch == '.') ? "+" + s : s;
            }).ToList();
        }

        void UpdateNumbers()
        {
            double x0 = _xRange?.Min ?? 0, x1 = _xRange?.Max ?? double.MaxValue;
            var runs = CheckedRuns();
            _stats = new List<Stat>();
            foreach (var key in _shown)   // 결과가 같아 그래프가 없는 변수도(복사할 표에는 들어간다)
                foreach (var it in runs)
                {
                    if (!_data.TryGetValue((key, it.Run), out var d)) continue;
                    string unit = _unit.TryGetValue((key, it.Run), out var eu) ? eu : "";
                    var st = new Stat { Key = key, Name = NameOf(key), Unit = unit, Run = it };
                    double sum = 0, integ = 0, span = 0, pt = double.NaN, py = 0; int rows = 0;
                    void Add(double t, double v)
                    {
                        if (!Finite(v)) { pt = double.NaN; return; }
                        if (st.Count == 0) { st.First = st.Min = st.Max = v; st.From = t; }
                        st.Last = v; st.To = t; st.Count++;
                        if (v < st.Min) st.Min = v; if (v > st.Max) st.Max = v;
                        if (!double.IsNaN(pt)) { integ += 0.5 * (v + py) * (t - pt); span += t - pt; }
                        pt = t; py = v;
                    }
                    int n = d.t.Length, i0 = 0;
                    while (i0 < n && d.t[i0] < x0 - 1e-9) i0++;
                    int i1 = i0;
                    while (i1 < n && d.t[i1] <= x1 + 1e-9) i1++;   // 구간 안의 행 = [i0, i1)
                    // 구간의 끝이 두 행 사이면 그 자리의 값(두 행을 이은 직선)도 넣는다. 안 넣으면 행 간격이 넓은 CSV 의 합과 변화가 모자란다(12/23)
                    int p = Math.Max(0, i0 - 1);
                    if (i0 > 0 && i0 < n && d.t[i0] > x0 + 1e-9) Add(x0, At(d.t, d.y, x0, ref p));
                    for (int i = i0; i < i1; i++) { Add(d.t[i], d.y[i]); if (Finite(d.y[i])) { sum += d.y[i]; rows++; } }
                    p = Math.Max(0, i1 - 1);
                    if (i1 > 0 && i1 < n && d.t[i1 - 1] < x1 - 1e-9) Add(x1, At(d.t, d.y, x1, ref p));
                    var (fac, iu) = IntegralUnit(unit);
                    st.Mean = rows > 0 ? sum / rows : span > 0 ? integ / span : double.NaN;   // 구간 안에 있는 행의 평균
                    if (st.Count > 1 && iu != null) { st.Integral = integ * fac; st.IntegralUnit = iu; }
                    _stats.Add(st);
                }

            foreach (var c in _cells)
            {
                c.GapTime = double.NaN;
                string note = _unitNote.TryGetValue(c.Key, out var un) ? un : "", lead = "", value = "", tail = "", tip = "", per = c.Unit.Length > 0 ? " " + c.Unit : "";
                if (c.Lines.Count < 2) { lead = c.Lines.Count == 1 && runs.Count > 1 ? $"Only in {c.Lines[0].Run.Label}" : ""; note = ""; }
                else if (_mixed.Contains(c.Key)) { lead = note; note = ""; }   // 견줄 수 없으니 차이는 적지 않는다
                else
                {
                    var g = LargestGap(c.Lines.Select(l => (l.T, l.V)).ToList(), x0, x1);
                    double span = _stats.Where(s => s.Key == c.Key && s.Count > 0).Select(s => Math.Max(Math.Abs(s.Max), Math.Abs(s.Min))).DefaultIfEmpty(0).Max();
                    if (g.Gap >= 0 && g.Gap <= 1e-12 * Math.Max(1e-30, span)) lead = "No difference";
                    else if (g.Gap >= 0)
                    {
                        c.GapTime = g.At; lead = "Largest difference "; value = Sig(g.Gap) + per; tail = $" at {N(g.At)} s";
                        var at = c.Lines.Select(l => { int i = 0; return (l.Run, V: At(l.T, l.V, g.At, ref i)); }).Where(q => Finite(q.V)).OrderBy(q => q.V).ToList();
                        var text = Column(at.Select(q => q.V).ToList(), digits: 5);
                        if (at.Count > 1) tip = $"\nHighest: {at[at.Count - 1].Run.Label}, {text[at.Count - 1]}{per}\nLowest: {at[0].Run.Label}, {text[0]}{per}\nThe dashed line on the chart marks this time.";
                    }
                }
                c.Gap.Inlines.Clear();
                if (lead.Length > 0) c.Gap.Inlines.Add(new Run(lead));
                if (value.Length > 0) { c.Gap.Inlines.Add(new Run(value) { Foreground = Navy, FontWeight = FontWeights.SemiBold }); c.Gap.Inlines.Add(new Run(tail)); }
                if (note.Length > 0) c.Gap.Inlines.Add(new Run((lead.Length > 0 ? "   \u00B7   " : "") + note));
                string all = lead + value + tail + (note.Length > 0 ? (lead.Length > 0 ? "   \u00B7   " : "") + note : "") + tip;
                c.Gap.ToolTip = all.Length > 0 ? all : null;
            }

            bool any = _stats.Count > 0 && _cells.Count > 0;
            _range.Text = !any || _xRange == null ? "" : $"{N(_xRange.Min)} - {N(_xRange.Max)} s";
            _fit.Visibility = _rangeBox.Visibility = any && IsZoomed ? Visibility.Visible : Visibility.Collapsed;   // 확대했을 때만. 구간은 늘 숫자 표 머리에 있다
            _count.Text = _runs.Count == 0 ? "No runs" : $"{runs.Count} of {_runs.Count} run{(_runs.Count == 1 ? "" : "s")} shown";
            FitHint();
            bool longName = runs.Where(r => !r.Run.FromFile).Select(r => r.Group).Distinct().Count() > 1;
            foreach (var c in _cells) FillNumbers(c, runs, longName);
            LevelNames();
            BuildTable(runs);
        }

        /// <summary>숫자 표의 Run 이름 칸을 가장 넓은 카드에 맞춰 모두 같은 폭으로(그래프 폭이 서로 같아야 시간 축 하나로 읽는다).
        /// SharedSizeGroup 은 쓰지 않는다: 표를 채울 때마다 제 폭과 맞춘 폭으로 두 번 배치되고, 그래프 크기가 바뀌면 숫자를 다시 채우므로 끝없이 되풀이됐다(12/23).</summary>
        void LevelNames()
        {
            double wide = 0;
            foreach (var c in _cells)
                foreach (UIElement e in c.Nums.Children)
                    if (Grid.GetColumn(e) == 0 && Grid.GetColumnSpan(e) == 1) { e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); wide = Math.Max(wide, e.DesiredSize.Width); }
            foreach (var c in _cells) if (c.Nums.ColumnDefinitions.Count > 0) c.Nums.ColumnDefinitions[0].Width = new GridLength(Math.Ceiling(wide));
        }

        /// <summary>보는 구간을 다 덮지 못하는 Run 이면 "to 131 s" 같은 말(먼저 끝났거나 늦게 시작), 다 덮으면 "".</summary>
        string Cover(Stat s)
        {
            if (_xRange == null) return "";
            double tol = 0.01 * (_xRange.Max - _xRange.Min);
            bool late = s.From > _xRange.Min + tol, early = s.To < _xRange.Max - tol;
            return late && early ? $"{N(s.From)} - {N(s.To)} s" : late ? $"from {N(s.From)} s" : early ? $"to {N(s.To)} s" : "";
        }

        /// <summary>두 Run 이 같은 시간을 덮는지. 먼저 끝난 Run 의 합이나 변화를 끝까지 돈 Run 과 견주면 틀린 말이 된다.</summary>
        bool SameSpan(Stat a, Stat b)
        {
            double tol = 0.01 * ((_xRange?.Max ?? 0) - (_xRange?.Min ?? 0));
            return Math.Abs(a.From - b.From) <= tol && Math.Abs(a.To - b.To) <= tol;
        }

        // ── 그래프 옆 숫자: Run 마다 한 줄. 맨 오른쪽 = 바로 앞 칸(합이나 변화)을 첫 Run 과 견준 것. 넓은 창은 최소, 처음, 끝까지(차례는 복사하는 표와 같다) ──
        void FillNumbers(Cell c, List<RunItem> runs, bool longName)
        {
            var g = c.Nums;
            g.Children.Clear(); g.ColumnDefinitions.Clear(); g.RowDefinitions.Clear();
            var all = runs.Select(r => _stats.FirstOrDefault(s => s.Key == c.Key && ReferenceEquals(s.Run.Run, r.Run) && s.Count > 0)).ToList();
            var st = all.Where(s => s != null).ToList();
            bool blank = st.Count == 0;   // 고른 Run 에 이 변수가 없거나 이 구간에 값이 없다. 칸은 그대로 둔다(비우면 이 그래프만 넓어져 시간 축과 어긋난다)
            double room = _chartScroll.ActualWidth > 0 ? _chartScroll.ActualWidth : Width - 30;
            string unit = blank ? "" : st[0].Unit, iu = blank ? null : st[0].IntegralUnit, per = unit.Length > 0 ? $" [{unit}]" : "";
            bool sameUnit = st.All(s => s.Unit == unit), total = sameUnit && iu != null, against = runs.Count > 1;
            if (!sameUnit) per = "";
            double scale = sameUnit && !blank ? st.Max(s => Math.Max(Math.Abs(s.Min), Math.Abs(s.Max))) : 0;
            // %는 0 이 기준인 양(합이 있는 변수: 전력량, 거리, 유량)에만 쓴다. 0 아래로도 내려가는 변수(배터리 출력 = 충전과 방전)는 합이 0 에 가깝거나 부호가 달라 %가 뜻이 없고,
            // 첫 Run 의 합이 0 이면 나눌 수 없다. 그때는 합의 차이를 그 단위로
            double big = total ? st.Max(q => Finite(q.Integral) ? Math.Abs(q.Integral) : 0) : 0;
            bool below = total && st.Any(q => q.Min < -0.01 * scale), zero = total && !(Math.Abs(st[0].Integral) > 1e-9 * Math.Max(1e-30, big)), share = total && !below && !zero;
            // 덮는 시간이 다른 Run 은 견주지 않는다. 변화와 그 차이는 같은 소수 자리로 적는다
            bool Fair(Stat s) => sameUnit && !ReferenceEquals(s, st[0]) && SameSpan(s, st[0]);
            var change = Column(st.Select(s => s.Change).Concat(st.Select(s => Fair(s) ? s.Change - st[0].Change : double.NaN)).ToList(), sign: true, scale: scale);
            var cols = new List<(string Head, string Tip, double Wide, bool Main, List<string> Text)>();
            void Col(string head, string tip, double wide, Func<Stat, double> of, double noise = -1, bool main = false) => cols.Add((head, tip, wide, main, Column(st.Select(of).ToList(), scale: noise < 0 ? scale : noise)));
            if (room >= 1290) { Col("Start", "Value at the start of this time range" + per, 70, s => s.First); Col("End", "Value at the end of this time range" + per, 70, s => s.Last); }
            if (room >= 1090 || !against) Col("Min", "Lowest value in this time range" + per, 70, s => s.Min);
            Col("Max", "Highest value in this time range" + per, 70, s => s.Max);
            // 좁은 창에서 긴 이름이 있으면 평균을 빼고 그래프에 330 px 을 남긴다(이름 폭은 카드마다 같은 값으로 셈해야 그래프 폭이 서로 같다)
            double names = 32 + runs.Select(r => TextWidth(TagText(r, longName), 12, FontWeights.SemiBold)).DefaultIfEmpty(0).Max();
            if (room - names - (70 + 70 + 84 + (against ? 98 : 70)) >= 330) Col("Mean", "Average in this time range" + per, 70, s => s.Mean);
            if (total) Col($"Total [{iu}]", $"Added up over this time range [{iu}]", 84, s => s.Integral, noise: 0, main: true);
            else cols.Add(("Change", "Value at the end minus value at the start of this time range" + per, 84, true, change.Take(st.Count).ToList()));
            if (against)
            {
                // 합은 %로(share 가 아니면 합의 차이를 그 단위로), 합이 없는 상태(SOC, 온도, 압력)는 변화의 차이를 그 단위로
                string who = blank ? "" : TagText(st[0].Run, longName), first = blank ? "" : st[0].Run.Label;
                var diff = share ? st.Select(s => !Fair(s) || !Finite(s.Integral) ? "-" : Percent(s.Integral, st[0].Integral)).ToList()
                         : total ? Column(st.Select(s => Fair(s) ? s.Integral - st[0].Integral : double.NaN).ToList(), sign: true, scale: big)
                                 : change.Skip(st.Count).ToList();
                if (!blank) diff[0] = "ref.";
                string head = (total ? "Total vs " : "Change vs ") + (who.Length <= 4 ? who : "first");
                cols.Add((head, (share ? $"Total compared with {first}" : total ? $"Total minus the total of {first} [{iu}], not in % because {(below ? "the values also go below zero" : $"the total of {first} is 0")}" : $"Change minus the change of {first}" + per) + ". A run that does not cover the same time is not compared (-).", 98, true, diff));
            }

            if (blank) cols = cols.Select(x => ("", (string)null, x.Wide, x.Main, x.Text)).ToList();

            // 줄 높이: 카드가 낮으면 모두 같은 만큼 줄인다. 늘 짝수(홀수면 글자가 줄마다 1 px 씩 어긋난다)
            double tall = (g.Parent as FrameworkElement)?.ActualHeight ?? 0, rowH = tall > 60 ? Math.Max(16, Math.Min(NumberRow, 2 * Math.Floor((tall - NumberHead - 4) / runs.Count / 2))) : NumberRow;
            g.Margin = new Thickness(3, 0, 7, 0); g.VerticalAlignment = VerticalAlignment.Top;
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            foreach (var x in cols) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(x.Wide) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(NumberHead) });
            foreach (var _ in runs) g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(rowH) });
            TextBlock Put(string text, int row, int col, Brush fore, object tip, int span = 1)
            {
                var t = new TextBlock { Text = text, ToolTip = tip, Foreground = fore, TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 6, 0) };
                Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
                Grid.SetRow(t, row); Grid.SetColumn(t, col); if (span > 1) Grid.SetColumnSpan(t, span);
                g.Children.Add(t);
                return t;
            }
            for (int i = 0; i < runs.Count; i++)   // 줄 사이의 가는 선(머리 밑은 조금 진하게)
            {
                var line = new Border { BorderBrush = i == 0 ? Divider : RowLine, BorderThickness = new Thickness(0, 0, 0, 1), IsHitTestVisible = false, Margin = new Thickness(5, 0, 0, 0) };
                Grid.SetRow(line, i); Grid.SetColumnSpan(line, cols.Count + 1); g.Children.Add(line);
            }
            var span = Put(_range.Text, 0, 0, IsZoomed ? Navy : Muted, "The numbers are for this time range. Drag on a chart to zoom in, double-click to go back.");
            span.FontSize = 11.5; span.TextAlignment = TextAlignment.Left; span.Margin = new Thickness(8, 0, 8, 0); if (IsZoomed) span.FontWeight = FontWeights.SemiBold;
            for (int k = 0; k < cols.Count; k++) Put(cols[k].Head, 0, k + 1, Muted, cols[k].Tip).FontSize = 11.5;
            for (int i = 0; i < runs.Count; i++)
            {
                var s = all[i];
                string cover = s == null ? "" : Cover(s);
                var who = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                who.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(ColorOf(runs[i].Run)), Margin = new Thickness(0, 1, 6, 0), VerticalAlignment = VerticalAlignment.Center });
                who.Children.Add(new TextBlock { Text = TagText(runs[i], longName) + (s != null && !sameUnit && s.Unit.Length > 0 ? $" [{s.Unit}]" : ""), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
                if (cover.Length > 0) who.Children.Add(new TextBlock { Text = cover, FontSize = 11, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 0, 0) });
                who.ToolTip = cover.Length > 0 ? $"This run has results only {(cover.StartsWith("to") || cover.StartsWith("from") ? cover : "for " + cover)}, so its numbers are for that part.\n\n{runs[i].Tip}" : runs[i].Tip;
                Grid.SetRow(who, i + 1); g.Children.Add(who);
                if (s == null) { Put(_data.ContainsKey((c.Key, runs[i].Run)) ? "no data in this time range" : "not in this run", i + 1, 1, Muted, null, cols.Count); continue; }   // 이 구간 전에 끝난 Run 과 이 변수가 없는 Run
                int at = st.IndexOf(s);
                for (int k = 0; k < cols.Count; k++)
                {
                    string text = cols[k].Text[at];
                    var t = Put(text, i + 1, k + 1, text == "-" || text == "ref." ? Faint : cols[k].Main ? Ink : NumInk, NumberTip(s, sameUnit ? st[0] : s, share));
                    if (cols[k].Main && text != "-" && text != "ref.") t.FontWeight = FontWeights.SemiBold;
                }
            }
        }

        static string Percent(double v, double of) { double p = 100 * (v - of) / Math.Abs(of); return p.ToString(Math.Abs(p) >= 1000 ? "+0;-0;0" : "+0.0;-0.0;0.0", Inv) + "%"; }

        /// <summary>숫자의 풍선 도움말: 이 Run 의 처음 · 끝 · 변화 · 최소 · 최대 · 평균 · 합과, 맨 위 Run 과의 차이(덮는 시간이 같을 때만). ratio = 차이를 %로도 적을 수 있는 변수.</summary>
        object NumberTip(Stat s, Stat first, bool ratio)
        {
            var g = new Grid { Margin = new Thickness(3) };
            for (int i = 0; i < 3; i++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            int row = -1;
            void Put(string text, int col, bool bold = false, Brush fore = null, int span = 1)
            {
                var t = new TextBlock { Text = text, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = fore ?? Ink, TextAlignment = col > 0 ? TextAlignment.Right : TextAlignment.Left, Margin = new Thickness(col > 0 ? 14 : 0, 1, 0, 1) };
                Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
                Grid.SetRow(t, row); Grid.SetColumn(t, col); if (span > 1) Grid.SetColumnSpan(t, span);
                g.Children.Add(t);
            }
            void NewRow() { g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); row++; }
            bool vs = !ReferenceEquals(s, first), fair = vs && SameSpan(s, first);
            NewRow(); Put(s.Run.Label, 0, true, null, 2); if (fair) Put("against " + first.Run.Label, 2, false, Muted);
            void Line(string name, double v, double f, string unit, bool share)
            {
                if (!Finite(v)) return;
                NewRow(); Put(name, 0, false, Muted); Put(F(v) + (unit.Length > 0 ? " " + unit : ""), 1);
                if (!fair || !Finite(f)) return;
                double d = v - f;
                Put((d > 0 ? "+" : "") + F(Math.Abs(d) < 1e-12 * Math.Max(1e-30, Math.Abs(f)) ? 0 : d) + (share && f != 0 && d != 0 ? $"  ({100 * d / Math.Abs(f):+0.0;-0.0;0.0}%)" : ""), 2);
            }
            string u = s.Unit;
            Line("Start", s.First, first.First, u, false); Line("End", s.Last, first.Last, u, false); Line("Change", s.Change, first.Change, u, false);
            Line("Min", s.Min, first.Min, u, false); Line("Max", s.Max, first.Max, u, ratio); Line("Mean", s.Mean, first.Mean, u, ratio);
            if (s.IntegralUnit != null) Line("Total", s.Integral, first.Integral, s.IntegralUnit, ratio);
            if (vs && !fair) { NewRow(); Put($"Not compared with {first.Run.Label}: this run covers {N(s.From)} - {N(s.To)} s,\n{first.Run.Label} covers {N(first.From)} - {N(first.To)} s.", 0, false, Muted, 3); }
            return g;
        }

        // ── Run 표: 체크와 이름 | 레이아웃 | 프로파일 | 시작 | 길이 | 바꾼 입력 수 | 서로 다른 입력 ──
        const double HeadMax = 150;

        const int TableRows = 6;   // 세로 막대 없이 보이는 Run 수
        const double RunRow = 26;

        /// <summary>Run 표가 보이는 폭. 줄이 많아 세로 막대가 생길 때는 그 폭을 뺀다. ViewportWidth 는 창을 줄인 직후에 아직 옛 값이라 쓰지 않는다(그대로 쓰면 가로 막대가 남는다).</summary>
        double TableWidth()
        {
            double w = _tableScroll.ActualWidth > 0 ? _tableScroll.ActualWidth : Width - 30;
            return Math.Max(0, _runs.Count > TableRows ? w - SystemParameters.VerticalScrollBarWidth - 1 : w);
        }

        void BuildTable(List<RunItem> runs)
        {
            var g = _table;
            g.Children.Clear(); g.ColumnDefinitions.Clear(); g.RowDefinitions.Clear();
            _runsCard.Visibility = _runs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_runs.Count == 0) return;
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(25) });                    // 묶음 이름
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 24 });      // 칸 이름
            foreach (var _ in _runs) g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(RunRow) });
            int rows = _runs.Count + 2, n = 0;

            void Put(UIElement e, int row, int col, int rowSpan = 1, int colSpan = 1)
            {
                Grid.SetRow(e, row); Grid.SetColumn(e, col); if (rowSpan > 1) Grid.SetRowSpan(e, rowSpan); if (colSpan > 1) Grid.SetColumnSpan(e, colSpan);
                g.Children.Add(e);
            }
            int NewCol(string head, double min, bool right = false, string tip = null, double wide = HeadMax)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = min });
                Put(new TextBlock { Text = head, ToolTip = tip, Foreground = Muted, TextWrapping = TextWrapping.Wrap, MaxWidth = wide, TextAlignment = right ? TextAlignment.Right : TextAlignment.Left, HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 3, 10, 4) }, 1, n);
                return n++;
            }
            TextBlock Val(string text, int row, int col, bool on, bool strong = false, bool right = false, object tip = null, double max = double.PositiveInfinity)
            {
                var t = new TextBlock { Text = text, ToolTip = tip, Foreground = text == "-" ? Faint : on ? Ink : Muted, FontWeight = on && strong ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = max, TextAlignment = right ? TextAlignment.Right : TextAlignment.Left, HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
                Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
                Put(t, row, col);
                return t;
            }
            TextBlock Band(string text, string more = "")
            {
                var b = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0), TextTrimming = TextTrimming.CharacterEllipsis };
                b.Inlines.Add(new Run(text) { FontWeight = FontWeights.SemiBold });
                if (more.Length > 0) b.Inlines.Add(new Run("   " + more) { Foreground = Muted });
                return b;
            }

            double view = TableWidth(), rest = 0;   // 표가 보이는 폭과 그 가운데 입력 칸에 남는 폭
            g.MinWidth = view;
            // 첫 Run 과 다르면 진하게: 레이아웃, 프로파일, 길이, 입력(숫자 표의 "vs" 도 첫 Run 이 기준)
            var parts = _runs.Select(r => r.Parts).ToList();
            var one = runs.Count > 1 ? runs[0] : null;
            var (lay1, pro1) = one?.Parts ?? ("", "");
            double longest = runs.Select(r => r.Run.EndTime).DefaultIfEmpty(0).Max(), end1 = one?.Run.EndTime ?? 0;
            NewCol("Run", 150); NewCol("Layout", 86); NewCol("Profile", 110); NewCol("Started", 74); NewCol("Duration", 66, true, "Simulated time");
            NewCol("Changed from default", 60, true, "Number of inputs that are not the default of the model. Point at a number to see them.", view >= 1250 ? HeadMax : 84);
            var lays = new List<TextBlock>(); var pros = new List<TextBlock>();
            for (int i = 0; i < _runs.Count; i++)
            {
                var it = _runs[i]; var r = it.Run; bool on = _checked.Contains(r), other = on && one != null && !ReferenceEquals(it, one); int row = i + 2;
                string lay = parts[i].Layout, pro = parts[i].Profile;
                Put(RunCell(it), row, 0);
                lays.Add(Val(lay.Length > 0 ? lay : "-", row, 1, on, other && lay.Length > 0 && lay1.Length > 0 && lay != lay1, tip: lay.Length > 0 ? lay : "No _info.txt file next to this CSV", max: view >= 1250 ? 230 : 150));
                pros.Add(Val(pro.Length > 0 ? pro : "-", row, 2, on, other && pro.Length > 0 && pro1.Length > 0 && pro != pro1, tip: pro.Length > 0 ? pro : "No _info.txt file next to this CSV", max: view >= 1250 ? 200 : 140));
                Val(r.StartedAt == default ? "-" : r.StartedAt.Date == DateTime.Today ? r.StartedAt.ToString("HH:mm:ss", Inv) : r.StartedAt.ToString("MM-dd HH:mm", Inv), row, 3, on, tip: r.StartedAt == default ? null : r.StartedAt.ToString("yyyy-MM-dd HH:mm:ss", Inv) + (r.FromFile ? "\n" + r.FilePath : ""));
                bool stopped = r.NaNStep >= 0, early = !it.Live && r.EndTime < 0.99 * longest;
                Val(it.Live ? $"running, {N(r.EndTime)} s" : stopped ? $"{N(r.NaNStep * 0.001)} s (stopped)" : $"{N(r.EndTime)} s", row, 4, on, stopped || other && Math.Abs(r.EndTime - end1) > 0.01 * longest, true, stopped ? $"Stopped at {N(r.NaNStep * 0.001)} s because an output became NaN" : early ? "Ended earlier than the longest checked run" : null);
                Val(r.ChangedCount < 0 ? "-" : r.ChangedCount.ToString(Inv), row, 5, on, false, true, r.ChangedCount < 0 ? "No input record (a CSV file has none)" : r.ChangedCount == 0 ? "All inputs are the defaults" : r.ChangedInputs);
            }
            int first = n;

            // 서로 다른 입력: 폭이 되는 만큼 칸으로, 나머지는 +N more
            if (runs.Count >= 2)
            {
                var diffs = _diffs.Where(d => !d.IsText).ToList();   // 레이아웃과 프로파일은 앞 칸에 늘 있다
                string Head(InputDiff d) => d.Unit.Length > 0 ? $"{d.Name} [{d.Unit}]" : d.Name;
                double Need(InputDiff d, double head) => Math.Max(90, 21 + Math.Max(Math.Min(head, TextWidth(Head(d), 12, FontWeights.Normal)), d.Cells.Max(x => TextWidth(x.Text, 12, FontWeights.SemiBold))));
                double Rest() { g.InvalidateMeasure(); g.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); return view - g.DesiredSize.Width; }   // 앞 칸을 뺀 폭
                g.MinWidth = 0;
                rest = Rest();
                double lack = (diffs.Count == 0 ? 150 : Need(diffs[0], 104) + (diffs.Count > 1 ? 74 : 0)) - rest;
                if (lack > 0)   // 좁은 창: 레이아웃과 프로파일 칸을 줄여(가리키면 전체) 첫 입력과 '+N more' 자리를 낸다
                {
                    double a = lays.Max(t => t.DesiredSize.Width) - 20, b = pros.Max(t => t.DesiredSize.Width) - 20, keep = Math.Max(0, 1 - (lack + 2) / Math.Max(1, a + b));
                    foreach (var t in lays) t.MaxWidth = Math.Max(66, Math.Floor(a * keep));
                    foreach (var t in pros) t.MaxWidth = Math.Max(90, Math.Floor(b * keep));
                    rest = Rest();
                }
                g.MinWidth = view;
                double left = rest;
                static bool Known(string x) => x != "-" && x != "?" && x != "default";   // default = 다른 모델의 기본값이라 값을 모른다
                var show = new List<(InputDiff Diff, double Head)>();
                foreach (var d in diffs)
                {
                    double room = left - (show.Count == diffs.Count - 1 ? 0 : 74), head = Need(d, HeadMax) <= room ? HeadMax : 104;   // 남은 것이 있으면 '+N more' 자리까지, 자리가 모자라면 이름을 더 접는다
                    if (show.Count > 0 && Need(d, head) > room) break;
                    show.Add((d, head)); left -= Need(d, head);
                }
                var more = diffs.Skip(show.Count).ToList();
                foreach (var (d, wide) in show)
                {
                    int col = NewCol(Head(d), 90, true, d.Full, wide);
                    string ref1 = d.Cells.Select(x => x.Text).FirstOrDefault(Known);   // 견줄 값: 값을 아는 첫 Run
                    for (int i = 0; i < runs.Count; i++)
                    {
                        var (text, changed) = d.Cells[i];
                        Val(text, _runs.IndexOf(runs[i]) + 2, col, true, Known(text) && text != ref1, true, changed ? "Changed from the default" : text == "?" ? "Not recorded" : text == "-" ? "No input record (a CSV file has none)" : text == "default" ? "The default of this model" : "Default");
                    }
                }
                if (more.Count > 0) NewCol($"+{more.Count} more", 70, true, string.Join("\n", more.Select(m => m.Full + ": " + string.Join(", ", m.Cells.Select((x, i) => $"{runs[i].Label} {x.Text}")))));
                if (show.Count == 0)
                {
                    int col = NewCol("", 150);
                    foreach (var r in runs) Val(_diffNote.Length > 0 ? "-" : "none", _runs.IndexOf(r) + 2, col, true, tip: _diffNote.Length > 0 ? _diffNote : "The checked runs have the same inputs.");
                }
            }
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });   // 남는 폭
            int cols = n + 1;

            // 바탕과 줄: 묶음 이름 줄, 칸 이름 줄, 줄 사이, 칸 사이
            void Under(UIElement e, int row, int col, int rowSpan, int colSpan) { Put(e, row, col, rowSpan, colSpan); g.Children.Remove(e); g.Children.Insert(0, e); }
            Under(new Border { Background = HeadBack, BorderBrush = StateLine, BorderThickness = new Thickness(0, 0, 0, 1) }, 1, 0, 1, cols);
            Under(new Border { Background = StateBack, BorderBrush = StateLine, BorderThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(5, 5, 0, 0) }, 0, 0, 1, cols);
            for (int i = 2; i < rows - 1; i++) Under(new Border { BorderBrush = Hair, BorderThickness = new Thickness(0, 0, 0, 1) }, i, 0, 1, cols);
            for (int k = 0; k < n; k++) Under(new Border { BorderBrush = Hair, BorderThickness = new Thickness(0, 0, 1, 0), IsHitTestVisible = false }, 1, k, rows - 1, 1);
            Put(Band("Runs", _runs.Count > MaxRuns ? $"up to {MaxRuns} at once" : ""), 0, 0, 1, first);
            if (runs.Count >= 2)
            {
                // 안내는 남는 폭에 다 들어가면 글로, 아니면 그림 하나로(가리키면 전체). 폭을 안 묶으면 안내 때문에 표가 옆으로 밀린다
                var band = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
                var what = Band("Inputs that differ"); what.ToolTip = "Bold = not the same as the first known value of that input"; band.Children.Add(what);
                if (_diffNote.Length > 0)
                {
                    if (TextWidth("Inputs that differ", 12, FontWeights.SemiBold) + TextWidth(_diffNote, 12, FontWeights.Normal) + 40 <= rest) band.Children.Add(new TextBlock { Text = _diffNote, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center });
                    else band.Children.Add(new Border { Background = Brushes.Transparent, Padding = new Thickness(0, 4, 6, 4), ToolTip = _diffNote, Child = new PackIconIonicons { Kind = PackIconIoniconsKind.InformationCircleiOS, Foreground = LinkBlue, Width = 13, Height = 13, VerticalAlignment = VerticalAlignment.Center } });
                }
                Put(new Border { Child = band, BorderBrush = StateLine, BorderThickness = new Thickness(1, 0, 0, 0) }, 0, first, 1, cols - first);
            }

            // 높이: 칸 이름이 몇 줄이든 Run 여섯 줄까지 다 보인다. 더 많으면 반 줄을 걸쳐 밀 수 있음을 알린다. 표가 창보다 넓으면 가로 막대 자리도 더한다
            g.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            _tableScroll.MaxHeight = Math.Ceiling(g.DesiredSize.Height - (_runs.Count > TableRows ? RunRow * (_runs.Count - TableRows - 0.5) : 0) + (g.DesiredSize.Width > view + 0.5 ? SystemParameters.HorizontalScrollBarHeight : 0));
        }

        UIElement RunCell(RunItem it)
        {
            var r = it.Run;
            bool on = _checked.Contains(r);
            var name = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 240, Foreground = on ? Ink : Muted };
            if (r.FromFile) name.Inlines.Add(new Run(it.Label) { FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal });
            else { name.Inlines.Add(new Run(it.Group + " ")); name.Inlines.Add(new Run($"#{r.RunNo}") { FontWeight = FontWeights.SemiBold }); }
            var cb = new CheckBox { Template = CheckTemplate, Content = name, IsChecked = on, Background = on ? new SolidColorBrush(ColorOf(r)) : Brushes.White, ToolTip = it.Tip, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
            cb.Click += (s, e) =>
            {
                bool want = cb.IsChecked == true;
                if (want && _checked.Count >= MaxRuns) { cb.IsChecked = false; SetStatus($"Up to {MaxRuns} runs at once. Uncheck one first."); return; }
                SetChecked(r, want);
                Redraw();
            };
            if (!r.FromFile) return cb;
            cb.Margin = new Thickness(10, 0, 2, 0);
            var kind = new Border { BorderBrush = ChipLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Padding = new Thickness(4, 0, 4, 0), Margin = new Thickness(5, 1, 2, 0), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = "CSV", FontSize = 9.5, Foreground = Muted } };
            var del = FlatButton("×", "Remove this file from the list", Brushes.Transparent, Brushes.Transparent, Muted);
            del.Padding = new Thickness(5, 0, 5, 1); del.Height = 20; del.Margin = new Thickness(0, 0, 6, 0);
            del.Click += (s, e) => { _csvRuns.Remove(r); _checked.Remove(r); RefreshAll(); };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(cb); row.Children.Add(kind); row.Children.Add(del);
            return row;
        }

        /// <summary>입력 차이와 숫자를 탭으로 나눈 글로(Excel 에 붙여 넣기). 표가 비면 null. 맨 끝 칸 = 그 Run 의 숫자가 덮는 시간(먼저 끝난 Run 은 짧다).</summary>
        internal string TableText()
        {
            if (_stats.Count == 0) return null;
            var runs = CheckedRuns();
            var sb = new StringBuilder();
            sb.AppendLine($"Compare Runs, {N(_xRange.Min)} - {N(_xRange.Max)} s");
            if (_diffs.Count > 0)
            {
                sb.AppendLine("Inputs that differ\t" + string.Join("\t", runs.Select(r => r.LegendText)));
                foreach (var d in _diffs) sb.AppendLine(d.Full + "\t" + string.Join("\t", d.Cells.Select(x => x.Text)));
                sb.AppendLine();
            }
            sb.AppendLine("Variable\tRun\tStart\tEnd\tChange\tMin\tMax\tMean\tTotal\tTime covered");
            foreach (var s in _stats)
                sb.AppendLine(string.Join("\t", s.Unit.Length > 0 ? $"{s.Name} [{s.Unit}]" : s.Name, s.Run.LegendText, F(s.First), F(s.Last), F(s.Change), F(s.Min), F(s.Max), F(s.Mean), s.IntegralUnit != null ? $"{F(s.Integral)} {s.IntegralUnit}" : "-", s.Count > 0 ? $"{N(s.From)} - {N(s.To)} s" : "-"));
            return sb.ToString();
        }

        void CopyTable()
        {
            var text = TableText();
            if (text == null) { SetStatus("Nothing to copy yet."); return; }
            for (int i = 0; i < 5; i++)
            {
                try { Clipboard.SetText(text); SetStatus($"Copied the numbers of {CheckedRuns().Count} runs. Paste them into Excel."); return; }
                catch { System.Threading.Thread.Sleep(80); }
            }
            SetStatus("The clipboard is busy. Try again.");
        }

        List<(string Head, double[] T, double[] Y)> DataColumns()
        {
            var cols = new List<(string Head, double[] T, double[] Y)>();
            foreach (var key in _shown)
                foreach (var it in CheckedRuns())
                    if (_data.TryGetValue((key, it.Run), out var d))
                    {
                        string unit = _unit.TryGetValue((key, it.Run), out var eu) ? eu : "";
                        cols.Add(($"{NameOf(key)}{(unit.Length > 0 ? $" [{unit}]" : "")} | {it.LegendText}".Replace(",", ";").Replace("\"", "'"), d.t, d.y));
                    }
            return cols;
        }

        async void SaveDataCsv()
        {
            var cols = DataColumns();
            if (cols.Count == 0) { SetStatus("Nothing to save yet. Check runs and add variables first."); return; }
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save the compared data", Filter = "CSV files (*.csv)|*.csv", FileName = $"CompareRuns_{DateTime.Now:yyyyMMdd_HHmm}.csv",
                InitialDirectory = Directory.Exists(GenericPortDllModel.LastExportDirectory) ? GenericPortDllModel.LastExportDirectory : ""
            };
            if (dlg.ShowDialog(this) != true) return;
            string path = dlg.FileName;
            SetStatus($"Saving {path}...");
            try
            {
                var (rows, n) = await System.Threading.Tasks.Task.Run(() => WriteDataCsv(path, cols));   // 파일이 막혀 있으면 20초쯤 다시 해 본다. 그동안 화면이 멈추지 않게
                SetStatus($"Saved {rows} rows × {n} columns: {path}");
            }
            catch (Exception ex)
            {
                SetStatus("");
                MessageBox.Show(ReferenceEquals(_open, this) ? this : Application.Current?.MainWindow, $"Could not save the file:\n{dlg.FileName}\n\n{ex.Message}", "Save data CSV", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>고른 변수 × 체크한 Run 을 CSV 하나로(Time_s, 열마다 '변수 [단위] | Run'). 시각이 같은 값끼리 한 행, 없는 칸은 비움.
        /// 내용을 메모리에서 다 만든 뒤 바로 덮어쓴다(막히면 다시, FileRetry). 행 수 · 열 수를 돌려준다.</summary>
        internal (int Rows, int Cols) WriteDataCsv(string path) => WriteDataCsv(path, DataColumns());

        static (int Rows, int Cols) WriteDataCsv(string path, List<(string Head, double[] T, double[] Y)> cols)
        {
            var steps = new SortedSet<long>();
            var maps = new List<Dictionary<long, double>>();
            foreach (var c in cols)
            {
                var m = new Dictionary<long, double>(c.T.Length);
                for (int i = 0; i < c.T.Length; i++) { long k = (long)Math.Round(c.T[i] * 1000.0); m[k] = c.Y[i]; steps.Add(k); }
                maps.Add(m);
            }
            var sb = new StringBuilder();
            sb.Append("Time_s");
            foreach (var c in cols) sb.Append(',').Append(c.Head);
            sb.AppendLine();
            foreach (var k in steps)
            {
                sb.Append((k * 0.001).ToString("0.###", Inv));
                foreach (var m in maps) { sb.Append(','); if (m.TryGetValue(k, out double v) && !double.IsNaN(v)) sb.Append(v.ToString("G", Inv)); }
                sb.AppendLine();
            }
            string text = sb.ToString();
            HoRang2Sea.Services.FileRetry.Run(() => File.WriteAllText(path, text, new UTF8Encoding(true)));
            return (steps.Count, cols.Count);
        }

        // ───────────────────────── 서로 다른 입력 ─────────────────────────
        static bool CutList(RunItem r) => (r.Run.ChangedInputs ?? "").Contains("… and ");   // 바꾼 입력이 40개를 넘으면 목록이 잘린다

        /// <summary>체크한 Run 끼리 값이 다른 입력(레이아웃 · 프로파일이 다르면 맨 앞). Note 는 다 견주지 못한 까닭(없으면 "").</summary>
        static (List<InputDiff>, string) InputDiffs(List<RunItem> runs)
        {
            var list = new List<InputDiff>();
            var note = new List<string>();
            if (runs.Count < 2) return (list, "");
            if (runs.Select(x => x.Run.Title ?? "").Distinct().Count() > 1)
            {
                var d = new InputDiff { Key = "Layout and profile", Name = "Layout and profile", IsText = true };
                foreach (var it in runs) d.Cells.Add((it.Run.Title ?? "", true));
                list.Add(d);
            }
            // 이름은 글자만 견준다(NEXO 'Battery Initial Soc' = Sonata 'Battery initial SOC'). 안 바꾼 Run 의 값은 같은 모델의 기본값일 때만 적는다 —
            // 다른 모델은 기본값이 달라 "default" 라고만 적는다(12/23, 그전에는 상대 모델의 기본값이 보였다).
            var maps = new List<Dictionary<string, (string Name, string Default, string Value, string Unit)>>();
            foreach (var it in runs)
            {
                if (it.Run.ChangedCount < 0) { maps.Add(null); continue; }
                var m = new Dictionary<string, (string, string, string, string)>();
                foreach (var kv in it.Run.ChangedMap()) m[Norm(kv.Key)] = (kv.Key, kv.Value.Default, kv.Value.Value, kv.Value.Unit);
                maps.Add(m);
            }
            var keys = new List<string>();
            foreach (var m in maps) if (m != null) foreach (var k in m.Keys) if (!keys.Contains(k)) keys.Add(k);
            foreach (var k in keys)
            {
                string shown = maps.First(m => m != null && m.ContainsKey(k))[k].Name;
                int cut = shown.LastIndexOf(" / ", StringComparison.Ordinal);
                var units = maps.Where(m => m != null && m.ContainsKey(k)).Select(m => m[k].Unit).Where(u => u.Length > 0).GroupBy(UnitKey).Select(g => g.First()).ToList();   // 단위가 하나면 칸 이름에, 모델마다 다르면 값마다
                string With(string v, string u) => units.Count > 1 && u.Length > 0 ? v + " " + u : v;
                var d = new InputDiff { Key = shown, Name = cut >= 0 ? shown.Substring(cut + 3) : shown, Unit = units.Count == 1 ? units[0] : "" };
                for (int i = 0; i < runs.Count; i++)
                {
                    if (maps[i] == null) { d.Cells.Add(("-", false)); continue; }
                    if (maps[i].TryGetValue(k, out var p)) { d.Cells.Add((With(p.Value, p.Unit), p.Value != p.Default)); continue; }
                    if (CutList(runs[i])) { d.Cells.Add(("?", false)); continue; }   // 목록이 잘려 이 입력을 바꿨는지 모른다
                    int peer = Enumerable.Range(0, runs.Count).FirstOrDefault(j => maps[j] != null && maps[j].ContainsKey(k) && runs[j].Run.Model.Length > 0 && runs[j].Run.Model == runs[i].Run.Model, -1);
                    d.Cells.Add((peer >= 0 ? With(maps[peer][k].Default, maps[peer][k].Unit) : "default", false));
                }
                if (d.Cells.Where((x, i) => maps[i] != null).Select(x => x.Text).Distinct().Count() >= 2) list.Add(d);
            }
            foreach (var g in list.Where(d => !d.IsText).GroupBy(d => d.Name).Where(g => g.Count() > 1)) foreach (var d in g) d.Name = d.Key;   // 표가 다른 같은 이름
            if (maps.Any(m => m == null)) note.Add("Runs from a CSV file have no input record.");
            if (runs.Any(CutList)) note.Add("Only the first 40 changed inputs of each run are recorded. \"?\" = not recorded.");
            if (runs.Where(x => !x.Run.FromFile).Select(x => x.Run.Model).Distinct().Count() > 1) note.Add("Different models: only the inputs changed from the defaults are listed. \"default\" is the default of that model.");
            return (list, string.Join(" ", note));
        }
    }
}
