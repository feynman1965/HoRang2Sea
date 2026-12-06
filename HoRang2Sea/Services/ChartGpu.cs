// 그래프를 GPU(SciChart VisualXccelerator, DirectX 11)로 그릴지 정한다 (v2.17, 2026-12-07).
// 원격 데스크톱 연결이 끊긴 세션에서 GPU 그래프를 만들면 SciChart 네이티브 초기화(TwisterInitEngine)가
// 접근 위반(0xC0000005)으로 앱을 끝낸다(2026-12-02 시험에서 확인, .NET 예외로 잡히지 않음).
// 그때만 소프트웨어 그리기로 만든다. 연결된 세션(로컬, 원격 모두)은 지금처럼 GPU.
// HR2_SOFT_CHART=1 이면 늘 소프트웨어(문제 진단용).
using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using SciChart.Charting;

namespace HoRang2Sea.Services
{
    public static class ChartGpu
    {
        /// <summary>결과 그래프(XAML)가 만들어질 때마다 읽는다({x:Static}).</summary>
        public static bool Enabled
        {
            get
            {
                if (Environment.GetEnvironmentVariable("HR2_SOFT_CHART") == "1") return false;
                return !SessionDisconnected();
            }
        }

        /// <summary>앱 시작 때 한 번: 코드로 만드는 그래프의 기본값을 맞추고, 세션 연결이 바뀔 때마다 다시 맞춘다.</summary>
        public static void Init()
        {
            Apply();
            try { SystemEvents.SessionSwitch += (s, e) => Apply(); } catch { }
        }

        static void Apply()
        {
            try { VisualXcceleratorEngine.IsEnabledByDefault = Enabled; } catch { }
        }

        const int WTSConnectState = 8, WTSDisconnected = 4, CurrentSession = -1;

        [DllImport("wtsapi32.dll", SetLastError = true)]
        static extern bool WTSQuerySessionInformationW(IntPtr hServer, int sessionId, int infoClass, out IntPtr buffer, out int bytes);

        [DllImport("wtsapi32.dll")]
        static extern void WTSFreeMemory(IntPtr memory);

        /// <summary>이 프로세스의 세션이 연결 끊김 상태인지(원격 데스크톱 창을 닫았지만 로그오프하지 않은 상태).</summary>
        public static bool SessionDisconnected()
        {
            try
            {
                if (!WTSQuerySessionInformationW(IntPtr.Zero, CurrentSession, WTSConnectState, out IntPtr buf, out int n) || buf == IntPtr.Zero)
                    return false;
                try { return n >= 4 && Marshal.ReadInt32(buf) == WTSDisconnected; }
                finally { WTSFreeMemory(buf); }
            }
            catch { return false; }
        }
    }
}
