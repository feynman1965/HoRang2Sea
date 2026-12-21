using DevExpress.Xpf.Core;
using DevExpress.Xpf.Core.Native;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace HoRang2Sea
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : ThemedWindow
    {
        public MainWindow()
        {
            InitializeComponent();
            Closing += MainWindow_Closing;

            // 처음 창은 16:9(XAML 1600×900 — 입력 화면 배치를 1920×1080 화면에 맞춤, 2026-10-13).
            // 작은 화면 · 높은 배율(예: 1920×1080 · 150%)에서는 비율을 지키며 작업 영역 안으로 줄인다(아래 상태줄이 화면 밖으로 나가지 않게, 2026-10-05)
            var wa = SystemParameters.WorkArea;
            double fit = Math.Min(1, Math.Min(wa.Width / Width, wa.Height / Height));
            Width *= fit;
            Height *= fit;
            MinWidth = Math.Min(800, wa.Width);
            MinHeight = Math.Min(560, wa.Height);
        }

        private void MainWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // 모델 탭이 열려 있으면 묻는다. 실행 중이거나 CSV 로 내보내지 않은 결과가 있으면 그것도 알린다
            // (12/21 해양대 · 공주대 의견서 — 이전에는 실행 중일 때만 물어, 계산이 끝난 결과나 고친 입력이 말없이 사라졌다)
            try
            {
                var mv = App.Container?.GetInstance<HoRang2Sea.ViewModels.MainViewModel>();
                var docs = mv?.Workspaces.OfType<HoRang2Sea.ViewModels.DocumentViewModel>().Where(d => d.IsModelDocument).ToList()
                           ?? new List<HoRang2Sea.ViewModels.DocumentViewModel>();
                if (docs.Count > 0)
                {
                    int running = docs.Count(d => d.IsSimulationActive);
                    int unexported = docs.Count(d => !d.IsSimulationActive && d.HasUnexportedResults);
                    var lines = new List<string>();
                    if (running > 0) lines.Add($"{running} simulation(s) still running.");
                    if (unexported > 0) lines.Add($"{unexported} tab(s) have results that were not exported to CSV.");
                    if (lines.Count == 0) lines.Add($"{docs.Count} model tab(s) open.");
                    if (MessageBox.Show(this, string.Join("\n", lines) + "\n\nExit anyway? Inputs not saved with Save Config and results not exported to CSV will be lost.",
                            "Exit", MessageBoxButton.YesNo, running + unexported > 0 ? MessageBoxImage.Warning : MessageBoxImage.Question,
                            MessageBoxResult.No) != MessageBoxResult.Yes)
                    {
                        e.Cancel = true;
                        return;
                    }
                }
            }
            catch { }

            try
            {
                Environment.Exit(0);
            }
            catch { }
        }
    }
}
