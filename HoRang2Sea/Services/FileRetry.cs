using System;
using System.IO;
using System.Text;
using System.Threading;

namespace HoRang2Sea.Services
{
    /// <summary>
    /// 파일 쓰기와 지우기가 막히면 잠깐 기다렸다 다시 한다(2026-12-15).
    /// 보안 프로그램, 백신, DRM 이 방금 닫힌 파일을 잡고 있거나 다른 프로그램이 파일을 열고 있으면 Windows 가
    /// 쓰기를 거부한다(접근 거부, 다른 프로세스가 사용 중). 대개 몇 초 안에 놓는다.
    /// 임시 파일에 쓰고 이름을 바꾸는 방식은 이럴 때 더 잘 막혀서 쓰지 않고 바로 덮어쓴다.
    /// 기다림은 0.2초에서 8초까지 늘려 다 합쳐 약 20초. 디스크가 찼거나 파일, 폴더가 없으면 기다려도 소용없어 바로 올린다.
    /// </summary>
    public static class FileRetry
    {
        private static readonly int[] WaitsMs = { 200, 500, 1000, 2000, 3000, 5000, 8000 };

        /// <summary>action 을 부르고, 막히면 기다렸다 다시 부른다. 끝까지 막히면 마지막 예외를 그대로 올린다.</summary>
        public static void Run(Action action) => Run(action, int.MaxValue);

        /// <summary>자동 기록처럼 오래 기다리면 안 되는 곳: 기다림을 다 합쳐 maxWaitMs 까지만.</summary>
        public static void Run(Action action, int maxWaitMs)
        {
            int waited = 0;
            foreach (int w in WaitsMs)
            {
                try { action(); return; }
                catch (Exception ex) when (IsTransient(ex) && waited < maxWaitMs)
                {
                    int s = Math.Min(w, maxWaitMs - waited);
                    Thread.Sleep(s);
                    waited += s;
                }
            }
            action();
        }

        public static void WriteAllText(string path, string text, Encoding encoding) =>
            Run(() => File.WriteAllText(path, text, encoding));

        /// <summary>지우기. 없는 파일이면 아무것도 안 한다.</summary>
        public static void Delete(string path) =>
            Run(() => { if (File.Exists(path)) File.Delete(path); });

        /// <summary>기다리면 풀릴 수 있는 실패인가. 접근 거부(5), 사용 중(32), 잠금(33) 등은 예, 디스크 참과 경로 없음은 아니오.</summary>
        public static bool IsTransient(Exception ex)
        {
            if (ex is FileNotFoundException || ex is DirectoryNotFoundException ||
                ex is DriveNotFoundException || ex is PathTooLongException)
                return false;
            if (ex is UnauthorizedAccessException) return true;
            if (ex is IOException)
            {
                int code = ex.HResult & 0xFFFF;
                return code != 112 && code != 39;   // ERROR_DISK_FULL, ERROR_HANDLE_DISK_FULL
            }
            return false;
        }
    }
}
