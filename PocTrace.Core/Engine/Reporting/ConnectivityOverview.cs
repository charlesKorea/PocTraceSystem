using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace PocTrace.Core.Engine.Reporting
{
    /// <summary>
    /// Overview 전용 연결율 경량 Summary.
    /// 판정은 다시 하지 않고, 기존 Summary 화면과 같은 산술평균·직전 History 비교만 옮긴다.
    /// </summary>
    public static class ConnectivityOverview
    {
        public static OverviewModuleSnapshot Build(object summaryStats, object allHistories)
        {
            var lines = ReadLines(summaryStats);
            var historyMap = ReadHistories(allHistories);
            var snapshot = new OverviewModuleSnapshot
            {
                Id = DailyReportModuleRegistry.ConnectivityId,
                Href = "connectivity.html",
                Lines = new List<OverviewLineSnapshot>()
            };

            double qpSum = 0;
            int qpCount = 0;
            double diffSum = 0;
            int diffCount = 0;
            int target = 0;
            int errors = 0;
            int failed = 0;
            int live = 0;
            string lastDate = "";
            string prevDate = "";
            var sparkByDate = new SortedDictionary<string, List<double>>(StringComparer.Ordinal);

            for (int i = 0; i < lines.Count; i++)
            {
                var row = lines[i];
                string dbName = ReadString(row, "DbName");
                var line = new OverviewLineSnapshot
                {
                    DbName = dbName,
                    LineHref = string.IsNullOrEmpty(dbName) ? "connectivity.html" : ("report_" + dbName + ".html"),
                    Spark = new List<double>()
                };

                if (ReadBool(row, "Failed"))
                {
                    failed++;
                    line.Failed = true;
                    line.Error = ReadString(row, "Error");
                    line.QpState = "failed";
                    snapshot.Lines.Add(line);
                    continue;
                }

                live++;
                int totalPoc = ReadInt(row, "TotalPoc");
                int passPoc = ReadInt(row, "PassPocCount");
                line.TotalPoc = totalPoc;
                line.PassPocCount = passPoc;
                line.TotalEquip = ReadInt(row, "TotalEquip");
                line.TotalIssues = ReadInt(row, "TotalIssues");
                target += totalPoc;
                errors += line.TotalIssues;

                List<Dictionary<string, object>> history = HistoryOf(historyMap, dbName);
                double? qp = null;
                string qpState = "missing";
                if (totalPoc > 0)
                {
                    qp = (passPoc / (double)totalPoc) * 100.0;
                    qpState = qp.Value == 0 ? "zero" : "value";
                }
                else
                {
                    double? histQp = history.Count > 0 ? StatQp(history[history.Count - 1]) : null;
                    if (histQp.HasValue)
                    {
                        qp = histQp;
                        qpState = histQp.Value == 0 ? "zero" : "value";
                    }
                    else if (row.ContainsKey("TotalPoc"))
                    {
                        qpState = "denom0";
                    }
                }

                line.Qp = qp;
                line.QpState = qpState;
                if (qp.HasValue)
                {
                    qpSum += qp.Value;
                    qpCount++;
                }

                double? prev = history.Count >= 2 ? StatQp(history[history.Count - 2]) : null;
                if (prev.HasValue && qp.HasValue)
                {
                    diffSum += qp.Value - prev.Value;
                    diffCount++;
                    line.PrevQp = prev;
                    line.Delta = qp.Value - prev.Value;
                }

                if (history.Count > 0)
                {
                    string lineLast = ReadString(history[history.Count - 1], "Date");
                    if (string.CompareOrdinal(lineLast, lastDate) > 0)
                        lastDate = lineLast;
                    if (history.Count >= 2)
                    {
                        string linePrev = ReadString(history[history.Count - 2], "Date");
                        if (string.CompareOrdinal(linePrev, prevDate) > 0)
                            prevDate = linePrev;
                    }
                }

                int sparkFrom = Math.Max(0, history.Count - 14);
                for (int h = sparkFrom; h < history.Count; h++)
                {
                    double? point = StatQp(history[h]);
                    if (point.HasValue)
                        line.Spark.Add(point.Value);
                    string date = ReadString(history[h], "Date");
                    if (point.HasValue && !string.IsNullOrEmpty(date))
                    {
                        List<double> bucket;
                        if (!sparkByDate.TryGetValue(date, out bucket))
                        {
                            bucket = new List<double>();
                            sparkByDate[date] = bucket;
                        }
                        bucket.Add(point.Value);
                    }
                }

                snapshot.Lines.Add(line);
            }

            snapshot.TargetCount = target;
            snapshot.ErrorCount = errors;
            snapshot.FailedCount = failed;
            snapshot.LiveCount = live;
            snapshot.LastDate = lastDate;
            snapshot.PrevDate = prevDate;
            snapshot.Spark = PortfolioSpark(sparkByDate);

            if (qpCount > 0)
            {
                snapshot.KpiValue = qpSum / qpCount;
                snapshot.KpiState = snapshot.KpiValue.Value == 0 ? "zero" : "value";
            }
            else if (failed > 0 && live == 0)
            {
                snapshot.KpiState = "failed";
            }
            else if (HasDenomZero(snapshot.Lines))
            {
                snapshot.KpiState = "denom0";
            }
            else
            {
                snapshot.KpiState = "missing";
            }

            if (diffCount > 0)
                snapshot.Delta = diffSum / diffCount;

            snapshot.Status = JudgeStatus(snapshot);
            return snapshot;
        }

        private static string JudgeStatus(OverviewModuleSnapshot snapshot)
        {
            if (snapshot.FailedCount > 0 && snapshot.LiveCount == 0)
                return "fail";
            if (snapshot.FailedCount > 0)
                return "fail";
            if (snapshot.KpiState == "missing" || snapshot.KpiState == "denom0" || snapshot.KpiState == "failed")
                return "missing";
            if (snapshot.Delta.HasValue && snapshot.Delta.Value < 0)
                return "warn";
            return "ok";
        }

        private static bool HasDenomZero(List<OverviewLineSnapshot> lines)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i] != null && lines[i].QpState == "denom0")
                    return true;
            }
            return false;
        }

        private static List<double> PortfolioSpark(SortedDictionary<string, List<double>> sparkByDate)
        {
            var dates = new List<string>(sparkByDate.Keys);
            int from = Math.Max(0, dates.Count - 14);
            var spark = new List<double>();
            for (int i = from; i < dates.Count; i++)
            {
                List<double> bucket = sparkByDate[dates[i]];
                if (bucket == null || bucket.Count == 0)
                    continue;
                double sum = 0;
                for (int b = 0; b < bucket.Count; b++)
                    sum += bucket[b];
                spark.Add(sum / bucket.Count);
            }
            return spark;
        }

        private static double? StatQp(Dictionary<string, object> row)
        {
            if (row == null)
                return null;
            double saved;
            if (row.ContainsKey("RatePoc") && row["RatePoc"] != null && TryNumber(row["RatePoc"], out saved))
                return saved;
            double total;
            double pass;
            if (TryNumber(Get(row, "TotalPoc"), out total) && total > 0 && TryNumber(Get(row, "PassPoc"), out pass))
                return pass / total * 100.0;
            return null;
        }

        private static List<Dictionary<string, object>> ReadLines(object summaryStats)
        {
            var list = new List<Dictionary<string, object>>();
            if (summaryStats == null)
                return list;
            var token = JToken.FromObject(summaryStats);
            var array = token as JArray;
            if (array == null)
                return list;
            foreach (var item in array)
            {
                var obj = item as JObject;
                if (obj == null)
                    continue;
                list.Add(ToMap(obj));
            }
            return list;
        }

        private static Dictionary<string, List<Dictionary<string, object>>> ReadHistories(object allHistories)
        {
            var map = new Dictionary<string, List<Dictionary<string, object>>>(StringComparer.OrdinalIgnoreCase);
            if (allHistories == null)
                return map;
            var token = JToken.FromObject(allHistories) as JObject;
            if (token == null)
                return map;
            foreach (var prop in token.Properties())
            {
                var rows = new List<Dictionary<string, object>>();
                var array = prop.Value as JArray;
                if (array != null)
                {
                    foreach (var item in array)
                    {
                        var obj = item as JObject;
                        if (obj != null)
                            rows.Add(ToMap(obj));
                    }
                }
                rows.Sort(CompareHistoryDate);
                map[prop.Name] = rows;
            }
            return map;
        }

        private static int CompareHistoryDate(Dictionary<string, object> a, Dictionary<string, object> b)
        {
            return string.CompareOrdinal(ReadString(a, "Date"), ReadString(b, "Date"));
        }

        private static List<Dictionary<string, object>> HistoryOf(
            Dictionary<string, List<Dictionary<string, object>>> map, string dbName)
        {
            List<Dictionary<string, object>> rows;
            if (!string.IsNullOrEmpty(dbName) && map.TryGetValue(dbName, out rows) && rows != null)
                return rows;
            return new List<Dictionary<string, object>>();
        }

        private static Dictionary<string, object> ToMap(JObject obj)
        {
            var map = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (var prop in obj.Properties())
                map[prop.Name] = prop.Value == null || prop.Value.Type == JTokenType.Null ? null : (object)prop.Value;
            return map;
        }

        private static object Get(Dictionary<string, object> row, string key)
        {
            object value;
            if (row != null && row.TryGetValue(key, out value))
                return value;
            return null;
        }

        private static string ReadString(Dictionary<string, object> row, string key)
        {
            object value = Get(row, key);
            if (value == null)
                return "";
            var token = value as JValue;
            if (token != null)
                return token.Value == null ? "" : Convert.ToString(token.Value, CultureInfo.InvariantCulture);
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        }

        private static bool ReadBool(Dictionary<string, object> row, string key)
        {
            object value = Get(row, key);
            if (value == null)
                return false;
            var token = value as JValue;
            object raw = token != null ? token.Value : value;
            if (raw is bool)
                return (bool)raw;
            bool parsed;
            return bool.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), out parsed) && parsed;
        }

        private static int ReadInt(Dictionary<string, object> row, string key)
        {
            double number;
            if (TryNumber(Get(row, key), out number))
                return (int)Math.Round(number);
            return 0;
        }

        private static bool TryNumber(object value, out double number)
        {
            number = 0;
            if (value == null)
                return false;
            var token = value as JValue;
            object raw = token != null ? token.Value : value;
            if (raw == null)
                return false;
            if (raw is double)
            {
                number = (double)raw;
                return !double.IsNaN(number);
            }
            if (raw is float)
            {
                number = (float)raw;
                return true;
            }
            if (raw is int)
            {
                number = (int)raw;
                return true;
            }
            if (raw is long)
            {
                number = (long)raw;
                return true;
            }
            if (raw is decimal)
            {
                number = (double)(decimal)raw;
                return true;
            }
            return double.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out number);
        }
    }

    public sealed class OverviewModuleSnapshot
    {
        public string Id { get; set; }
        public string Status { get; set; }
        public string KpiState { get; set; }
        public double? KpiValue { get; set; }
        public int TargetCount { get; set; }
        public int ErrorCount { get; set; }
        public double? Delta { get; set; }
        public string LastDate { get; set; }
        public string PrevDate { get; set; }
        public string Href { get; set; }
        public int FailedCount { get; set; }
        public int LiveCount { get; set; }
        public List<double> Spark { get; set; }
        public List<OverviewLineSnapshot> Lines { get; set; }
    }

    public sealed class OverviewLineSnapshot
    {
        public string DbName { get; set; }
        public bool Failed { get; set; }
        public string Error { get; set; }
        public int TotalPoc { get; set; }
        public int PassPocCount { get; set; }
        public int TotalEquip { get; set; }
        public int TotalIssues { get; set; }
        public double? Qp { get; set; }
        public string QpState { get; set; }
        public double? PrevQp { get; set; }
        public double? Delta { get; set; }
        public string LineHref { get; set; }
        public List<double> Spark { get; set; }
    }
}
