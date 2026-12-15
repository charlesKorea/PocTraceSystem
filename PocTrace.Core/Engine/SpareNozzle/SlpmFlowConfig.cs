using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using PocTrace.Core.Infrastructure;
using Serilog;

namespace PocTrace.Core.Engine.SpareNozzle
{
    /// <summary>
    /// JExporter SlpmCalculator 호환 유량 표·여유율. SharedCachePath\SlpmTables.json 으로 Admin이 수정.
    /// </summary>
    public sealed class SlpmFlowConfig
    {
        public const string FileName = "SlpmTables.json";
        public const double DefaultMargin = 1.2;

        private static readonly object Gate = new object();
        private static DateTime _loadedUtc = DateTime.MinValue;
        private static string _loadedPath;
        private static SlpmFlowConfig _current;

        [JsonProperty("margin")]
        public double Margin { get; set; } = DefaultMargin;

        /// <summary>UT 이름에 포함되면 액체 표 사용 (JExporter: PCW/LTS/LTR/BCW/NW/LPS/LPR/DW).</summary>
        [JsonProperty("liquidUtContains")]
        public List<string> LiquidUtContains { get; set; } = new List<string>
        {
            "PCW", "LTS", "LTR", "BCW", "NW", "LPS", "LPR", "DW"
        };

        /// <summary>키: PA | HPA | LIQUID | DEFAULT. 값: size(mm)→SLPM.</summary>
        [JsonProperty("tables")]
        public Dictionary<string, Dictionary<string, double>> Tables { get; set; }
            = new Dictionary<string, Dictionary<string, double>>(StringComparer.OrdinalIgnoreCase);

        public static string ConfigPath()
        {
            return Path.Combine(GlobalConfig.SharedCachePath ?? ".", FileName);
        }

        public static SlpmFlowConfig Current()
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
                catch
                {
                    writeUtc = DateTime.MinValue;
                }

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

        public static void Reload()
        {
            lock (Gate)
            {
                _current = null;
                _loadedPath = null;
                _loadedUtc = DateTime.MinValue;
            }
            Current();
        }

        public void Save()
        {
            string path = ConfigPath();
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            string json = JsonConvert.SerializeObject(this, Formatting.Indented);
            File.WriteAllText(path, json);
            lock (Gate)
            {
                _current = this;
                _loadedPath = path;
                try { _loadedUtc = File.GetLastWriteTimeUtc(path); }
                catch { _loadedUtc = DateTime.UtcNow; }
            }
        }

        public double GetSlpm(string ut, double sizeMm)
        {
            int mm;
            if (!TrySizeMm(sizeMm, out mm))
                return -1;
            string family = ResolveFamily(ut);
            Dictionary<string, double> table;
            if (Tables == null || !Tables.TryGetValue(family, out table) || table == null)
                return -1;
            double slpm;
            if (table.TryGetValue(mm.ToString(CultureInfo.InvariantCulture), out slpm))
                return slpm;
            return -1;
        }

        /// <summary>설비 SLPM &gt; 노즐 SLPM × margin 이면 유량NG.</summary>
        public bool IsFlowNg(double equipSlpm, double nozzleSlpm)
        {
            if (equipSlpm < 0 || nozzleSlpm < 0)
                return false;
            double margin = Margin > 0 ? Margin : DefaultMargin;
            return (equipSlpm - (nozzleSlpm * margin)) > 0;
        }

        public static SlpmFlowConfig CreateDefault()
        {
            var cfg = new SlpmFlowConfig { Margin = DefaultMargin };
            cfg.Tables = new Dictionary<string, Dictionary<string, double>>(StringComparer.OrdinalIgnoreCase)
            {
                ["PA"] = Map(
                    6, 70, 8, 70, 10, 200, 12, 200, 13, 370, 15, 370,
                    19, 750, 20, 750, 25, 1300, 40, 3900, 50, 7450),
                ["HPA"] = Map(
                    6, 90, 8, 90, 10, 230, 12, 230, 13, 400, 15, 400,
                    19, 800, 20, 800, 25, 1390, 40, 4150, 50, 7900),
                ["LIQUID"] = Map(
                    6, 0.7, 8, 0.7, 10, 3, 12, 3, 13, 6, 15, 6,
                    19, 14, 20, 14, 25, 25, 40, 70, 50, 130, 65, 250),
                ["DEFAULT"] = Map(
                    6, 60, 8, 60, 10, 175, 12, 175, 13, 320, 15, 320,
                    19, 670, 20, 670, 25, 1160, 40, 3450, 50, 6600)
            };
            return cfg;
        }

        private static SlpmFlowConfig LoadOrCreate(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    var loaded = JsonConvert.DeserializeObject<SlpmFlowConfig>(json);
                    if (loaded != null)
                    {
                        if (loaded.Margin <= 0)
                            loaded.Margin = DefaultMargin;
                        if (loaded.Tables == null || loaded.Tables.Count == 0)
                            loaded.Tables = CreateDefault().Tables;
                        if (loaded.LiquidUtContains == null || loaded.LiquidUtContains.Count == 0)
                            loaded.LiquidUtContains = CreateDefault().LiquidUtContains;
                        return loaded;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "[Slpm] load failed path={Path}", path);
            }

            var def = CreateDefault();
            try { def.Save(); }
            catch (Exception ex)
            {
                Log.Warning(ex, "[Slpm] create default failed path={Path}", path);
            }
            return def;
        }

        private string ResolveFamily(string ut)
        {
            string u = (ut ?? string.Empty).Trim();
            if (string.Equals(u, "PA", StringComparison.OrdinalIgnoreCase))
                return "PA";
            if (string.Equals(u, "HPA", StringComparison.OrdinalIgnoreCase))
                return "HPA";
            if (LiquidUtContains != null)
            {
                for (int i = 0; i < LiquidUtContains.Count; i++)
                {
                    string token = LiquidUtContains[i];
                    if (string.IsNullOrWhiteSpace(token))
                        continue;
                    if (u.IndexOf(token.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                        return "LIQUID";
                }
            }
            return "DEFAULT";
        }

        private static bool TrySizeMm(double sizeMm, out int mm)
        {
            mm = 0;
            if (!(sizeMm > 0) || double.IsNaN(sizeMm) || double.IsInfinity(sizeMm))
                return false;
            mm = (int)Math.Round(sizeMm, MidpointRounding.AwayFromZero);
            return mm > 0;
        }

        private static Dictionary<string, double> Map(params double[] pairs)
        {
            var d = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                int mm = (int)pairs[i];
                d[mm.ToString(CultureInfo.InvariantCulture)] = pairs[i + 1];
            }
            return d;
        }
    }
}
