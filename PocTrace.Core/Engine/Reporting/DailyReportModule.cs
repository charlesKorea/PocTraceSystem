namespace PocTrace.Core.Engine.Reporting
{
    /// <summary>
    /// Daily Report 검수 모듈 한 건. 판정·통계 수식은 여기 두지 않는다.
    /// </summary>
    public sealed class DailyReportModule
    {
        public string Id { get; set; }
        public string NameKo { get; set; }
        public string NameEn { get; set; }
        public string NameZh { get; set; }
        public string DescriptionKo { get; set; }
        public string DescriptionEn { get; set; }
        public string DescriptionZh { get; set; }
        public string Icon { get; set; }
        public int Order { get; set; }
        public bool Enabled { get; set; }
        public bool Implemented { get; set; }
        public bool AdminOnly { get; set; }
        /// <summary>개발용 예제. 운영 메뉴와 Overview에는 올리지 않는다.</summary>
        public bool DevOnly { get; set; }
        public string GroupKo { get; set; }
        public string GroupEn { get; set; }
        public string GroupZh { get; set; }
        /// <summary>inspection = 데이터 정합성 검수. admin = 기존 Admin 보조 화면.</summary>
        public string Kind { get; set; }
        public string HtmlPath { get; set; }
        public string LineHtmlPattern { get; set; }
        public string DataPath { get; set; }
        public string HistoryPath { get; set; }
        public string[] Features { get; set; }
        public string Renderer { get; set; }

        public DailyReportModule()
        {
            Id = "";
            NameKo = "";
            NameEn = "";
            NameZh = "";
            DescriptionKo = "";
            DescriptionEn = "";
            DescriptionZh = "";
            Icon = "";
            Kind = "inspection";
            GroupKo = "";
            GroupEn = "";
            GroupZh = "";
            HtmlPath = "";
            LineHtmlPattern = "";
            DataPath = "";
            HistoryPath = "";
            Features = new string[0];
            Renderer = "";
            Enabled = true;
            Implemented = true;
            DevOnly = false;
        }
    }
}
