using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading;

namespace HoRang2Sea.Models
{
    /// <summary>
    /// 앱 전역 설정. %LOCALAPPDATA%/HoRang2/settings.json 에 보관한다.
    /// (모델별 입력값은 VehicleSaveData 쪽 .hr2v 를 쓰고, 여기는 프로그램 동작 설정만 담는다.)
    /// 세 앱(Ground, Air, Sea)이 같은 파일을 쓴다. 저장할 때는 파일에 있는 다른 앱의 값을 그대로 두고 이 앱 값만 바꾼다.
    /// </summary>
    public class AppSettings
    {
        /// <summary>결과 기록 간격(시뮬 step). DLL step = 1 ms 이므로 100 = 0.1초. 세 앱 공통.</summary>
        public int RecordStepInterval { get; set; } = 100;

        /// <summary>프로파일 고르기 창이 처음 여는 폴더(이 앱 것만). 비어 있으면 앱과 함께 설치된 DefaultProfiles. (2026-12-02)</summary>
        [JsonPropertyName("ProfileFolderSea")]
        public string ProfileFolder { get; set; } = "";

        private static readonly object _lock = new();
        private static AppSettings _current;

        public static AppSettings Current
        {
            get
            {
                lock (_lock)
                {
                    if (_current == null) _current = Load();
                    return _current;
                }
            }
        }

        private static string FilePath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                         "HoRang2", "settings.json");

        public static AppSettings Load()
        {
            try
            {
                var p = FilePath;
                if (File.Exists(p))
                {
                    var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(p));
                    if (s != null)
                    {
                        s.Normalize();
                        GenericPortDllModel.RecordStepInterval = s.RecordStepInterval;
                        return s;
                    }
                }
            }
            catch { /* 설정 파일이 깨졌으면 기본값으로 진행 */ }

            var def = new AppSettings();
            GenericPortDllModel.RecordStepInterval = def.RecordStepInterval;
            return def;
        }

        public void Save()
        {
            Normalize();
            var p = FilePath;
            // 바로 덮어쓰기(임시 파일 → 이름 바꾸기 안 씀). 보안 프로그램이 잡고 있으면 FileRetry 가 짧게 기다렸다 다시 한다(합 약 20초).
            // 세 앱이 한 파일을 같이 쓰므로 기존 파일을 못 읽으면(잡혀 있음) 다른 앱 키를 지우지 않게 읽기부터 다시 한다.
            try
            {
                HoRang2Sea.Services.FileRetry.Run(() =>
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(p));
                    string old = File.Exists(p) ? File.ReadAllText(p) : null;
                    JsonObject root = null;
                    try { if (old != null) root = JsonNode.Parse(old) as JsonObject; }
                    catch { root = null; }   // 깨진 파일이면 새로 쓴다
                    root ??= new JsonObject();
                    if (JsonSerializer.SerializeToNode(this) is JsonObject mine)
                        foreach (var kv in mine) root[kv.Key] = kv.Value?.DeepClone();
                    File.WriteAllText(p, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                });
            }
            catch { /* 저장 실패해도 실행에는 지장 없도록 무시 */ }
            GenericPortDllModel.RecordStepInterval = RecordStepInterval;
        }

        private void Normalize()
        {
            if (RecordStepInterval < 1) RecordStepInterval = 1;
            if (RecordStepInterval > 100000) RecordStepInterval = 100000;
            ProfileFolder = (ProfileFolder ?? "").Trim();
        }
    }
}
