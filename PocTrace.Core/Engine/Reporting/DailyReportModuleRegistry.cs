using System;
using System.Collections.Generic;

namespace PocTrace.Core.Engine.Reporting
{
    /// <summary>
    /// Daily Report 모듈 목록. 새 검수는 여기 등록만 하면 Shell이 읽는다.
    /// 연결율 판정과 History 수식은 DailyTraceJob 기존 경로를 그대로 쓴다.
    /// </summary>
    public static class DailyReportModuleRegistry
    {
        public const string ConnectivityId = "connectivity";
        /// <summary>이전 Registry Id. 새 Id는 connectivity.</summary>
        public const string ConnectionId = "connection";
        public const string RulesId = "rules";
        public const string ProgressId = "progress";
        public const string ExampleId = "example";

        private static readonly DailyReportModule[] BuiltIn = CreateBuiltIn();

        public static IList<DailyReportModule> All()
        {
            var list = new List<DailyReportModule>(BuiltIn.Length);
            for (int i = 0; i < BuiltIn.Length; i++)
                list.Add(Clone(BuiltIn[i]));
            list.Sort(CompareOrder);
            return list;
        }

        public static DailyReportModule Find(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return null;
            string key = CanonicalId(id);
            for (int i = 0; i < BuiltIn.Length; i++)
            {
                if (string.Equals(BuiltIn[i].Id, key, StringComparison.OrdinalIgnoreCase))
                    return Clone(BuiltIn[i]);
            }
            return null;
        }

        public static string CanonicalId(string id)
        {
            if (string.Equals(id, ConnectionId, StringComparison.OrdinalIgnoreCase))
                return ConnectivityId;
            return id ?? "";
        }

        private static DailyReportModule[] CreateBuiltIn()
        {
            return new[]
            {
                new DailyReportModule
                {
                    Id = ConnectivityId,
                    NameKo = "연결율",
                    NameEn = "Connection rate",
                    NameZh = "连接率",
                    DescriptionKo = "POC 연결 합격률과 설비 검수 결과. 기존 Daily Report 본문이다.",
                    DescriptionEn = "POC connection pass rate and equipment inspection. Existing Daily Report body.",
                    DescriptionZh = "POC 连接合格率与设备点检结果。即现有 Daily Report 正文。",
                    Icon = "bi-diagram-3",
                    Order = 10,
                    Enabled = true,
                    Implemented = true,
                    AdminOnly = false,
                    Kind = "inspection",
                    GroupKo = "연결",
                    GroupEn = "Connection",
                    GroupZh = "连接",
                    HtmlPath = "connectivity.html",
                    LineHtmlPattern = "report_{db}.html",
                    DataPath = "data/data_summary.js",
                    HistoryPath = "data/Stats_History_{db}.json",
                    Features = new[] { "kpi", "chart", "filter", "grid", "history", "empty", "line", "period" },
                    Renderer = "connectivity"
                },
                new DailyReportModule
                {
                    Id = ExampleId,
                    NameKo = "예제 검수",
                    NameEn = "Example inspection",
                    NameZh = "示例检查",
                    DescriptionKo = "개발용 합성 모듈. 운영 메뉴와 실제 검수 결과에는 나오지 않는다.",
                    DescriptionEn = "Development sample module. Hidden from production menus and results.",
                    DescriptionZh = "开发用合成模块。不出现在运营菜单和实际检查结果中。",
                    Icon = "bi-puzzle",
                    Order = 800,
                    Enabled = true,
                    Implemented = true,
                    AdminOnly = false,
                    DevOnly = true,
                    Kind = "inspection",
                    GroupKo = "예제",
                    GroupEn = "Example",
                    GroupZh = "示例",
                    HtmlPath = "example.html",
                    LineHtmlPattern = "example_{db}.html",
                    DataPath = "data/data_example.js",
                    HistoryPath = "data/Example_History.json",
                    Features = new[] { "kpi", "chart", "filter", "grid", "history", "empty", "line", "period" },
                    Renderer = "example"
                },
                new DailyReportModule
                {
                    Id = RulesId,
                    NameKo = "검수 규칙",
                    NameEn = "Check Rules",
                    NameZh = "检查规则",
                    DescriptionKo = "등록된 Validation Rule 목록과 일별 적중. Admin 화면이다.",
                    DescriptionEn = "Registered validation rules and daily hits. Admin page.",
                    DescriptionZh = "已登记检查规则与每日命中。仅 Admin 画面。",
                    Icon = "bi-list-check",
                    Order = 900,
                    Enabled = true,
                    Implemented = true,
                    AdminOnly = true,
                    Kind = "admin",
                    GroupKo = "관리",
                    GroupEn = "Admin",
                    GroupZh = "管理",
                    HtmlPath = "rules.html",
                    LineHtmlPattern = "",
                    DataPath = "data/data_rules.js",
                    HistoryPath = "data/Rules_History.json",
                    Features = new[] { "chart", "grid", "history" },
                    Renderer = "rules"
                },
                new DailyReportModule
                {
                    Id = ProgressId,
                    NameKo = "설계 진척",
                    NameEn = "Design Progress",
                    NameZh = "设计进度",
                    DescriptionKo = "설비 설계 진척. Admin 화면이다.",
                    DescriptionEn = "Equipment design progress. Admin page.",
                    DescriptionZh = "设备设计进度。仅 Admin 画面。",
                    Icon = "bi-graph-up",
                    Order = 910,
                    Enabled = true,
                    Implemented = true,
                    AdminOnly = true,
                    Kind = "admin",
                    GroupKo = "관리",
                    GroupEn = "Admin",
                    GroupZh = "管理",
                    HtmlPath = "progress.html",
                    LineHtmlPattern = "report_progress_{db}.html",
                    DataPath = "data/data_progress.js",
                    HistoryPath = "data/Progress_History_{db}.json",
                    Features = new[] { "kpi", "chart", "filter", "grid", "history", "line" },
                    Renderer = "progress"
                }
            };
        }

        private static DailyReportModule Clone(DailyReportModule src)
        {
            string[] features = src.Features ?? new string[0];
            var copy = new string[features.Length];
            for (int i = 0; i < features.Length; i++)
                copy[i] = features[i];
            return new DailyReportModule
            {
                Id = src.Id,
                NameKo = src.NameKo,
                NameEn = src.NameEn,
                NameZh = src.NameZh,
                DescriptionKo = src.DescriptionKo,
                DescriptionEn = src.DescriptionEn,
                DescriptionZh = src.DescriptionZh,
                Icon = src.Icon,
                Order = src.Order,
                Enabled = src.Enabled,
                Implemented = src.Implemented,
                AdminOnly = src.AdminOnly,
                DevOnly = src.DevOnly,
                Kind = src.Kind,
                GroupKo = src.GroupKo,
                GroupEn = src.GroupEn,
                GroupZh = src.GroupZh,
                HtmlPath = src.HtmlPath,
                LineHtmlPattern = src.LineHtmlPattern,
                DataPath = src.DataPath,
                HistoryPath = src.HistoryPath,
                Features = copy,
                Renderer = src.Renderer
            };
        }

        private static int CompareOrder(DailyReportModule a, DailyReportModule b)
        {
            int order = a.Order.CompareTo(b.Order);
            if (order != 0)
                return order;
            return string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);
        }
    }
}
