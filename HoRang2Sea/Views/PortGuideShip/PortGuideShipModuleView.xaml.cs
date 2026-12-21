using DevExpress.Data.Filtering;
using DevExpress.Data.Filtering.Helpers;
using DevExpress.Diagram.Core;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Diagram;
using DevExpress.Xpf.Diagram.Themes;
using HoRang2Sea.Models;
using HoRang2Sea.ViewModels;
using System.Windows.Media;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using ColumnDefinition = HoRang2Sea.Models.ColumnDefinition;


using DevExpress.Xpf.Docking;
using SciChart.Data.Model;
using SciChart.Charting.ChartModifiers;
using SciChart.Charting.Visuals.Axes;
using SciChart.Charting.Visuals.RenderableSeries;
using SciChart.Charting.Visuals;
using SciChart.Charting3D.Primitives;
using SciChart.Charting.Model.DataSeries;
using SciChart.Charting.Visuals.Annotations;
using HoRang2Sea.Models;


namespace HoRang2Sea.Views
{
    /// <summary>
    /// PortGuideShipModuleView.xaml에 대한 상호 작용 논리
    /// </summary>
    public partial class PortGuideShipModuleView : UserControl
    {
        private NumericAxis _profileXAxis;
        private NumericAxis _profileYAxis;
        TableRelationEvaluationOperator evaluationOperator;
        public PortGuideShipModuleView()
        {
            evaluationOperator = new TableRelationEvaluationOperator();
            CriteriaOperator.RegisterCustomFunction(evaluationOperator);
            InitializeComponent();
            this.DataContextChanged += PortGuideShipModuleView_DataContextChanged;
        }

        // 레이아웃 변경 시 상태바 색 알약을 잠깐 강조(pulse) — "티 나는 전환" (#13)
        private System.ComponentModel.INotifyPropertyChanged _layoutVm;
        private void PortGuideShipModuleView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_layoutVm != null) _layoutVm.PropertyChanged -= LayoutVm_PropertyChanged;
            _layoutVm = DataContext as System.ComponentModel.INotifyPropertyChanged;
            if (_layoutVm != null) _layoutVm.PropertyChanged += LayoutVm_PropertyChanged;
        }
        private void LayoutVm_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "CurrentLayoutName") PulseLayoutPill();
        }
        private void PulseLayoutPill()
        {
            if (LayoutPill == null || !(LayoutPill.RenderTransform is System.Windows.Media.ScaleTransform st)) return;
            var anim = new System.Windows.Media.Animation.DoubleAnimation
            {
                From = 1.0,
                To = 1.18,
                Duration = TimeSpan.FromMilliseconds(160),
                AutoReverse = true,
                EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
            };
            st.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, anim);
            st.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, anim);
        }
        private void VelocityProfilePanel_Loaded(object sender, RoutedEventArgs e)
        {
            var panel = sender as DocumentPanel;
            if (panel != null)
            {
                // SciChartSurface 생성 및 설정
                var sciChartSurface = new SciChartSurface();
                SciChartSurface.SetRuntimeLicenseKey("AcrmWhcNT5lkRmD8o7x6Jw6hJZmQeRZZotGeSqetKfJ4rgmsMa+hTlfyNvSdSUb4tTdY0Ciq0QzfQkGNh5T4RqdJLddbI8m2fTL+CAJheiTf4Ne0s0YrGwQVocGUtRU1h2pXA4IUygx3fH4ZLPuwHrsHPtImEmt7KIg0dgeE+2lUi7OxCZLkAO/oRWM0m2Vxkd76SLWft/t7EW0diJzq7E0EZLW7Cqfufsy1/okz+mbKHy0DkD5AALbL2xkj0gxfxjRd1BLTCzTkvDvApsLZiH1ZJXkQpJI45S5M5sDnnjK6XMHfewLXUXeqe5bmmbF+VO+ZPmfuNNqJY9NibjPJTzDHl1kBxXeA69Pip7bm3K+X+4EutixKWCM+feZy+xIkjP2S0cyWIa32nEn21OTTN+hbNiUeQmT3sHxK6gtZGOk9oSsvNYZtT+jp3hWtn4/WtHp29FibfY3t6Lf89n8JQaJIw6gjm6Dzf17rXMY3lEOfFXIQACI50lqkgeQhV+M22bwh8j5MoZ6e9l/qQqTJLh8/0xyuIJSt8TdOtUCeA3sQyfaQ/ez3qkPTOGVvHmgUsePvSX15QqdBbJX5RBj1nMhcmiiyBwzP7PffbQuqXlIv9oXHQF4t/6kfkEUkT5PY8IJiYF812d3YgCtTgBw0UMgBeoKPJRyybPQNB7X/SUWuRkZ+8Q==");
                sciChartSurface.Background = Brushes.White;
                // 축 설정
                var xAxis = new NumericAxis
                {
                    AxisTitle = "Time (seconds)", // AxisTitle은 단순 문자열 설정
                    FontSize = 14.0, // 폰트 크기 직접 설정
                    Foreground = Brushes.Black, // 전경색 설정
                    TextFormatting = "0.0",
                    DrawMajorGridLines = true,
                    DrawMinorGridLines = false
                };

                var yAxis = new NumericAxis
                {
                    AxisTitle = "Speed ratio (-)",
                    FontSize = 14.0, // 폰트 크기 직접 설정
                    Foreground = Brushes.Black, // 전경색 설정
                    TextFormatting = "0.0",
                    DrawMajorGridLines = true,
                    DrawMinorGridLines = false,
                    VisibleRange = new DoubleRange(0, 150)
                };

                sciChartSurface.XAxis = xAxis;
                sciChartSurface.YAxis = yAxis;



                // 그래프 제목 추가
                var titleAnnotation = new TextAnnotation
                {
                    Text = "Speed Profile", // 그래프 제목
                    FontSize = 13,
                    Foreground = Brushes.Black,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Center,
                    VerticalAnchorPoint = VerticalAnchorPoint.Top,
                    X1 = 0.5, // 화면의 중앙으로 설정
                    Y1 = 0, // 그래프 상단에 위치시킴
                    CoordinateMode = AnnotationCoordinateMode.Relative
                };

                sciChartSurface.Annotations.Add(titleAnnotation);


                // Renderable Series 생성
                var lineSeries = new FastLineRenderableSeries
                {
                    StrokeThickness = 2,
                    Stroke = Colors.Blue
                };

                // ViewModel에서 데이터 시리즈 가져오기
                _profileXAxis = xAxis;
                _profileYAxis = yAxis;

                var viewModel = this.DataContext as PortGuideShipModuleViewModel;
                if (viewModel != null)
                {
                    lineSeries.DataSeries = viewModel.VelocityLineDataSeries;
                    RefreshProfileAxes(viewModel.VelocityLineDataSeries);

                    // ViewModel 이벤트 구독 - 데이터 변경 시 axes 자동 갱신
                    viewModel.ChartRefreshRequested = () =>
                    {
                        Dispatcher.BeginInvoke(new Action(() => RefreshProfileAxes(viewModel.VelocityLineDataSeries)));
                    };
                }

                // Renderable Series 추가
                sciChartSurface.RenderableSeries.Add(lineSeries);

                // 차트 모디파이어 추가 (선택 사항)
                var modifiers = new ModifierGroup();
                // 결과 그래프와 같은 마우스: 끌기 = 확대 상자, 오른쪽 끌기 = 이동, 휠 = 확대, 두 번 누르기 = 맞춤(12/21 해양대 · 디에스필터 의견서 —
                // 이전에는 끌기 = 이동뿐이라 프로파일을 확대해 볼 수 없었다)
                modifiers.ChildModifiers.Add(new RubberBandXyZoomModifier { ExecuteOn = ExecuteOn.MouseLeftButton });
                modifiers.ChildModifiers.Add(new ZoomPanModifier { ExecuteOn = ExecuteOn.MouseRightButton, ClipModeX = SciChart.Charting.ClipMode.None });
                modifiers.ChildModifiers.Add(new MouseWheelZoomModifier());
                modifiers.ChildModifiers.Add(new ZoomExtentsModifier { ExecuteOn = ExecuteOn.MouseDoubleClick });
                modifiers.ChildModifiers.Add(new RolloverModifier());
                sciChartSurface.ChartModifier = modifiers;
                var __hint = new TextAnnotation
                {
                    Text = "Drag: zoom box  ·  Right-drag: pan  ·  Wheel: zoom  ·  Double-click: fit",
                    CoordinateMode = AnnotationCoordinateMode.Relative, X1 = 1.0, Y1 = 0.0,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Right, VerticalAnchorPoint = VerticalAnchorPoint.Top,
                    FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(0x90, 0xA4, 0xAE)), Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0), IsEditable = false, IsHitTestVisible = false, Margin = new Thickness(0, 2, 6, 0), IsHidden = true,
                };
                sciChartSurface.Annotations.Add(__hint);
                // 안내 글은 마우스를 그래프에 올렸을 때만(늘 띄우면 작은 그래프에서 선과 겹친다, 12/21)
                sciChartSurface.MouseEnter += (__s, __e) => __hint.IsHidden = false;
                sciChartSurface.MouseLeave += (__s, __e) => __hint.IsHidden = true;

                // panel의 Content로 SciChartSurface 설정
                panel.Content = sciChartSurface;
            }
        }

        private void RefreshProfileAxes(SciChart.Charting.Model.DataSeries.IDataSeries series)
        {
            if (_profileXAxis == null || _profileYAxis == null || series == null) return;
            int len = series.Count;
            if (len > 0) _profileXAxis.VisibleRange = new DoubleRange(0, len * 0.001);
            double dataMax = 0;
            if (series is SciChart.Charting.Model.DataSeries.XyDataSeries<double, double> xy)
            {
                foreach (var v in xy.YValues)
                    if (v > dataMax) dataMax = v;
            }
            if (dataMax > 0) _profileYAxis.VisibleRange = new DoubleRange(0, dataMax * 1.3);
        }

    }
}