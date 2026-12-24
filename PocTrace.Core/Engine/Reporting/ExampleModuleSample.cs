using System;
using System.Collections.Generic;

namespace PocTrace.Core.Engine.Reporting
{
    /// <summary>
    /// Example Module 합성 데이터. 운영 DB·GraphCache·연결율 결과를 읽지 않는다.
    /// </summary>
    public static class ExampleModuleSample
    {
        public static readonly string[] Lines = { "x1", "x2", "x2_m" };
        private static readonly string[] Processes = { "ETCH", "CVD", "DIFF" };
        private static readonly string[] Issues = { "샘플 누락", "샘플 불일치", "샘플 지연" };

        public static List<ExampleInspectionRowDto> Rows()
        {
            var rows = new List<ExampleInspectionRowDto>(120);
            for (int i = 1; i <= 120; i++)
            {
                string line = Lines[(i - 1) % Lines.Length];
                bool fail = i % 7 == 0;
                rows.Add(new ExampleInspectionRowDto
                {
                    Tag = "EQ-S" + i.ToString("000"),
                    Line = line,
                    Process = Processes[(i - 1) % Processes.Length],
                    Result = fail ? "FAIL" : "PASS",
                    IssueCount = fail ? (i % 3) + 1 : 0,
                    Issue = fail ? Issues[(i - 1) % Issues.Length] : "",
                    Period = i % 5 == 0 ? "month" : "week"
                });
            }
            return rows;
        }

        public static List<ExampleInspectionRowDto> RowsForLine(string dbName)
        {
            var all = Rows();
            if (string.IsNullOrWhiteSpace(dbName))
                return all;
            var list = new List<ExampleInspectionRowDto>();
            for (int i = 0; i < all.Count; i++)
            {
                if (string.Equals(all[i].Line, dbName, StringComparison.OrdinalIgnoreCase))
                    list.Add(all[i]);
            }
            return list;
        }

        public static ExampleSummaryDto Summary(IList<ExampleInspectionRowDto> rows)
        {
            var summary = new ExampleSummaryDto
            {
                LastDate = DateTime.Now.ToString("yyyy-MM-dd")
            };
            var byLine = new Dictionary<string, ExampleLineSummaryDto>(StringComparer.OrdinalIgnoreCase);
            int pass = 0;
            int errors = 0;
            int count = rows == null ? 0 : rows.Count;
            for (int i = 0; i < count; i++)
            {
                var row = rows[i];
                if (row == null)
                    continue;
                if (string.Equals(row.Result, "PASS", StringComparison.OrdinalIgnoreCase))
                    pass++;
                errors += row.IssueCount;
                ExampleLineSummaryDto line;
                if (!byLine.TryGetValue(row.Line ?? "", out line))
                {
                    line = new ExampleLineSummaryDto { DbName = row.Line ?? "" };
                    byLine[row.Line ?? ""] = line;
                    summary.Lines.Add(line);
                }
                line.TargetCount++;
                line.ErrorCount += row.IssueCount;
            }
            summary.TargetCount = count;
            summary.ErrorCount = errors;
            summary.Rate = count > 0 ? Math.Round(pass * 100.0 / count, 1) : 0;
            for (int i = 0; i < summary.Lines.Count; i++)
            {
                var line = summary.Lines[i];
                int linePass = 0;
                for (int r = 0; r < count; r++)
                {
                    if (rows[r] != null && string.Equals(rows[r].Line, line.DbName, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(rows[r].Result, "PASS", StringComparison.OrdinalIgnoreCase))
                        linePass++;
                }
                line.Rate = line.TargetCount > 0 ? Math.Round(linePass * 100.0 / line.TargetCount, 1) : 0;
            }
            return summary;
        }

        public static List<ExampleHistoryDto> History()
        {
            var today = DateTime.Now.Date;
            var list = new List<ExampleHistoryDto>(7);
            for (int i = 6; i >= 0; i--)
            {
                list.Add(new ExampleHistoryDto
                {
                    Date = today.AddDays(-i).ToString("yyyy-MM-dd"),
                    Rate = 90.0 + (6 - i) * 0.4,
                    TargetCount = 120,
                    ErrorCount = 18 - i
                });
            }
            return list;
        }
    }
}
