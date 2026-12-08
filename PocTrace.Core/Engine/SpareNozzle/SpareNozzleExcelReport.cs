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
                var ws = package.Workbook.Worksheets.Add("SpareNozzle");
                string[] headers =
                {
                    "Status", "ExcludeReason", "EqpTag", "ConstructionCode", "Sub1",
                    "EquipPocId", "UT", "UTGroup", "EquipSize",
                    "EquipX", "EquipY", "EquipZ",
                    "NozzleTag", "NozzleName", "NozzleConnTag", "NozzleSize",
                    "NozzleX", "NozzleY", "NozzleZ",
                    "DistanceM", "Score", "SlaExceeded", "CapacitySlots", "CapacityUsedAfter"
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
                        ws.Cells[row, col++].Value = r.StatusText;
                        ws.Cells[row, col++].Value = r.ExcludeReason;
                        ws.Cells[row, col++].Value = r.EquipmentTag;
                        ws.Cells[row, col++].Value = r.ConstructionCode;
                        ws.Cells[row, col++].Value = r.Sub1Name;
                        ws.Cells[row, col++].Value = r.EquipPocId == System.Guid.Empty
                            ? ""
                            : r.EquipPocId.ToString();
                        ws.Cells[row, col++].Value = r.UtilityName;
                        ws.Cells[row, col++].Value = r.UtilityGroupName;
                        ws.Cells[row, col++].Value = r.EquipSize;
                        ws.Cells[row, col++].Value = r.EquipX;
                        ws.Cells[row, col++].Value = r.EquipY;
                        ws.Cells[row, col++].Value = r.EquipZ;
                        ws.Cells[row, col++].Value = r.NozzleTag;
                        ws.Cells[row, col++].Value = r.NozzleName;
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

                var summary = package.Workbook.Worksheets.Add("Summary");
                summary.Cells[1, 1].Value = "Db";
                summary.Cells[1, 2].Value = report != null ? report.DbName : "";
                summary.Cells[2, 1].Value = "Key";
                summary.Cells[2, 2].Value = report != null ? report.InputKey : "";
                summary.Cells[3, 1].Value = "Matched";
                summary.Cells[3, 2].Value = report != null ? report.MatchedCount : 0;
                summary.Cells[4, 1].Value = "Skipped";
                summary.Cells[4, 2].Value = report != null ? report.SkippedCount : 0;
                summary.Cells[5, 1].Value = "Unmatched";
                summary.Cells[5, 2].Value = report != null ? report.UnmatchedCount : 0;
                summary.Cells[6, 1].Value = "SlaExceeded";
                summary.Cells[6, 2].Value = report != null ? report.SlaExceededCount : 0;
                summary.Cells[7, 1].Value = "RadiusMm";
                summary.Cells[7, 2].Value = report != null ? report.RadiusMm : 0;
                summary.Cells[1, 1, 7, 1].Style.Font.Bold = true;

                if (ws.Dimension != null)
                    ws.Cells[ws.Dimension.Address].AutoFitColumns();
                return package.GetAsByteArray();
            }
        }

        public static void Save(string path, SpareNozzleMatchReport report)
        {
            byte[] bytes = Build(report);
            File.WriteAllBytes(path, bytes);
        }
    }
}
