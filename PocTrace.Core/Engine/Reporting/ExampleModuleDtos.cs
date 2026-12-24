using System.Collections.Generic;

namespace PocTrace.Core.Engine.Reporting
{
    /// <summary>개발용 Example 검수 한 행. 운영 Trace 결과가 아니다.</summary>
    public sealed class ExampleInspectionRowDto
    {
        public string Tag { get; set; }
        public string Line { get; set; }
        public string Process { get; set; }
        public string Result { get; set; }
        public int IssueCount { get; set; }
        public string Issue { get; set; }
        public string Period { get; set; }

        public ExampleInspectionRowDto()
        {
            Tag = "";
            Line = "";
            Process = "";
            Result = "PASS";
            Issue = "";
            Period = "week";
        }
    }

    /// <summary>Example Summary. Overview에 올리지 않는다.</summary>
    public sealed class ExampleSummaryDto
    {
        public string Id { get; set; }
        public double Rate { get; set; }
        public int TargetCount { get; set; }
        public int ErrorCount { get; set; }
        public string LastDate { get; set; }
        public List<ExampleLineSummaryDto> Lines { get; set; }

        public ExampleSummaryDto()
        {
            Id = DailyReportModuleRegistry.ExampleId;
            LastDate = "";
            Lines = new List<ExampleLineSummaryDto>();
        }
    }

    public sealed class ExampleLineSummaryDto
    {
        public string DbName { get; set; }
        public double Rate { get; set; }
        public int TargetCount { get; set; }
        public int ErrorCount { get; set; }

        public ExampleLineSummaryDto()
        {
            DbName = "";
        }
    }

    /// <summary>Example History 한 점. Stats_History 형식과 섞지 않는다.</summary>
    public sealed class ExampleHistoryDto
    {
        public string Date { get; set; }
        public double Rate { get; set; }
        public int TargetCount { get; set; }
        public int ErrorCount { get; set; }

        public ExampleHistoryDto()
        {
            Date = "";
        }
    }
}
