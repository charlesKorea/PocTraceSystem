using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PocTrace.Core.Engine.SpareNozzle
{
    /// <summary>종합분석 HTML 리포트.</summary>
    public static class UtilityWorkbenchHtmlReport
    {
        public static string Build(UtilityWorkbenchReport report)
        {
            var sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\"/><title>Utility Workbench Report</title>");
            sb.Append("<style>body{font-family:Segoe UI,sans-serif;margin:24px;color:#1a1a1a}");
            sb.Append("h1{font-size:22px}h2{font-size:16px;margin-top:28px}");
            sb.Append("table{border-collapse:collapse;width:100%;font-size:12px;margin:8px 0 16px}");
            sb.Append("th,td{border:1px solid #ccc;padding:4px 6px;text-align:center}");
            sb.Append("th{background:#f3f3f3}.ok{color:#0a7} .bad{color:#c22}</style></head><body>");
            sb.Append("<h1>Nozzle Matching 종합분석</h1>");
            if (report == null)
            {
                sb.Append("<p>no data</p></body></html>");
                return sb.ToString();
            }
            sb.Append("<p>키: ").Append(Esc(report.InputKey))
                .Append(" · DB: ").Append(Esc(report.DbName))
                .Append(" · ").Append(Esc(report.AnalyzedUtc.ToString("u"))).Append("</p>");
            sb.Append("<h2>KPI</h2><ul>");
            sb.Append("<li>설비 수: ").Append(report.EquipmentCount).Append("</li>");
            sb.Append("<li>수요 SLPM: ").Append(N(report.TotalDemandSlpm)).Append("</li>");
            sb.Append("<li>배치노즐수량: ").Append(report.PlacedNozzleCount).Append("</li>");
            sb.Append("<li>부족 UT: ").Append(report.DeficitUtilityCount).Append("</li>");
            sb.Append("<li>상태: ").Append(Esc(report.OverallStatusText)).Append("</li>");
            sb.Append("<li>BDI만족율%: ").Append(N(report.OverallSatisfactionRatePct)).Append("</li></ul>");

            sb.Append("<h2>층별 균형</h2><table><tr><th>층</th><th>설비수</th><th>POC수량</th><th>UT수량</th><th>수요량</th><th>만족율%</th></tr>");
            foreach (var f in report.Floors ?? new List<WorkbenchFloorSummary>())
            {
                bool empty = f.EquipmentCount <= 0;
                sb.Append("<tr><td>").Append(Esc(f.FloorId)).Append("</td>");
                if (empty)
                    sb.Append("<td>-</td><td>-</td><td>-</td><td>-</td><td>-</td></tr>");
                else
                    sb.Append("<td>").Append(f.EquipmentCount).Append("</td><td>").Append(f.PocCount)
                        .Append("</td><td>").Append(f.UtCount).Append("</td><td>").Append(N(f.DemandSlpm))
                        .Append("</td><td>").Append(N(f.SatisfactionRatePct)).Append("</td></tr>");
            }
            sb.Append("</table>");

            sb.Append("<h2>POC별 지정 노즐 현황 및 Simulation</h2><table><tr>");
            string[] ah = {
                "층", "오브젝트 이름", "설비 InstanceId", "UT", "POC Name", "설비POC InstanceId", "POC Size",
                "노즐맵핑", "노즐 InstanceId", "노즐POC InstanceId", "노즐 Size", "노즐 번호",
                "수요 SLPM", "공급 SLPM", "노즐 BDI", "직선거리", "상태"
            };
            foreach (var h in ah) sb.Append("<th>").Append(Esc(h)).Append("</th>");
            sb.Append("</tr>");
            var assignRows = (report.Assignments ?? new List<WorkbenchAssignmentRow>())
                .OrderBy(a => a.ObjectName ?? "", StringComparer.OrdinalIgnoreCase)
                .ThenBy(a => a.Tag ?? "", StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(a => a.UtMapped && a.NozzlePocId != Guid.Empty)
                .ThenBy(a => a.Utility ?? "", StringComparer.OrdinalIgnoreCase)
                .ThenBy(a => a.EquipPocId);
            foreach (var a in assignRows)
            {
                bool mapped = a.UtMapped && a.NozzlePocId != Guid.Empty;
                sb.Append("<tr><td>").Append(Esc(a.FloorId)).Append("</td><td>")
                    .Append(Esc(a.ObjectName)).Append("</td><td>")
                    .Append(a.EquipmentId == Guid.Empty ? "" : Esc(a.EquipmentId.ToString("D")))
                    .Append("</td><td>").Append(Esc(a.Utility))
                    .Append("</td><td>").Append(Esc(a.EquipPocName)).Append("</td><td>")
                    .Append(a.EquipPocId == Guid.Empty ? "" : Esc(a.EquipPocId.ToString("D")))
                    .Append("</td><td>").Append(N(a.EquipSize)).Append("</td><td>")
                    .Append(mapped ? "O" : "X").Append("</td><td>")
                    .Append(a.NozzleOwnerId == Guid.Empty ? "" : Esc(a.NozzleOwnerId.ToString("D")))
                    .Append("</td><td>")
                    .Append(a.NozzlePocId == Guid.Empty ? "" : Esc(a.NozzlePocId.ToString("D")))
                    .Append("</td><td>").Append(a.NozzlePocId == Guid.Empty ? "" : N(a.NozzleSize))
                    .Append("</td><td>").Append(Esc(a.NozzleNumber))
                    .Append("</td><td>").Append(N(a.EquipSlpm))
                    .Append("</td><td>").Append(a.NozzlePocId == Guid.Empty ? "" : N(a.NozzleSlpm))
                    .Append("</td><td>").Append(Esc(a.NozzleBdi))
                    .Append("</td><td>").Append(a.NozzlePocId == Guid.Empty ? "" : N(a.DistanceM))
                    .Append("</td><td>").Append(Esc(WorkbenchAnalysisSupport.AssignStatusLabel(a.Status))).Append("</td></tr>");
            }
            sb.Append("</table>");

            sb.Append("<h2>부족</h2><table><tr><th>층</th><th>UT</th><th>부족SLPM</th><th>만족율%</th><th>후보</th></tr>");
            foreach (var d in report.Deficits ?? new List<WorkbenchDeficitItem>())
            {
                int n = d.Recommendations != null ? d.Recommendations.Count : 0;
                sb.Append("<tr class=\"").Append(n == 0 ? "bad" : "").Append("\"><td>").Append(Esc(d.FloorId))
                    .Append("</td><td>").Append(Esc(d.Utility)).Append("</td><td>").Append(N(d.DeficitSlpm))
                    .Append("</td><td>").Append(N(d.SatisfactionRatePct)).Append("</td><td>")
                    .Append(n == 0 ? "없음" : n.ToString(CultureInfo.InvariantCulture)).Append("</td></tr>");
            }
            sb.Append("</table></body></html>");
            return sb.ToString();
        }

        private static string N(double v)
        {
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }
    }
}
