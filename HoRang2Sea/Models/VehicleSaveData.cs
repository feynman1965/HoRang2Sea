using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Xml.Serialization;

namespace HoRang2Sea.Models
{
    public class VehicleSaveData
    {
        public string VehicleType { get; set; }
        public int DesignLayout { get; set; }
        public int ControlLayout { get; set; }
        public string DriveModePath { get; set; }
        public string DatabaseXml { get; set; }

        /// <summary>History 목록 제목(레이아웃 · 프로파일). Run 할 때 모듈 VM 이 넣는다(2026-10-06).</summary>
        public string Summary { get; set; }
        /// <summary>그 실행이 어떻게 끝났는지(Done, Stopped at 120 s, NaN at …). 끝날 때 모듈 VM 이 History 항목에 적는다(12/21 공주대 의견서).</summary>
        public string RunResult { get; set; }
        /// <summary>Run 할 때 모델 기본값과 다른 입력(줄마다 '표 / 이름: 기본 → 값'). History 항목에 마우스를 올리면 보인다(12/21 공주대 의견서). 없으면 null.</summary>
        public string ChangedInputs { get; set; }

        /// <summary>지금 입력(current)과 모델 기본값(defaults = 같은 XML 을 새로 읽은 것)을 견주어 바꾼 입력 수와 목록(최대 40줄)을 돌려준다.
        /// 앱이 정하는 칸(readonly, 프로파일 자리, 레이아웃 · 모드 칸)은 뺀다 — 레이아웃과 모드는 History 제목에 따로 나온다(12/21).</summary>
        public static (int Count, string List) DiffInputs(DatabaseDefinition current, DatabaseDefinition defaults)
        {
            try
            {
                if (current?.Tables == null || defaults?.Tables == null) return (0, null);
                var def = new Dictionary<string, string>();
                foreach (var t in defaults.Tables)
                    if (t?.Columns != null)
                        foreach (var c in t.Columns)
                            if (c != null) def[t.Name + "\u0001" + c.Name] = c.Init;
                var lines = new List<string>();
                int n = 0;
                foreach (var t in current.Tables)
                {
                    if (t?.Columns == null) continue;
                    foreach (var c in t.Columns)
                    {
                        if (c == null || AppSetCell(c)) continue;
                        if (!def.TryGetValue(t.Name + "\u0001" + c.Name, out var d)) continue;
                        bool same = HoRang2Sea.Services.GridInput.TryParse(c.Init, out double a) && HoRang2Sea.Services.GridInput.TryParse(d, out double b)
                            ? Math.Abs(a - b) <= 1e-12 * Math.Max(1.0, Math.Abs(b))
                            : string.Equals((c.Init ?? "").Trim(), (d ?? "").Trim(), StringComparison.Ordinal);
                        if (same) continue;
                        n++;
                        string u = (c.Unit ?? "").Trim();   // 단위는 맨 끝에 [ ] 로(12/23, RunSnapshot.ChangedMap 이 다시 나눈다)
                        if (lines.Count < 40) lines.Add($"{t.Name} / {c.Name}: {HoRang2Sea.Services.GridInput.Show(d)} → {HoRang2Sea.Services.GridInput.Show(c.Init)}{(u.Length == 0 || u == "-" ? "" : $" [{u}]")}");
                    }
                }
                if (n > lines.Count) lines.Add($"… and {n - lines.Count} more");
                return (n, n == 0 ? null : string.Join("\n", lines));
            }
            catch { return (0, null); }
        }

        /// <summary>앱이 정하는 칸(readonly, 프로파일 자리, 레이아웃 · 모드 칸) — 바꾼 입력 세기와 기본값 복원에서 뺀다(12/21).</summary>
        private static bool AppSetCell(ColumnDefinition c)
        {
            if (c.ReadOnly) return true;
            string nm = (c.Name ?? "").Trim().ToLowerInvariant();
            return nm.Contains("profile") || nm.Contains("working_") || nm == "mode" || nm == "work mode" || nm == "design_layout" || nm == "control_layout";
        }

        /// <summary>바꿀 수 있는 입력을 모델 기본값(defaults = 같은 XML 을 새로 읽은 것)으로 되돌린다. 앱이 정하는 칸은 그대로. 되돌린 칸 수(12/21 공주대 의견서).</summary>
        public static int RestoreDefaults(DatabaseDefinition current, DatabaseDefinition defaults)
        {
            if (current?.Tables == null || defaults?.Tables == null) return 0;
            var def = new Dictionary<string, string>();
            foreach (var t in defaults.Tables)
                if (t?.Columns != null)
                    foreach (var c in t.Columns)
                        if (c != null) def[t.Name + "\u0001" + c.Name] = c.Init;
            int n = 0;
            foreach (var t in current.Tables)
            {
                if (t?.Columns == null) continue;
                foreach (var c in t.Columns)
                {
                    if (c == null || AppSetCell(c)) continue;
                    if (!def.TryGetValue(t.Name + "\u0001" + c.Name, out var d)) continue;
                    bool same = HoRang2Sea.Services.GridInput.TryParse(c.Init, out double a) && HoRang2Sea.Services.GridInput.TryParse(d, out double b)
                        ? Math.Abs(a - b) <= 1e-12 * Math.Max(1.0, Math.Abs(b))
                        : string.Equals((c.Init ?? "").Trim(), (d ?? "").Trim(), StringComparison.Ordinal);
                    if (same) continue;
                    c.Init = d;
                    n++;
                }
            }
            return n;
        }

        /// <summary>History 목록 한 줄의 제목(Summary [RunResult])과 마우스 설명(끝난 상태 + 바꾼 입력)을 파일 한 번 읽어 돌려준다.
        /// 12/21 이전 항목(ChangedInputs 칸이 없음)은 설명에 바꾼 입력 줄을 넣지 않는다. 못 읽으면 (null, null).</summary>
        public static (string Title, string Details) ReadHistoryInfo(string filePath)
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(filePath, System.Text.Encoding.UTF8));
                var root = doc.RootElement;
                string Str(string k) => root.TryGetProperty(k, out var p) && p.ValueKind == System.Text.Json.JsonValueKind.String ? p.GetString() : null;
                string s = Str("Summary"), r = Str("RunResult"), ch = Str("ChangedInputs");
                string title = string.IsNullOrWhiteSpace(s) ? null : (string.IsNullOrWhiteSpace(r) ? s : $"{s}   [{r}]");
                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(r)) parts.Add("Result: " + r);
                if (root.TryGetProperty("ChangedInputs", out _))
                    parts.Add(string.IsNullOrWhiteSpace(ch) ? "No inputs changed from the model defaults." : "Inputs changed from the model defaults:\n" + ch);
                return (title, parts.Count == 0 ? null : string.Join("\n\n", parts));
            }
            catch { return (null, null); }
        }

        /// <summary>저장 파일에서 Summary 만 읽는다(History 목록 제목용). 없거나 읽지 못하면 null.</summary>
        public static string ReadSummary(string filePath)
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(filePath, System.Text.Encoding.UTF8));
                string s = doc.RootElement.TryGetProperty("Summary", out var sp) && sp.ValueKind == System.Text.Json.JsonValueKind.String ? sp.GetString() : null;
                string r = doc.RootElement.TryGetProperty("RunResult", out var rp) && rp.ValueKind == System.Text.Json.JsonValueKind.String ? rp.GetString() : null;
                if (string.IsNullOrWhiteSpace(s)) return null;
                return string.IsNullOrWhiteSpace(r) ? s : $"{s}   [{r}]";   // 12/21: 실행 결과도 목록에
            }
            catch { return null; }
        }

        public void Save(string filePath)
        {
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            HoRang2Sea.Services.FileRetry.WriteAllText(filePath, json, System.Text.Encoding.UTF8);   // 막히면 짧게 기다렸다 다시(합 약 20초)
        }

        public static VehicleSaveData Load(string filePath)
        {
            var json = File.ReadAllText(filePath, System.Text.Encoding.UTF8);
            return JsonSerializer.Deserialize<VehicleSaveData>(json);
        }

        public static string SerializeDatabase(DatabaseDefinition db)
        {
            if (db == null) return null;
            using (var sw = new StringWriter())
            {
                var serializer = new XmlSerializer(typeof(DatabaseDefinition));
                serializer.Serialize(sw, db);
                return sw.ToString();
            }
        }

        public static DatabaseDefinition DeserializeDatabase(string xml)
        {
            if (string.IsNullOrEmpty(xml)) return null;
            using (var sr = new StringReader(xml))
            {
                var serializer = new XmlSerializer(typeof(DatabaseDefinition));
                return (DatabaseDefinition)serializer.Deserialize(sr);
            }
        }

        // --- Path management ---
        private static readonly Dictionary<string, string> _lastUsedPaths = new();

        public static string GetDefaultDir(string vehicleType)
        {
            // If user previously used a custom path, return that
            if (_lastUsedPaths.TryGetValue(vehicleType, out var last) && Directory.Exists(last))
                return last;

            // Otherwise, create/return default: %LOCALAPPDATA%/HoRang2/Configs/VehicleType
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HoRang2", "Configs", vehicleType);
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            return dir;
        }

        public static void RememberDir(string vehicleType, string filePath)
        {
            _lastUsedPaths[vehicleType] = Path.GetDirectoryName(filePath);
        }

        // --- History (자동 저장: Run 시 현재 입력 스냅샷, 최근 N개 유지) ---
        public const int MaxHistory = 20;

        // %LOCALAPPDATA%/HoRang2/Configs/{type}/_history
        public static string GetHistoryDir(string vehicleType)
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HoRang2", "Configs", vehicleType, "_history");
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            return dir;
        }

        private static string[] HistoryFilesNewestFirst(string dir)
        {
            var files = Directory.GetFiles(dir, "*.hr2v");
            Array.Sort(files, (a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
            return files;
        }

        // 현재 스냅샷을 history에 기록. 직전 항목과 입력이 같으면 새로 만들지 않고 그 파일을 돌려준다(실행 결과는 끝날 때 그 파일에 다시 적는다).
        // MaxHistory 초과분은 오래된 것부터 삭제. 기록한 파일 경로를 돌려준다(못 쓰면 null, 12/21).
        public string SaveToHistory(string vehicleType)
        {
            try
            {
                var dir = GetHistoryDir(vehicleType);
                RunResult = null;
                var opts = new JsonSerializerOptions { WriteIndented = true };
                var json = JsonSerializer.Serialize(this, opts);
                var existing = HistoryFilesNewestFirst(dir);
                if (existing.Length > 0)
                {
                    try
                    {
                        var prev = Load(existing[0]);
                        prev.RunResult = null;   // 실행 결과만 다르면 같은 항목
                        if (JsonSerializer.Serialize(prev, opts) == json) return existing[0];
                    }
                    catch { }
                }
                var name = "Run_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".hr2v";
                var path = Path.Combine(dir, name);
                HoRang2Sea.Services.FileRetry.Run(() => File.WriteAllText(path, json, System.Text.Encoding.UTF8), 3000);   // 자동 기록이라 3초까지만

                var all = HistoryFilesNewestFirst(dir);
                for (int i = MaxHistory; i < all.Length; i++)
                {
                    try { File.Delete(all[i]); } catch { }
                }
                return path;
            }
            catch { return null; }
        }

        /// <summary>History 항목에 실행 결과를 적는다(실행이 끝났을 때 모듈 VM 이 부른다). 파일이 없어졌거나 못 쓰면 그냥 둔다(12/21).</summary>
        public static void WriteRunResult(string historyFile, string result)
        {
            try
            {
                if (string.IsNullOrEmpty(historyFile) || !File.Exists(historyFile)) return;
                var d = Load(historyFile);
                d.RunResult = result;
                var json = JsonSerializer.Serialize(d, new JsonSerializerOptions { WriteIndented = true });
                HoRang2Sea.Services.FileRetry.Run(() => File.WriteAllText(historyFile, json, System.Text.Encoding.UTF8), 3000);
            }
            catch { }
        }
    }
}
