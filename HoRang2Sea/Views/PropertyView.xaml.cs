using DevExpress.Xpf.Grid;
using DevExpress.XtraGrid;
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
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace HoRang2Sea.Views
{
    /// <summary>
    /// PropertyView.xaml에 대한 상호 작용 논리
    /// </summary>
    public partial class PropertyView : UserControl
    {
        public PropertyView()
        {
            InitializeComponent();
            // 입력 표는 한 줄에 한 항목(이전에는 이름으로 묶어 항목마다 두 줄이었다, 12/21 디에스필터 · 지엠비 의견서)
            // 다른 부품을 골라 그림이 바뀌면 처음 크기로
            try
            {
                System.ComponentModel.DependencyPropertyDescriptor
                    .FromName("Source", detailImage.GetType(), detailImage.GetType())
                    ?.AddValueChanged(detailImage, (s, e) => ResetZoom());
            }
            catch { }
        }

        // 프로파일 자리처럼 앱이 정하는 칸(XML readonly="true")은 고칠 수 없게 한다(2026-10-06 — 고쳐도 첫 step 전에 프로파일이 덮어썼다).
        private void TableView_ShowingEditor(object sender, DevExpress.Xpf.Grid.ShowingEditorEventArgs e)
        {
            if (e.Row is HoRang2Sea.Models.ColumnDefinition cd && cd.ReadOnly) e.Cancel = true;
        }

        // Value, Min, Max 에 보이는 글만 12자리로(298.14999999999998 → 298.15, 3.0000000000000001E-3 → 0.003, 12/21).
        // 엑셀에서 온 XML 값이 17자리로 적혀 있어 칸에서 잘려 보였다. 칸의 값(계산, 저장, 비교)은 그대로.
        private void gridControl_CustomColumnDisplayText(object sender, DevExpress.Xpf.Grid.CustomColumnDisplayTextEventArgs e)
        {
            var f = e.Column?.FieldName;
            if ((f == "Init" || f == "Min" || f == "Max") && e.Value is string s)
                e.DisplayText = HoRang2Sea.Services.GridInput.Show(s);
        }

        // 입력 표에서 값을 고치면 모델 탭에 알린다 — 실행 뒤면 '다시 실행' 표시(12/21 공주대 의견서)
        private void TableView_CellValueChanged(object sender, DevExpress.Xpf.Grid.CellValueChangedEventArgs e)
        {
            try { (DataContext as HoRang2Sea.ViewModels.DocumentViewModel)?.OnInputEdited(); } catch { }
        }

        // ---- 부품 상세 그림: 휠 = 커서 자리 확대 · 축소(1 ~ 8배), 끌기(왼쪽 · 오른쪽 · 가운데 단추) = 이동, 두 번 누르기 = 처음 크기 ----
        // P&ID 그림 · 프로파일 그래프 · 결과 그래프와 같은 규칙: 휠 확대, 오른쪽 끌기 이동, 두 번 누르기 맞춤(12/21 디에스필터 의견서)
        private const double MinZoom = 1.0, MaxZoom = 8.0;
        private Point startPoint;
        private bool isDragging;

        private void ResetZoom()
        {
            scaleTransform.ScaleX = 1;
            scaleTransform.ScaleY = 1;
            translateTransform.X = 0;
            translateTransform.Y = 0;
        }

        private void Image_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            double s0 = scaleTransform.ScaleX;
            double s1 = Math.Max(MinZoom, Math.Min(MaxZoom, e.Delta > 0 ? s0 * 1.2 : s0 / 1.2));
            if (s1 <= MinZoom + 1e-9) { ResetZoom(); e.Handled = true; return; }
            // 커서 아래 점이 화면에서 제자리에 있도록 옮긴다(화면 위치 = 배율 × 그림 좌표 + 이동)
            var p = e.GetPosition(detailImage);
            translateTransform.X += (s0 - s1) * p.X;
            translateTransform.Y += (s0 - s1) * p.Y;
            scaleTransform.ScaleX = s1;
            scaleTransform.ScaleY = s1;
            e.Handled = true;
        }

        private void Image_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2) { ResetZoom(); e.Handled = true; return; }
            if (e.ChangedButton == MouseButton.Middle || e.ChangedButton == MouseButton.Right
                || (e.ChangedButton == MouseButton.Left && scaleTransform.ScaleX > MinZoom + 1e-9))
            {
                startPoint = e.GetPosition(detailHost);
                isDragging = true;
                detailHost.CaptureMouse();
                e.Handled = true;
            }
        }

        private void Image_MouseMove(object sender, MouseEventArgs e)
        {
            if (!isDragging) return;
            var cur = e.GetPosition(detailHost);
            translateTransform.X += cur.X - startPoint.X;
            translateTransform.Y += cur.Y - startPoint.Y;
            startPoint = cur;
        }

        private void Image_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!isDragging) return;
            isDragging = false;
            detailHost.ReleaseMouseCapture();
        }
    }
}
