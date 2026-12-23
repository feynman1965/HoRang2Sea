using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace HoRang2Sea.Models
{
    /// <summary>Run 한 번의 결과(겹쳐 보기 창, v2.20 2026-12-22). 앱 안의 Run 이면 Rows 는 그 Run 의 기록 목록 그 자체다 —
    /// 다음 Run 은 새 목록에 쓰므로 지난 Run 의 목록은 더 바뀌지 않는다(복사 없음). 지금 도는 Run 이면 Lock 으로 잠그고 읽는다.
    /// CSV 에서 읽은 Run 은 읽은 행을 담는다.</summary>
    public sealed class RunSnapshot
    {
        /// <summary>모델 이름(탭 이름) 또는 CSV 파일 이름.</summary>
        public string Source = "";
        /// <summary>모델 클래스 이름(예: SonataModel). 같은 모델끼리만 기본값이 같다. CSV 면 "".</summary>
        public string Model = "";
        /// <summary>탭 안에서 몇 번째 Run 인지(1부터). CSV 면 0.</summary>
        public int RunNo;
        /// <summary>레이아웃 · 프로파일(그래프 제목과 같음).</summary>
        public string Title = "";
        /// <summary>Run 을 시작한 시각. _info.txt 가 없는 CSV 는 모르므로 비어 있다(default).</summary>
        public DateTime StartedAt;
        /// <summary>행 하나의 간격(step, 1 step = 0.001 s).</summary>
        public int Interval = 100;
        /// <summary>열 이름. [0] = "Step".</summary>
        public string[] Headers = Array.Empty<string>();
        /// <summary>열 이름 → 단위.</summary>
        public Dictionary<string, string> Units = new();
        /// <summary>모델 기본값과 다른 입력 수(모르면 -1)와 목록("표 / 입력: 기본값 → 값" 줄들).</summary>
        public int ChangedCount = -1;
        public string ChangedInputs;
        /// <summary>CSV 에서 읽었으면 그 파일 경로.</summary>
        public string FilePath;
        /// <summary>NaN/Inf 로 멈춘 step(없으면 -1).</summary>
        public int NaNStep = -1;

        internal List<double[]> Rows = new();
        internal object Lock;

        public bool FromFile => FilePath != null;

        public int RowCount { get { lock (Lock ?? Rows) return Rows.Count; } }

        /// <summary>마지막 행의 시각(s).</summary>
        public double EndTime
        {
            get { lock (Lock ?? Rows) return Rows.Count > 0 ? Rows[Rows.Count - 1][0] * 0.001 : 0; }
        }

        public int Column(string name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            for (int i = 1; i < Headers.Length; i++) if (Headers[i] == name) return i;
            return -1;
        }

        public string Unit(string name) => Units != null && Units.TryGetValue(name ?? "", out var u) && !string.IsNullOrWhiteSpace(u) ? u.Trim() : "";

        /// <summary>열 하나를 (시각 s, 값) 배열로 읽는다. 지금 도는 Run 이면 그때까지의 행.</summary>
        public void Read(int col, out double[] t, out double[] y)
        {
            lock (Lock ?? Rows)
            {
                int n = Rows.Count;
                t = new double[n]; y = new double[n];
                for (int i = 0; i < n; i++)
                {
                    var r = Rows[i];
                    t[i] = r[0] * 0.001;
                    y[i] = col > 0 && col < r.Length ? r[col] : double.NaN;
                }
            }
        }

        /// <summary>바꾼 입력 목록을 "표 / 입력" → 기본값, 값, 단위 로(두 Run 의 입력 차이를 보일 때). 목록에 없는 입력은 기본값.</summary>
        public Dictionary<string, (string Default, string Value, string Unit)> ChangedMap()
        {
            var map = new Dictionary<string, (string, string, string)>();
            if (string.IsNullOrEmpty(ChangedInputs)) return map;
            foreach (var line in ChangedInputs.Split('\n'))
            {
                int c = line.LastIndexOf(": ", StringComparison.Ordinal);
                int a = c < 0 ? -1 : line.IndexOf(" → ", c, StringComparison.Ordinal);
                if (c <= 0 || a < 0) continue;
                string value = line.Substring(a + 3).Trim(), unit = "";
                int u = value.EndsWith("]", StringComparison.Ordinal) ? value.LastIndexOf(" [", StringComparison.Ordinal) : -1;   // "0.1 → 0.2 [kg/s]"
                if (u > 0) { unit = value.Substring(u + 2, value.Length - u - 3); value = value.Substring(0, u).TrimEnd(); }
                map[line.Substring(0, c).Trim()] = (line.Substring(c + 2, a - c - 2).Trim(), value, unit);
            }
            return map;
        }

        /// <summary>앱이 내보낸 CSV(Step, Time_s, 변수…)를 읽는다. 옆에 이름_info.txt 가 있으면 제목 · 시각 · 간격 · 단위를 거기서 읽는다.
        /// 첫 열이 Step 이 아니면 첫 열을 시각(s)으로 본다. 못 읽으면 예외(메시지를 그대로 보여 준다).</summary>
        public static RunSnapshot FromCsv(string path)
        {
            var inv = CultureInfo.InvariantCulture;
            var run = new RunSnapshot { Source = Path.GetFileName(path), FilePath = path, Title = Path.GetFileNameWithoutExtension(path) };
            using var sr = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8, true);
            string head = sr.ReadLine() ?? throw new InvalidDataException("The file is empty.");
            char sep = head.Contains(',') ? ',' : head.Contains('\t') ? '\t' : head.Contains(';') ? ';' : ',';
            var cols = head.Split(sep).Select(s => s.Trim().Trim('"')).ToArray();
            if (cols.Length < 2) throw new InvalidDataException("The first line should be column names, for example: Step,Time_s,Vehicle speed");
            bool hasStep = cols[0].Equals("Step", StringComparison.OrdinalIgnoreCase);
            int skip = hasStep && cols.Length > 1 && cols[1].StartsWith("Time", StringComparison.OrdinalIgnoreCase) ? 1 : 0;   // Time_s 는 Step 에서 다시 센다
            var headers = new List<string> { "Step" };
            var take = new List<int>();
            for (int i = 1 + skip; i < cols.Length; i++) { headers.Add(cols[i]); take.Add(i); }
            run.Headers = headers.ToArray();
            string line;
            int bad = 0;
            while ((line = sr.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                if (sep == ';') line = line.Replace(',', '.');   // 칸을 ; 로 나누고 소수점이 쉼표인 CSV
                var f = line.Split(sep);
                if (f.Length < 2 || !double.TryParse(f[0], NumberStyles.Float, inv, out double x)) { if (++bad > 20) break; continue; }
                var row = new double[headers.Count];
                row[0] = hasStep ? x : Math.Round(x * 1000.0);
                for (int j = 0; j < take.Count; j++)
                    row[j + 1] = take[j] < f.Length && double.TryParse(f[take[j]], NumberStyles.Float, inv, out double v) && double.IsFinite(v) ? v : double.NaN;   // 멈춘 Run 의 Infinity 는 빈 값으로
                run.Rows.Add(row);
            }
            if (run.Rows.Count == 0) throw new InvalidDataException("No numeric rows were found.");
            if (run.Rows.Count > 1) run.Interval = Math.Max(1, (int)Math.Round(run.Rows[1][0] - run.Rows[0][0]));
            ReadInfo(run, Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + "_info.txt"));
            return run;
        }

        static void ReadInfo(RunSnapshot run, string infoPath)
        {
            try
            {
                if (!File.Exists(infoPath)) return;
                bool units = false;
                foreach (var raw in File.ReadAllLines(infoPath, Encoding.UTF8))
                {
                    var line = raw.TrimEnd('\r');
                    if (line.StartsWith("# column", StringComparison.Ordinal)) { units = true; continue; }
                    if (line.StartsWith("# ----", StringComparison.Ordinal)) break;   // 뒤는 입력 기록
                    int tab = line.IndexOf('\t');
                    if (tab <= 0) { if (units && line.Length == 0) units = false; continue; }
                    string k = line.Substring(0, tab), v = line.Substring(tab + 1);
                    if (units) { if (k != "Step" && k != "Time_s" && v != "-") run.Units[k] = v; continue; }
                    if (k == "run (layout and profile)" && v.Length > 0) run.Title = v;
                    else if (k == "run started" && DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) run.StartedAt = t;
                }
            }
            catch { }
        }
    }
}
