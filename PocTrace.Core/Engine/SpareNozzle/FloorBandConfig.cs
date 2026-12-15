using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using PocTrace.Core.Infrastructure;
using Serilog;

namespace PocTrace.Core.Engine.SpareNozzle
{
    /// <summary>
    /// 층 분류는 Floor DB 열이 없어 Z(mm) 밴드로 한다. S5D/DDW 동일.
    /// 신뢰도는 estimated — UI에 반드시 표시.
    /// </summary>
    public sealed class FloorBandConfig
    {
        public const string FileName = "FloorBands.json";

        private static readonly object Gate = new object();
        private static FloorBandConfig _current;
        private static string _loadedPath;
        private static DateTime _loadedUtc = DateTime.MinValue;

        [JsonProperty("source")]
        public string Source { get; set; } = "z-band-config";

        [JsonProperty("confidence")]
        public string Confidence { get; set; } = "estimated";

        /// <summary>공급 여유가 수요의 이 비율 미만이면 WARNING (기본 10%).</summary>
        [JsonProperty("warningMarginRatio")]
        public double WarningMarginRatio { get; set; } = 0.1;

        [JsonProperty("bands")]
        public List<FloorBand> Bands { get; set; } = new List<FloorBand>();

        public static string ConfigPath()
        {
            return Path.Combine(GlobalConfig.SharedCachePath ?? ".", FileName);
        }

        public static FloorBandConfig Current()
        {
            lock (Gate)
            {
                string path = ConfigPath();
                DateTime writeUtc = DateTime.MinValue;
                try
                {
                    if (File.Exists(path))
                        writeUtc = File.GetLastWriteTimeUtc(path);
                }
                catch { /* ignore */ }

                if (_current != null
                    && string.Equals(_loadedPath, path, StringComparison.OrdinalIgnoreCase)
                    && writeUtc == _loadedUtc)
                    return _current;

                _current = LoadOrCreate(path);
                _loadedPath = path;
                _loadedUtc = writeUtc;
                if (_loadedUtc == DateTime.MinValue && File.Exists(path))
                {
                    try { _loadedUtc = File.GetLastWriteTimeUtc(path); }
                    catch { /* ignore */ }
                }
                return _current;
            }
        }

        public void Save()
        {
            string path = ConfigPath();
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonConvert.SerializeObject(this, Formatting.Indented));
            lock (Gate)
            {
                _current = this;
                _loadedPath = path;
                try { _loadedUtc = File.GetLastWriteTimeUtc(path); }
                catch { _loadedUtc = DateTime.UtcNow; }
            }
        }

        public string Classify(double zMm, out bool uncertain)
        {
            uncertain = false;
            if (double.IsNaN(zMm) || double.IsInfinity(zMm))
            {
                uncertain = true;
                return "UNKNOWN";
            }
            if (Bands == null || Bands.Count == 0)
            {
                uncertain = true;
                return "UNKNOWN";
            }
            for (int i = 0; i < Bands.Count; i++)
            {
                var b = Bands[i];
                if (b == null || string.IsNullOrWhiteSpace(b.Id))
                    continue;
                if (zMm >= b.MinZ && zMm < b.MaxZ)
                    return b.Id.Trim();
            }
            uncertain = true;
            return "OTHER";
        }

        /// <summary>
        /// 설비–노즐 맵핑 층 규칙. 동일층 필수는 아님.
        /// 1F↔3F만 불가(중층 2F 경유는 허용).
        /// </summary>
        public static bool AreFloorsMappable(string floorA, string floorB)
        {
            string a = (floorA ?? "").Trim().ToUpperInvariant();
            string b = (floorB ?? "").Trim().ToUpperInvariant();
            if (a.Length == 0 || b.Length == 0)
                return true;
            // FloorBands Id는 1F/2F/3F. 1↔3만 차단.
            if ((a == "1F" && b == "3F") || (a == "3F" && b == "1F"))
                return false;
            return true;
        }

        public static FloorBandConfig CreateDefault()
        {
            // TraceSketch FLOOR_Z와 동일 컷. 3F는 12950 이상 전부(구 4F 밴드 포함).
            return new FloorBandConfig
            {
                Source = "z-band-config",
                Confidence = "estimated",
                WarningMarginRatio = 0.1,
                Bands = new List<FloorBand>
                {
                    new FloorBand { Id = "1F", MinZ = 0, MaxZ = 5400 },
                    new FloorBand { Id = "2F", MinZ = 5400, MaxZ = 12950 },
                    new FloorBand { Id = "3F", MinZ = 12950, MaxZ = 1e12 }
                }
            };
        }

        private static FloorBandConfig LoadOrCreate(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonConvert.DeserializeObject<FloorBandConfig>(File.ReadAllText(path));
                    if (loaded != null && loaded.Bands != null && loaded.Bands.Count > 0)
                    {
                        if (loaded.WarningMarginRatio < 0)
                            loaded.WarningMarginRatio = 0.1;
                        if (string.IsNullOrWhiteSpace(loaded.Confidence))
                            loaded.Confidence = "estimated";
                        return loaded;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "[FloorBand] load failed path={Path}", path);
            }

            var def = CreateDefault();
            try { def.Save(); }
            catch (Exception ex)
            {
                Log.Warning(ex, "[FloorBand] create default failed path={Path}", path);
            }
            return def;
        }
    }

    public sealed class FloorBand
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("minZ")]
        public double MinZ { get; set; }

        [JsonProperty("maxZ")]
        public double MaxZ { get; set; }
    }
}
