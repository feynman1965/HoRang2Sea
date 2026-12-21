using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HoRang2Sea.Models;
using ColumnDefinition = HoRang2Sea.Models.ColumnDefinition;   // System.Windows.Controls.ColumnDefinition 과 이름이 같음

namespace HoRang2Sea.Views
{
    /// <summary>
    /// 입력 화면 다이어그램 자리에 대학 P&ID 그림을 보여 준다(2026-10-13).
    /// - 그림 · 누를 영역: Resource/Pid/pid_map.json + *.png (배포자료/03_작업/PID_앱적용_1013/_작업/build_pid_assets.py 가 만듦)
    /// - 찾는 키: 모델(뷰모델 이름에서 "ModuleViewModel" 뺀 것) → 레이아웃 D{DesignLayout}C{ControlLayout}
    /// - 부품을 누르면 예전 다이어그램 클릭과 같이 Property 패널(Data · OutputData · PropertyImagePath)을 채운다.
    /// - 그림에 없는 부품은 위쪽 버튼으로 고른다. Property 의 Show 로 켠 값은 그림의 부품 아래에 표시한다.
    /// - 그림은 흰 여백을 뺀 칸(pid_map.json "crop", 모델마다 하나)만 보여 주고, 모듈 뷰의 P&ID 칸(diagramPanel) 너비를 그 비율에 맞춘다.
    /// 뷰모델은 차종마다 다른 클래스라 공통 속성(Database · Data · OutputData · PropertyImagePath · DesignLayout · ControlLayout)을 이름으로 읽는다.
    /// </summary>
    public class PidView : UserControl
    {
        private sealed class PidSpot
        {
            public string Table;
            public Rect Box;
        }

        private sealed class PidLayout
        {
            public string Image;
            public Rect Crop;      // 보일 칸(흰 여백 뺌, add_pid_crop.py) — 없으면 그림 전체
            public List<PidSpot> Spots = new List<PidSpot>();
        }

        private static readonly Brush Accent = Frozen(Color.FromRgb(0x2F, 0x55, 0x97));
        private static readonly Brush HoverFill = Frozen(Color.FromArgb(0x26, 0x2F, 0x55, 0x97));
        private static readonly Brush SelectedFill = Frozen(Color.FromArgb(0x3A, 0x2F, 0x55, 0x97));
        private static readonly Brush ChipFill = Frozen(Color.FromRgb(0xEE, 0xF2, 0xF6));
        private static readonly Brush ChipBorder = Frozen(Color.FromRgb(0xC5, 0xCE, 0xD8));
        private static readonly Brush MutedText = Frozen(Color.FromRgb(0x78, 0x86, 0x94));

        private static Dictionary<string, Dictionary<string, PidLayout>> _map;
        private static double _mapW = 2400, _mapH = 1350;

        private readonly WrapPanel _chips = new WrapPanel { Margin = new Thickness(4, 3, 4, 3) };
        private readonly Grid _viewport = new Grid { ClipToBounds = true, Background = Brushes.White };
        private readonly Viewbox _viewbox = new Viewbox { Stretch = Stretch.Uniform };
        private readonly Canvas _canvas = new Canvas { ClipToBounds = true };
        private readonly ScaleTransform _scale = new ScaleTransform(1, 1);
        private readonly TranslateTransform _shift = new TranslateTransform(0, 0);
        private readonly TextBlock _missing = new TextBlock
        {
            Text = "P&ID drawing for this layout is not available yet.\nUse the component buttons above to open each component.",
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 14,
            Foreground = Frozen(Color.FromRgb(0x54, 0x6E, 0x7A)),
            Visibility = Visibility.Collapsed,
        };
        private readonly TextBlock _hint = new TextBlock
        {
            Text = "Click a component to see its properties  ·  Wheel: zoom  ·  Drag or right-drag: pan  ·  Double-click: fit",
            FontSize = 11,
            Foreground = Frozen(Color.FromRgb(0x90, 0xA4, 0xAE)),
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(8, 1, 8, 2),
            IsHitTestVisible = false,
        };
        private readonly Border _hintBar = new Border();   // 그림 아래 띠(안내 글이 그림에 겹치지 않게)
        private readonly StackPanel _offList = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(8, 0, 0, 8),
            IsHitTestVisible = false,
        };

        private readonly List<Border> _spots = new List<Border>();
        // 선택 · 지나갈 때 보이는 사각형(누르는 영역과 따로) — 부품 상자보다 SpotPad(그림 픽셀)만큼 바깥에 그려 부품에 딱 붙지 않게(10/15 검수 15)
        private readonly Dictionary<Border, Border> _halo = new Dictionary<Border, Border>();
        private static double SpotPad = 20;
        private readonly List<INotifyCollectionChanged> _watched = new List<INotifyCollectionChanged>();
        private object _vm;
        private PidLayout _layout;
        private string _selected;
        private Point _down;
        private Vector _downShift;
        private bool _pressed, _dragged;

        // 입력 화면 P&ID 칸 너비 = 그림 높이 × 그림 비율(2026-10-13). 오른쪽(Property · Velocity Profile)에는 FitRightMin 을 남긴다
        // (610 = Property 입력 표 Show · Value · Unit · Min · Max 가 가로 스크롤 없이 들어가는 너비).
        private const double FitRightMin = 610, FitPidMin = 360;
        private DevExpress.Xpf.Docking.BaseLayoutItem _host;
        private FrameworkElement _hostManager;
        private double _fitWidth = double.NaN;     // 마지막으로 넣은 너비 — 사용자가 칸 경계를 끌어 바꿨는지 알아보려고
        private bool _userSized, _fitQueued, _fitForce;

        public PidView()
        {
            _viewbox.Child = _canvas;
            _viewbox.RenderTransform = new TransformGroup { Children = { _scale, _shift } };
            _viewport.Children.Add(_viewbox);
            _viewport.Children.Add(_missing);
            _viewport.Children.Add(_offList);

            var top = new Border
            {
                Background = Frozen(Color.FromRgb(0xF8, 0xF9, 0xFA)),
                BorderBrush = Frozen(Color.FromRgb(0xE0, 0xE0, 0xE0)),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Child = _chips,
            };
            DockPanel.SetDock(top, Dock.Top);
            _hintBar.Background = Frozen(Color.FromRgb(0xF8, 0xF9, 0xFA));
            _hintBar.BorderBrush = Frozen(Color.FromRgb(0xE0, 0xE0, 0xE0));
            _hintBar.BorderThickness = new Thickness(0, 1, 0, 0);
            _hintBar.Child = _hint;
            DockPanel.SetDock(_hintBar, Dock.Bottom);
            var root = new DockPanel { LastChildFill = true };
            root.Children.Add(top);
            root.Children.Add(_hintBar);
            root.Children.Add(_viewport);
            Content = root;

            _viewport.PreviewMouseWheel += OnWheel;
            _viewport.PreviewMouseLeftButtonDown += OnDown;
            _viewport.PreviewMouseMove += OnMove;
            _viewport.PreviewMouseLeftButtonUp += OnUp;
            // 오른쪽 끌기로도 이동 — 프로파일 · 결과 그래프와 같은 규칙(12/21 디에스필터 의견서: 화면마다 마우스 단추 기능이 달라 헷갈림)
            _viewport.PreviewMouseRightButtonDown += OnDown;
            _viewport.PreviewMouseRightButtonUp += OnUp;
            DataContextChanged += (s, e) => { Attach(e.NewValue); Refresh(); };
            Loaded += (s, e) => AttachHost();
            Unloaded += (s, e) => DetachHost();
            // 그림 자리 높이(버튼 줄이 몇 줄로 접히는지에 따라서도 바뀜)가 바뀌면 다시 맞춤
            _viewport.SizeChanged += (s, e) => { if (e.HeightChanged) QueueFit(false); };
        }

        private static Brush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        // ───────── 그림 목록(pid_map.json) ─────────
        private static Dictionary<string, Dictionary<string, PidLayout>> Map
        {
            get
            {
                if (_map != null) return _map;
                _map = new Dictionary<string, Dictionary<string, PidLayout>>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    var asm = Assembly.GetExecutingAssembly().GetName().Name;
                    var info = Application.GetResourceStream(new Uri($"/{asm};component/Resource/Pid/pid_map.json", UriKind.Relative));
                    if (info == null) return _map;
                    using (var doc = JsonDocument.Parse(info.Stream))
                    {
                        var root = doc.RootElement;
                        _mapW = root.GetProperty("w").GetDouble();
                        _mapH = root.GetProperty("h").GetDouble();
                        foreach (var model in root.GetProperty("models").EnumerateObject())
                        {
                            var layouts = new Dictionary<string, PidLayout>(StringComparer.OrdinalIgnoreCase);
                            foreach (var lay in model.Value.EnumerateObject())
                            {
                                var pl = new PidLayout { Image = lay.Value.GetProperty("img").GetString(), Crop = new Rect(0, 0, _mapW, _mapH) };
                                if (lay.Value.TryGetProperty("crop", out var cr))
                                    pl.Crop = new Rect(cr[0].GetDouble(), cr[1].GetDouble(), cr[2].GetDouble(), cr[3].GetDouble());
                                foreach (var s in lay.Value.GetProperty("spots").EnumerateArray())
                                    pl.Spots.Add(new PidSpot
                                    {
                                        Table = s[0].GetString(),
                                        Box = new Rect(s[1].GetDouble(), s[2].GetDouble(), s[3].GetDouble(), s[4].GetDouble()),
                                    });
                                layouts[lay.Name] = pl;
                            }
                            _map[model.Name] = layouts;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"PidView: pid_map.json 읽기 실패 — {ex.Message}");
                }
                return _map;
            }
        }

        // ───────── 뷰모델 ─────────
        private void Attach(object vm)
        {
            if (_vm is INotifyPropertyChanged old) old.PropertyChanged -= OnVmChanged;
            _vm = vm;
            _selected = null;
            if (_vm is INotifyPropertyChanged now) now.PropertyChanged += OnVmChanged;
        }

        private void OnVmChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "DesignLayout" || e.PropertyName == "ControlLayout" || e.PropertyName == "Database")
                Dispatcher.BeginInvoke(new Action(Refresh));
        }

        private object VmProp(string name)
        {
            try { return _vm?.GetType().GetProperty(name)?.GetValue(_vm); }
            catch { return null; }
        }

        private DatabaseDefinition Database => VmProp("Database") as DatabaseDefinition;

        private string LayoutKey()
        {
            int d = VmProp("DesignLayout") is int a ? a : 0;
            int c = VmProp("ControlLayout") is int b ? b : 0;
            return $"D{d}C{c}";
        }

        private string ModelName()
        {
            // 실행 중 뷰모델은 DevExpress 가 만든 하위 클래스(CarnivalModuleViewModel_<guid>)라 상위 클래스에서 찾는다
            const string suffix = "ModuleViewModel";
            for (var t = _vm?.GetType(); t != null; t = t.BaseType)
                if (t.Name.EndsWith(suffix)) return t.Name.Substring(0, t.Name.Length - suffix.Length);
            return null;
        }

        private TableDefinition FindTable(string name)
        {
            var db = Database;
            return db?.Tables?.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>예전 다이어그램 클릭(DiagramDoubleClicked)과 같은 일: Property 패널에 그 부품의 입력 · 출력 · 상세 그림.</summary>
        private void Select(string tableName)
        {
            var t = FindTable(tableName);
            if (t == null) return;
            if (VmProp("Data") is IList data)
            {
                data.Clear();
                foreach (var c in t.Columns) data.Add(c);
            }
            if (VmProp("OutputData") is IList outs)
            {
                outs.Clear();
                foreach (var o in t.OutputColumns) outs.Add(o);
            }
            var p = _vm.GetType().GetProperty("PropertyImagePath");
            if (p != null && p.CanWrite) p.SetValue(_vm, @"/Resource/Detail/" + t.Name + @"Detail.svg");
            _selected = t.Name;
            UpdateSelection();
        }

        // ───────── 화면 ─────────
        private void Refresh()
        {
            foreach (var w in _watched) w.CollectionChanged -= OnShownChanged;
            _watched.Clear();
            _canvas.Children.Clear();
            _spots.Clear();
            _halo.Clear();
            ResetZoom();

            var db = Database;
            _layout = null;
            var model = ModelName();
            if (model != null && Map.TryGetValue(model, out var layouts)) layouts.TryGetValue(LayoutKey(), out _layout);

            var img = _layout == null ? null : LoadImage(_layout.Image);
            if (img == null)
            {
                _layout = null;
                _viewbox.Visibility = Visibility.Collapsed;
                _hintBar.Visibility = Visibility.Collapsed;
                _missing.Visibility = _vm == null ? Visibility.Collapsed : Visibility.Visible;
            }
            else
            {
                _viewbox.Visibility = Visibility.Visible;
                _hintBar.Visibility = Visibility.Visible;
                _missing.Visibility = Visibility.Collapsed;
                // 캔버스 = 보일 칸 크기. 그림 · 영역은 칸 왼쪽 위만큼 옮겨 놓는다(칸 밖은 잘림)
                var crop = _layout.Crop;
                _canvas.Width = crop.Width;
                _canvas.Height = crop.Height;
                var picture = new Image { Source = img, Width = _mapW, Height = _mapH, IsHitTestVisible = false };
                Canvas.SetLeft(picture, -crop.X);
                Canvas.SetTop(picture, -crop.Y);
                _canvas.Children.Add(picture);
                // 큰 영역을 먼저 깔고 작은 영역을 위에(겹친 곳은 작은 부품이 눌린다)
                foreach (var s in _layout.Spots.OrderByDescending(s => s.Box.Width * s.Box.Height))
                {
                    // 그림 칸(_canvas, ClipToBounds) 밖으로 나가면 테두리 한 변이 잘리므로 칸 안까지만(가장자리 부품, 10/18)
                    var hr = new Rect(s.Box.X - crop.X - SpotPad, s.Box.Y - crop.Y - SpotPad, s.Box.Width + 2 * SpotPad, s.Box.Height + 2 * SpotPad);
                    hr.Intersect(new Rect(0, 0, crop.Width, crop.Height));
                    if (hr.IsEmpty) hr = new Rect(s.Box.X - crop.X, s.Box.Y - crop.Y, s.Box.Width, s.Box.Height);
                    var h = new Border
                    {
                        Width = hr.Width,
                        Height = hr.Height,
                        Background = Brushes.Transparent,
                        BorderBrush = Accent,
                        CornerRadius = new CornerRadius(10),
                        IsHitTestVisible = false,
                    };
                    Canvas.SetLeft(h, hr.X);
                    Canvas.SetTop(h, hr.Y);
                    _canvas.Children.Add(h);
                    var b = new Border
                    {
                        Width = s.Box.Width,
                        Height = s.Box.Height,
                        Background = Brushes.Transparent,
                        Cursor = Cursors.Hand,
                        Tag = s.Table,
                        ToolTip = s.Table,
                    };
                    Canvas.SetLeft(b, s.Box.X - crop.X);
                    Canvas.SetTop(b, s.Box.Y - crop.Y);
                    b.MouseEnter += (o, e) => StyleSameTable((Border)o, true);
                    b.MouseLeave += (o, e) => StyleSameTable((Border)o, false);
                    b.MouseLeftButtonUp += (o, e) => { if (!_dragged) Select((string)((Border)o).Tag); };
                    _canvas.Children.Add(b);
                    _spots.Add(b);
                    _halo[b] = h;
                }
            }

            BuildChips(db);
            if (db?.Tables != null)
                foreach (var t in db.Tables)
                    if (t.VisibleData is INotifyCollectionChanged n)
                    {
                        n.CollectionChanged += OnShownChanged;
                        _watched.Add(n);
                    }
            BuildShownValues();
            UpdateSelection();
            QueueFit(false);
        }

        private static BitmapImage LoadImage(string file)
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly().GetName().Name;
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri($"pack://application:,,,/{asm};component/Resource/Pid/{file}", UriKind.Absolute);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"PidView: 그림 {file} 읽기 실패 — {ex.Message}");
                return null;
            }
        }

        private void BuildChips(DatabaseDefinition db)
        {
            _chips.Children.Clear();
            if (db?.Tables == null) return;
            var inDrawing = new HashSet<string>(_layout?.Spots.Select(s => s.Table) ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            _chips.Children.Add(new TextBlock
            {
                Text = "Components",
                FontWeight = FontWeights.SemiBold,
                Foreground = MutedText,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 6, 0),
            });
            foreach (var t in db.Tables)
            {
                var onDrawing = inDrawing.Contains(t.Name);
                var chip = new Border
                {
                    Tag = t.Name,
                    CornerRadius = new CornerRadius(3),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(7, 0, 7, 1),
                    Margin = new Thickness(2, 1, 2, 1),
                    Cursor = Cursors.Hand,
                    ToolTip = onDrawing ? t.Name : t.Name + " (not in this drawing)",
                    Child = new TextBlock { Text = t.Name, FontSize = 11, FontStyle = onDrawing ? FontStyles.Normal : FontStyles.Italic },
                };
                chip.MouseLeftButtonUp += (o, e) => Select((string)((Border)o).Tag);
                _chips.Children.Add(chip);
            }
        }

        private void StyleSpot(Border b, bool hover)
        {
            bool sel = string.Equals((string)b.Tag, _selected, StringComparison.OrdinalIgnoreCase);
            var h = _halo.TryGetValue(b, out var halo) ? halo : b;   // 누르는 영역(b)은 투명 그대로, 보이는 사각형(h)만 칠함
            h.Background = sel ? SelectedFill : hover ? HoverFill : Brushes.Transparent;
            h.BorderThickness = new Thickness(sel ? 8 : hover ? 5 : 0);
        }

        // 같은 표를 가리키는 칸(예: Sea 의 프로펠러와 선체 = 프로파일 표)은 마우스를 올려도 함께 강조(12/21 해양대 의견서 — 누르면 이미 함께 선택됨)
        private static bool SameTable(Border a, Border b) => string.Equals((string)a.Tag, (string)b.Tag, StringComparison.OrdinalIgnoreCase);
        private void StyleSameTable(Border b, bool hover)
        {
            foreach (var x in _spots) if (SameTable(x, b)) StyleSpot(x, hover);
        }

        private void UpdateSelection()
        {
            foreach (var b in _spots) StyleSpot(b, _spots.Any(x => x.IsMouseOver && SameTable(x, b)));
            var inDrawing = new HashSet<string>(_layout?.Spots.Select(s => s.Table) ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            foreach (var chip in _chips.Children.OfType<Border>())
            {
                var name = (string)chip.Tag;
                bool sel = string.Equals(name, _selected, StringComparison.OrdinalIgnoreCase);
                chip.Background = sel ? Accent : ChipFill;
                chip.BorderBrush = sel ? Accent : ChipBorder;
                ((TextBlock)chip.Child).Foreground = sel ? Brushes.White : inDrawing.Contains(name) ? Brushes.Black : MutedText;
            }
        }

        // ───────── Property 의 Show 로 켠 값 ─────────
        private void OnShownChanged(object sender, NotifyCollectionChangedEventArgs e) => BuildShownValues();

        private void BuildShownValues()
        {
            foreach (var old in _canvas.Children.OfType<FrameworkElement>().Where(c => "values".Equals(c.Tag)).ToList())
                _canvas.Children.Remove(old);
            _offList.Children.Clear();
            var db = Database;
            if (db?.Tables == null) return;
            foreach (var t in db.Tables)
            {
                var shown = (t.VisibleData ?? new System.Collections.ObjectModel.ObservableCollection<object>())
                    .Where(x => x is ColumnDefinition || x is OutputDefinition).ToList();
                if (shown.Count == 0) continue;
                var spot = _layout?.Spots.FirstOrDefault(s => string.Equals(s.Table, t.Name, StringComparison.OrdinalIgnoreCase));
                if (spot != null)
                {
                    var panel = new StackPanel();
                    foreach (var x in shown) panel.Children.Add(ValueLine(x, null, 24));
                    var box = new Border
                    {
                        Tag = "values",
                        Child = panel,
                        Background = Frozen(Color.FromArgb(0xEE, 0xFF, 0xFF, 0xFF)),
                        BorderBrush = Accent,
                        BorderThickness = new Thickness(2),
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(6, 2, 6, 3),
                        IsHitTestVisible = false,
                    };
                    // 부품 아래에 두되, 보일 칸 밖으로 나가면 부품 위로
                    box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    var size = box.DesiredSize;
                    var crop = _layout.Crop;
                    double y = spot.Box.Bottom - crop.Y + 4;
                    if (y + size.Height > crop.Height) y = Math.Max(0, spot.Box.Y - crop.Y - size.Height - 4);
                    Canvas.SetLeft(box, Math.Max(0, Math.Min(spot.Box.X - crop.X, crop.Width - size.Width)));
                    Canvas.SetTop(box, y);
                    Panel.SetZIndex(box, 10);
                    _canvas.Children.Add(box);
                }
                else
                {
                    // 그림에 없는 부품(또는 그림이 없는 레이아웃) — 왼쪽 아래 목록
                    foreach (var x in shown) _offList.Children.Add(ValueLine(x, t.Name, 11));
                }
            }
            _offList.Background = _offList.Children.Count > 0 ? Frozen(Color.FromArgb(0xEE, 0xFF, 0xFF, 0xFF)) : null;
        }

        // P&ID 값 글도 Property 표처럼 12자리로(298.14999999999998 → 298.15, 12/21). 칸의 값은 그대로.
        private sealed class ShowNumber : IValueConverter
        {
            public static readonly ShowNumber Instance = new ShowNumber();
            public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
                => value is string s ? HoRang2Sea.Services.GridInput.Show(s) : value;
            public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
                => Binding.DoNothing;
        }

        private static TextBlock ValueLine(object item, string table, double size)
        {
            var tb = new TextBlock { FontSize = size };
            if (table != null) tb.Inlines.Add(new Run(table + "  ") { Foreground = MutedText });
            if (item is ColumnDefinition c)
            {
                tb.Inlines.Add(new Run(c.Name + " = "));
                var v = new Run { FontWeight = FontWeights.SemiBold, Foreground = Accent };
                v.SetBinding(Run.TextProperty, new Binding(nameof(ColumnDefinition.Init)) { Source = c, Mode = BindingMode.OneWay, Converter = ShowNumber.Instance });
                tb.Inlines.Add(v);
                if (!string.IsNullOrEmpty(c.Unit)) tb.Inlines.Add(new Run(" " + c.Unit) { Foreground = MutedText });
            }
            else if (item is OutputDefinition o)
            {
                tb.Inlines.Add(new Run(o.Name + " = "));
                var v = new Run { FontWeight = FontWeights.SemiBold, Foreground = Brushes.DarkGreen };
                v.SetBinding(Run.TextProperty, new Binding(nameof(OutputDefinition.Value)) { Source = o, Mode = BindingMode.OneWay });
                tb.Inlines.Add(v);
                if (!string.IsNullOrEmpty(o.Unit)) tb.Inlines.Add(new Run(" " + o.Unit) { Foreground = MutedText });
            }
            return tb;
        }

        // ───────── P&ID 칸 너비를 그림 비율에 ─────────
        private void AttachHost()
        {
            DetachHost();
            // 모듈 뷰의 diagramPanel(가로 묶음 안) — 다른 곳(시험 창 등)에 붙으면 너비를 건드리지 않는다
            _host = DevExpress.Xpf.Docking.DockLayoutManager.GetLayoutItem(this);
            for (DependencyObject d = this; _host == null && d != null; d = LogicalTreeHelper.GetParent(d))
                _host = d as DevExpress.Xpf.Docking.BaseLayoutItem;
            _hostManager = DevExpress.Xpf.Docking.DockLayoutManager.GetDockLayoutManager(this);
            if (_hostManager != null) _hostManager.SizeChanged += OnManagerSized;
            _userSized = false;
            QueueFit(true);
        }

        private void DetachHost()
        {
            if (_hostManager != null) _hostManager.SizeChanged -= OnManagerSized;
            _hostManager = null;
            _host = null;
        }

        private void OnManagerSized(object sender, SizeChangedEventArgs e)
        {
            _userSized = false;     // 창 크기가 바뀌면 다시 그림 비율로
            QueueFit(true);
        }

        private void QueueFit(bool force)
        {
            _fitForce |= force;
            if (_fitQueued) return;
            _fitQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                _fitQueued = false;
                bool f = _fitForce;
                _fitForce = false;
                Fit(f);
            }));
        }

        private void Fit(bool force)
        {
            if (_host == null || _hostManager == null) return;
            // diagramPanel 혼자 든 세로 묶음이면 그 묶음의 너비를 바꾼다(모듈 뷰는 왼쪽 묶음 = P&ID 하나)
            var item = _host;
            while (item.Parent is DevExpress.Xpf.Docking.LayoutGroup p && p.Orientation == Orientation.Vertical && p.Items.Count == 1) item = p;
            if (!(item.Parent is DevExpress.Xpf.Docking.LayoutGroup g) || g.Orientation != Orientation.Horizontal) return;
            var cur = item.ItemWidth;
            // 사용자가 칸 경계를 끌어 바꿨으면(넣은 값과 다르면) 창 크기가 바뀔 때까지 그대로 둔다
            if (!force && !double.IsNaN(_fitWidth) && !(cur.IsAbsolute && Math.Abs(cur.Value - _fitWidth) < 1)) _userSized = true;
            if (_userSized) return;
            double aspect = FitAspect(), h = _viewport.ActualHeight, total = _hostManager.ActualWidth;
            if (aspect <= 0 || h < 50 || total < 100) return;
            double want = h * aspect + Math.Max(0, ActualWidth - _viewport.ActualWidth);
            want = Math.Round(Math.Max(FitPidMin, Math.Min(Math.Max(FitPidMin, total - FitRightMin), want)));
            // 4 px 안쪽 차이는 두어 버튼 줄 줄바꿈 ↔ 높이 변화가 맴돌지 않게
            if (!(cur.IsAbsolute && Math.Abs(cur.Value - want) < 4)) item.ItemWidth = new GridLength(want);
            _fitWidth = item.ItemWidth.Value;
        }

        private double FitAspect()
        {
            var crop = _layout?.Crop ?? Rect.Empty;
            if (_layout == null)
            {
                // 그림이 아직 없는 레이아웃은 같은 모델의 다른 그림 비율로(칸이 모델마다 하나라 비율도 같음)
                var model = ModelName();
                if (model != null && Map.TryGetValue(model, out var layouts) && layouts.Count > 0) crop = layouts.Values.First().Crop;
            }
            return crop.IsEmpty || crop.Height <= 0 ? 0 : crop.Width / crop.Height;
        }

        // ───────── 확대 · 이동 ─────────
        private void ResetZoom()
        {
            _scale.ScaleX = _scale.ScaleY = 1;
            _shift.X = _shift.Y = 0;
        }

        private void OnWheel(object sender, MouseWheelEventArgs e)
        {
            if (_layout == null) return;
            var m = e.GetPosition(_viewport);
            double s = _scale.ScaleX;
            double ns = Math.Max(1, Math.Min(8, s * (e.Delta > 0 ? 1.2 : 1 / 1.2)));
            double f = ns / s;
            _shift.X = m.X - f * (m.X - _shift.X);
            _shift.Y = m.Y - f * (m.Y - _shift.Y);
            _scale.ScaleX = _scale.ScaleY = ns;
            if (ns <= 1.0001) ResetZoom();
            e.Handled = true;
        }

        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            _dragged = false;
            if (e.ClickCount == 2 && !(e.OriginalSource is Border b && b.Tag is string))
            {
                ResetZoom();
                e.Handled = true;
                return;
            }
            _pressed = _scale.ScaleX > 1.0001;
            _down = e.GetPosition(_viewport);
            _downShift = new Vector(_shift.X, _shift.Y);
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (!_pressed || (e.LeftButton != MouseButtonState.Pressed && e.RightButton != MouseButtonState.Pressed)) return;
            var p = e.GetPosition(_viewport);
            if (!_dragged && (p - _down).Length < 5) return;
            if (!_dragged)
            {
                _dragged = true;
                _viewport.CaptureMouse();
            }
            _shift.X = _downShift.X + (p.X - _down.X);
            _shift.Y = _downShift.Y + (p.Y - _down.Y);
        }

        private void OnUp(object sender, MouseButtonEventArgs e)
        {
            _pressed = false;
            if (_dragged)
            {
                _viewport.ReleaseMouseCapture();
                e.Handled = true;
            }
        }
    }
}
