using System.IO;
using OfficeOpenXml;

namespace PocTrace.Core.Engine.SpareNozzle
{
    public static class SpareNozzleExcelReport
    {
        public static byte[] Build(SpareNozzleMatchReport report)
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using (var package = new ExcelPackage())
            {
                var ws = package.Workbook.Worksheets.Add("노즐매칭");
                string[] headers =
                {
                    "상태", "사유", "설비Tag", "설비Name", "건설코드", "Sub1", "설비NumericId",
                    "설비POC", "UT", "UTGroup", "설비POC_Size",
                    "설비POC_X", "설비POC_Y", "설비POC_Z",
                    "설비삽입점_X", "설비삽입점_Y", "설비삽입점_Z",
                    "노즐Tag", "노즐Name", "노즐NumericId", "ConnTag", "노즐Size",
                    "노즐X", "노즐Y", "노즐Z",
                    "거리(m)", "점수", "SLA초과", "용량슬롯", "용량사용"
                };
                for (int c = 0; c < headers.Length; c++)
                {
                    ws.Cells[1, c + 1].Value = headers[c];
                    ws.Cells[1, c + 1].Style.Font.Bold = true;
                }

                int row = 2;
                if (report != null && report.Rows != null)
                {
                    for (int i = 0; i < report.Rows.Count; i++)
                    {
                        var r = report.Rows[i];
                        int col = 1;
                        ws.Cells[row, col++].Value = string.IsNullOrEmpty(r.StatusTextKo) ? r.StatusText : r.StatusTextKo;
                        ws.Cells[row, col++].Value = string.IsNullOrEmpty(r.ExcludeReasonKo) ? r.ExcludeReason : r.ExcludeReasonKo;
                        ws.Cells[row, col++].Value = r.EquipmentTag;
                        ws.Cells[row, col++].Value = r.EquipmentName;
                        ws.Cells[row, col++].Value = r.ConstructionCode;
                        ws.Cells[row, col++].Value = r.Sub1Name;
                        ws.Cells[row, col++].Value = r.EquipmentNumericId == 0 ? "" : (object)r.EquipmentNumericId;
                        ws.Cells[row, col++].Value = r.EquipPocName;
                        ws.Cells[row, col++].Value = r.UtilityName;
                        ws.Cells[row, col++].Value = r.UtilityGroupName;
                        ws.Cells[row, col++].Value = r.EquipSize;
                        ws.Cells[row, col++].Value = r.EquipX;
                        ws.Cells[row, col++].Value = r.EquipY;
                        ws.Cells[row, col++].Value = r.EquipZ;
                        ws.Cells[row, col++].Value = r.EquipNodeX;
                        ws.Cells[row, col++].Value = r.EquipNodeY;
                        ws.Cells[row, col++].Value = r.EquipNodeZ;
                        ws.Cells[row, col++].Value = r.NozzleTag;
                        ws.Cells[row, col++].Value = r.NozzleName;
                        ws.Cells[row, col++].Value = r.NozzleNumericId == 0 ? "" : (object)r.NozzleNumericId;
                        ws.Cells[row, col++].Value = r.NozzleConnTag;
                        ws.Cells[row, col++].Value = r.NozzleSize;
                        ws.Cells[row, col++].Value = r.NozzleX;
                        ws.Cells[row, col++].Value = r.NozzleY;
                        ws.Cells[row, col++].Value = r.NozzleZ;
                        ws.Cells[row, col++].Value = System.Math.Round(r.DistanceM, 3);
                        ws.Cells[row, col++].Value = r.Score;
                        ws.Cells[row, col++].Value = r.SlaExceeded ? "Y" : "";
                        ws.Cells[row, col++].Value = r.CapacitySlots;
                        ws.Cells[row, col++].Value = r.CapacityUsedAfter;
                        if (r.GrayExcluded)
                            ws.Cells[row, 1, row, headers.Length].Style.Font.Color.SetColor(System.Drawing.Color.Gray);
                        else if (r.Status == SpareMatchStatus.Unmatched)
                            ws.Cells[row, 1, row, headers.Length].Style.Font.Color.SetColor(System.Drawing.Color.FromArgb(0xC0, 0x50, 0x4D));
                        row++;
                    }
                }

                var summary = package.Workbook.Worksheets.Add("요약");
                summary.Cells[1, 1].Value = "Db";
                summary.Cells[1, 2].Value = report != null ? report.DbName : "";
                summary.Cells[2, 1].Value = "키";
                summary.Cells[2, 2].Value = report != null ? report.InputKey : "";
                summary.Cells[3, 1].Value = "매칭";
                summary.Cells[3, 2].Value = report != null ? report.MatchedCount : 0;
                summary.Cells[4, 1].Value = "제외";
                summary.Cells[4, 2].Value = report != null ? report.SkippedCount : 0;
                summary.Cells[5, 1].Value = "미매칭";
                summary.Cells[5, 2].Value = report != null ? report.UnmatchedCount : 0;
                summary.Cells[1, 1, 5, 1].Style.Font.Bold = true;
                if (ws.Dimension != null)
                    ws.Cells[ws.Dimension.Address].AutoFitColumns();
                return package.GetAsByteArray();
            }
        }

        public static void Save(string path, SpareNozzleMatchReport report)
        {
            File.WriteAllBytes(path, Build(report));
        }
    }
}
