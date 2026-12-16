using System;
using System.Collections.Generic;
using System.Linq;
using OfficeOpenXml;

namespace PocTrace.Core.Engine.SpareNozzle
{
    /// <summary>종합분석 리포트 — 기능별 시트로 구분한 Excel.</summary>
    public static class UtilityWorkbenchExcelReport
    {
        public static byte[] Build(UtilityWorkbenchReport report)
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using (var package = new ExcelPackage())
            {
                WriteKpi(package, report);
                WriteEquipment(package, report);
                WriteDemand(package, report);
                WriteFloors(package, report);
                WriteUtilities(package, report);
                WriteAssignments(package, report);
                WriteDeficits(package, report);
                return package.GetAsByteArray();
            }
        }

        private static void Headers(ExcelWorksheet ws, params string[] headers)
        {
            for (int c = 0; c < headers.Length; c++)
            {
                ws.Cells[1, c + 1].Value = headers[c];
                ws.Cells[1, c + 1].Style.Font.Bold = true;
            }
        }

        private static void WriteKpi(ExcelPackage package, UtilityWorkbenchReport report)
        {
            var ws = package.Workbook.Worksheets.Add("KPI");
            Headers(ws, "항목", "값");
            int r = 2;
            void Row(string k, object v)
            {
                ws.Cells[r, 1].Value = k;
                ws.Cells[r, 2].Value = v;
                r++;
            }
            if (report == null) return;
            Row("설비 수", report.EquipmentCount);
            Row("수요 SLPM", report.TotalDemandSlpm);
            Row("배치노즐수량", report.PlacedNozzleCount);
            Row("부족 UT", report.DeficitUtilityCount);
            Row("Simulation", report.BetterNozzleCount);
            Row("상태", report.OverallStatusText);
            Row("BDI만족율%", report.OverallSatisfactionRatePct);
            Row("분석시각UTC", report.AnalyzedUtc.ToString("u"));
            Row("키", report.InputKey);
        }

        private static void WriteEquipment(ExcelPackage package, UtilityWorkbenchReport report)
        {
            var ws = package.Workbook.Worksheets.Add("설비목록");
            Headers(ws, "Tag", "Object Name", "설비 InstanceId", "건설코드", "Subdivision1", "Subdivision2", "층", "수요SLPM", "POC수량");
            int r = 2;
            foreach (var e in report?.Equipment ?? new List<WorkbenchEquipmentItem>())
            {
                ws.Cells[r, 1].Value = e.Tag;
                ws.Cells[r, 2].Value = e.Name;
                ws.Cells[r, 3].Value = e.EquipmentId == Guid.Empty ? "" : e.EquipmentId.ToString("D");
                ws.Cells[r, 4].Value = e.ConstructionCode;
                ws.Cells[r, 5].Value = e.Sub1Name;
                ws.Cells[r, 6].Value = e.Sub2Name;
                ws.Cells[r, 7].Value = e.FloorId;
                ws.Cells[r, 8].Value = e.DemandSlpm;
                ws.Cells[r, 9].Value = e.PocCount;
                r++;
            }
        }

        private static void WriteDemand(ExcelPackage package, UtilityWorkbenchReport report)
        {
            var ws = package.Workbook.Worksheets.Add("수요산출");
            Headers(ws, "Object Name", "Tag", "층", "UT", "설비POC", "설비Size", "수요SLPM");
            int r = 2;
            foreach (var l in report?.DemandLines ?? new List<WorkbenchDemandLine>())
            {
                ws.Cells[r, 1].Value = l.ObjectName;
                ws.Cells[r, 2].Value = l.Tag;
                ws.Cells[r, 3].Value = l.FloorId;
                ws.Cells[r, 4].Value = l.Utility;
                ws.Cells[r, 5].Value = l.EquipPocName;
                ws.Cells[r, 6].Value = l.EquipSize;
                ws.Cells[r, 7].Value = l.DemandSlpm;
                r++;
            }
        }

        private static void WriteFloors(ExcelPackage package, UtilityWorkbenchReport report)
        {
            var ws = package.Workbook.Worksheets.Add("층별균형");
            Headers(ws, "층", "설비수", "POC수량", "UT수량", "수요량", "만족율%", "노즐공급SLPM", "부족SLPM", "지정노즐", "Simulation", "상태");
            int r = 2;
            foreach (var f in report?.Floors ?? new List<WorkbenchFloorSummary>())
            {
                bool empty = f.EquipmentCount <= 0;
                ws.Cells[r, 1].Value = f.FloorId;
                ws.Cells[r, 2].Value = empty ? (object)"-" : f.EquipmentCount;
                ws.Cells[r, 3].Value = empty ? (object)"-" : f.PocCount;
                ws.Cells[r, 4].Value = empty ? (object)"-" : f.UtCount;
                ws.Cells[r, 5].Value = empty ? (object)"-" : f.DemandSlpm;
                ws.Cells[r, 6].Value = empty ? (object)"-" : f.SatisfactionRatePct;
                ws.Cells[r, 7].Value = empty ? (object)"-" : f.BdiSupplySlpm;
                ws.Cells[r, 8].Value = empty ? (object)"-" : f.DeficitSupplySlpm;
                ws.Cells[r, 9].Value = empty ? (object)"-" : f.PlacedNozzleCount;
                ws.Cells[r, 10].Value = empty ? (object)"-" : f.BetterNozzleCount;
                ws.Cells[r, 11].Value = empty ? (object)"-" : f.StatusText;
                r++;
            }
        }

        private static void WriteUtilities(ExcelPackage package, UtilityWorkbenchReport report)
        {
            var ws = package.Workbook.Worksheets.Add("층xUT");
            Headers(ws,
                "설비POC UT", "Mapping UT", "층", "설비POC수량", "상태",
                "지정노즐수량", "수요SLPM", "노즐SLPM", "만족율%", "spare 노즐 수");
            int r = 2;
            foreach (var u in report?.Utilities ?? new List<WorkbenchUtilityRow>())
            {
                ws.Cells[r, 1].Value = u.Utility;
                ws.Cells[r, 2].Value = u.MappedUtilities;
                ws.Cells[r, 3].Value = u.FloorId;
                ws.Cells[r, 4].Value = u.EquipPocCount;
                ws.Cells[r, 5].Value = u.StatusText;
                ws.Cells[r, 6].Value = u.PlacedNozzleCount;
                ws.Cells[r, 7].Value = u.DemandSlpm;
                ws.Cells[r, 8].Value = u.AssignedNozzleSlpm;
                ws.Cells[r, 9].Value = u.AssignedSatPct;
                ws.Cells[r, 10].Value = u.SpareBdiNozzleCount;
                r++;
            }
        }

        private static void WriteAssignments(ExcelPackage package, UtilityWorkbenchReport report)
        {
            var ws = package.Workbook.Worksheets.Add("설비POC노즐할당");
            Headers(ws,
                "층", "오브젝트 이름", "설비 InstanceId", "UT", "POC Name", "설비POC InstanceId", "POC Size",
                "노즐맵핑", "노즐 InstanceId", "노즐POC InstanceId", "노즐 Size", "노즐 번호",
                "수요 SLPM", "공급 SLPM", "노즐 BDI", "직선거리", "상태");
            var list = (report?.Assignments ?? new List<WorkbenchAssignmentRow>())
                .OrderBy(a => a.ObjectName ?? "", StringComparer.OrdinalIgnoreCase)
                .ThenBy(a => a.Tag ?? "", StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(a => a.UtMapped && a.NozzlePocId != Guid.Empty) // 동일 오브젝트 내 맵핑 O 우선
                .ThenBy(a => a.Utility ?? "", StringComparer.OrdinalIgnoreCase)
                .ThenBy(a => a.EquipPocId)
                .ToList();
            int r = 2;
            foreach (var a in list)
            {
                bool mapped = a.UtMapped && a.NozzlePocId != Guid.Empty;
                ws.Cells[r, 1].Value = a.FloorId;
                ws.Cells[r, 2].Value = a.ObjectName;
                ws.Cells[r, 3].Value = a.EquipmentId == Guid.Empty ? "" : a.EquipmentId.ToString("D");
                ws.Cells[r, 4].Value = a.Utility;
                ws.Cells[r, 5].Value = a.EquipPocName;
                ws.Cells[r, 6].Value = a.EquipPocId == Guid.Empty ? "" : a.EquipPocId.ToString("D");
                ws.Cells[r, 7].Value = a.EquipSize;
                ws.Cells[r, 8].Value = mapped ? "O" : "X";
                ws.Cells[r, 9].Value = a.NozzleOwnerId == Guid.Empty ? "" : a.NozzleOwnerId.ToString("D");
                ws.Cells[r, 10].Value = a.NozzlePocId == Guid.Empty ? "" : a.NozzlePocId.ToString("D");
                ws.Cells[r, 11].Value = a.NozzlePocId == Guid.Empty ? (object)"" : a.NozzleSize;
                ws.Cells[r, 12].Value = a.NozzleNumber ?? "";
                ws.Cells[r, 13].Value = a.EquipSlpm;
                ws.Cells[r, 14].Value = a.NozzlePocId == Guid.Empty ? (object)"" : a.NozzleSlpm;
                ws.Cells[r, 15].Value = a.NozzleBdi ?? "";
                ws.Cells[r, 16].Value = a.NozzlePocId == Guid.Empty ? (object)"" : a.DistanceM;
                ws.Cells[r, 17].Value = WorkbenchAnalysisSupport.AssignStatusLabel(a.Status);
                r++;
            }
        }

        private static void WriteDeficits(ExcelPackage package, UtilityWorkbenchReport report)
        {
            var ws = package.Workbook.Worksheets.Add("부족");
            Headers(ws, "층", "UT", "수요SLPM", "가용Spare", "부족SLPM", "만족율%", "영향설비수", "후보상태", "후보수");
            int r = 2;
            foreach (var d in report?.Deficits ?? new List<WorkbenchDeficitItem>())
            {
                ws.Cells[r, 1].Value = d.FloorId;
                ws.Cells[r, 2].Value = d.Utility;
                ws.Cells[r, 3].Value = d.DemandSlpm;
                ws.Cells[r, 4].Value = d.AvailableSpareSlpm;
                ws.Cells[r, 5].Value = d.DeficitSlpm;
                ws.Cells[r, 6].Value = d.SatisfactionRatePct;
                ws.Cells[r, 7].Value = d.AffectedEquipmentCount;
                ws.Cells[r, 8].Value = d.RecommendationStatus;
                ws.Cells[r, 9].Value = d.Recommendations != null ? d.Recommendations.Count : 0;
                r++;
            }
        }
    }
}
