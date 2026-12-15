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
                var ws = package.Workbook.Worksheets.Add("NozzleMatching");
                string[] headers =
                {
                    "상태", "사유", "설비Tag", "설비Name", "건설코드", "Subdivision1", "Subdivision2", "설비NumericId",
                    "설비POC", "UT", "UTGroup", "설비POC_Size",
                    "설비POC_X", "설비POC_Y", "설비POC_Z",
                    "설비삽입점_X", "설비삽입점_Y", "설비삽입점_Z",
                    "노즐Tag", "노즐Name", "노즐PocInstanceId", "노즐NumericId", "ConnTag", "노즐Size",
                    "노즐X", "노즐Y", "노즐Z",
                    "거리(m)", "점수", "SLA초과", "BDI매칭", "노즐BDI건설코드",
                    "더나은조건", "대안노즐", "대안PocId", "대안Size", "대안거리(m)", "대안BDI",
                    "설비SLPM", "노즐SLPM", "여유율", "유량NG",
                    "용량슬롯", "용량사용"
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
                        // 제외(Skipped) 행은 Excel에도 넣지 않음
                        if (r.Status == SpareMatchStatus.Skipped || r.GrayExcluded)
                            continue;
                        int col = 1;
                        ws.Cells[row, col++].Value = string.IsNullOrEmpty(r.StatusTextKo) ? r.StatusText : r.StatusTextKo;
                        ws.Cells[row, col++].Value = string.IsNullOrEmpty(r.ExcludeReasonKo) ? r.ExcludeReason : r.ExcludeReasonKo;
                        ws.Cells[row, col++].Value = r.EquipmentTag;
                        ws.Cells[row, col++].Value = r.EquipmentName;
                        ws.Cells[row, col++].Value = r.ConstructionCode;
                        ws.Cells[row, col++].Value = r.Sub1Name;
                        ws.Cells[row, col++].Value = r.Sub2Name;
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
                        ws.Cells[row, col++].Value = r.NozzlePocId == System.Guid.Empty
                            ? ""
                            : r.NozzlePocId.ToString();
                        ws.Cells[row, col++].Value = r.NozzleNumericId == 0 ? "" : (object)r.NozzleNumericId;
                        ws.Cells[row, col++].Value = r.NozzleConnTag;
                        ws.Cells[row, col++].Value = r.NozzleSize;
                        ws.Cells[row, col++].Value = r.NozzleX;
                        ws.Cells[row, col++].Value = r.NozzleY;
                        ws.Cells[row, col++].Value = r.NozzleZ;
                        ws.Cells[row, col++].Value = System.Math.Round(r.DistanceM, 3);
                        ws.Cells[row, col++].Value = r.Score;
                        ws.Cells[row, col++].Value = r.SlaExceeded ? "Y" : "";
                        ws.Cells[row, col++].Value = r.BdiMatched ? "Y" : "";
                        ws.Cells[row, col++].Value = r.NozzleBdiConstructionCode;
                        ws.Cells[row, col++].Value = r.BetterAltAvailable ? "Y" : "";
                        ws.Cells[row, col++].Value = r.BetterAltNozzleName ?? r.BetterAltNozzleTag;
                        ws.Cells[row, col++].Value = r.BetterAltNozzlePocId == System.Guid.Empty
                            ? ""
                            : r.BetterAltNozzlePocId.ToString();
                        ws.Cells[row, col++].Value = r.BetterAltAvailable ? (object)r.BetterAltNozzleSize : "";
                        ws.Cells[row, col++].Value = r.BetterAltAvailable
                            ? (object)System.Math.Round(r.BetterAltDistanceM, 3)
                            : "";
                        ws.Cells[row, col++].Value = r.BetterAltNozzleBdi;
                        ws.Cells[row, col++].Value = r.EquipSlpm < 0 ? "" : (object)r.EquipSlpm;
                        ws.Cells[row, col++].Value = r.NozzleSlpm < 0 ? "" : (object)r.NozzleSlpm;
                        ws.Cells[row, col++].Value = r.FlowMargin;
                        ws.Cells[row, col++].Value = r.FlowNg ? "유량NG" : "";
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

        public static byte[] BuildHeatmap(SpareHeatmapReport report)
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using (var package = new ExcelPackage())
            {
                var ut = package.Workbook.Worksheets.Add("UT");
                string[] utHeaders = { "UT", "노즐수", "SizeΣ" };
                for (int c = 0; c < utHeaders.Length; c++)
                {
                    ut.Cells[1, c + 1].Value = utHeaders[c];
                    ut.Cells[1, c + 1].Style.Font.Bold = true;
                    ut.Cells[1, c + 1].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;
                }
                int row = 2;
                if (report != null && report.ByUtility != null)
                {
                    for (int i = 0; i < report.ByUtility.Count; i++)
                    {
                        var u = report.ByUtility[i];
                        ut.Cells[row, 1].Value = u.UtilityName;
                        ut.Cells[row, 2].Value = u.NozzleCount;
                        ut.Cells[row, 3].Value = u.CapacitySizeSum;
                        ut.Cells[row, 1, row, 3].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;
                        row++;
                    }
                }

                var ug = package.Workbook.Worksheets.Add("UTGroup");
                string[] ugHeaders = { "UTGroup", "노즐수", "SizeΣ" };
                for (int c = 0; c < ugHeaders.Length; c++)
                {
                    ug.Cells[1, c + 1].Value = ugHeaders[c];
                    ug.Cells[1, c + 1].Style.Font.Bold = true;
                    ug.Cells[1, c + 1].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;
                }
                row = 2;
                if (report != null && report.ByUtilityGroup != null)
                {
                    for (int i = 0; i < report.ByUtilityGroup.Count; i++)
                    {
                        var g = report.ByUtilityGroup[i];
                        ug.Cells[row, 1].Value = g.UtilityGroupName;
                        ug.Cells[row, 2].Value = g.NozzleCount;
                        ug.Cells[row, 3].Value = g.CapacitySizeSum;
                        ug.Cells[row, 1, row, 3].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;
                        row++;
                    }
                }

                var tiles = package.Workbook.Worksheets.Add("Tiles");
                string[] tileHeaders = { "TX", "TY", "UT", "UTGroup", "노즐수", "SizeΣ", "CX", "CY" };
                for (int c = 0; c < tileHeaders.Length; c++)
                {
                    tiles.Cells[1, c + 1].Value = tileHeaders[c];
                    tiles.Cells[1, c + 1].Style.Font.Bold = true;
                    tiles.Cells[1, c + 1].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;
                }
                row = 2;
                if (report != null && report.Tiles != null)
                {
                    for (int i = 0; i < report.Tiles.Count; i++)
                    {
                        var t = report.Tiles[i];
                        tiles.Cells[row, 1].Value = t.Tx;
                        tiles.Cells[row, 2].Value = t.Ty;
                        tiles.Cells[row, 3].Value = t.UtilityName;
                        tiles.Cells[row, 4].Value = t.UtilityGroupName;
                        tiles.Cells[row, 5].Value = t.NozzleCount;
                        tiles.Cells[row, 6].Value = t.CapacitySizeSum;
                        tiles.Cells[row, 7].Value = t.CenterX;
                        tiles.Cells[row, 8].Value = t.CenterY;
                        tiles.Cells[row, 1, row, 8].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;
                        row++;
                    }
                }

                var spaces = package.Workbook.Worksheets.Add("Spaces");
                string[] spaceHeaders = { "space_name", "position_x", "position_y", "position_z", "size_x", "size_y", "size_z" };
                for (int c = 0; c < spaceHeaders.Length; c++)
                {
                    spaces.Cells[1, c + 1].Value = spaceHeaders[c];
                    spaces.Cells[1, c + 1].Style.Font.Bold = true;
                    spaces.Cells[1, c + 1].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;
                }
                row = 2;
                if (report != null && report.Spaces != null)
                {
                    for (int i = 0; i < report.Spaces.Count; i++)
                    {
                        var s = report.Spaces[i];
                        spaces.Cells[row, 1].Value = s.SpaceName;
                        spaces.Cells[row, 2].Value = s.PositionX;
                        spaces.Cells[row, 3].Value = s.PositionY;
                        spaces.Cells[row, 4].Value = s.PositionZ;
                        spaces.Cells[row, 5].Value = s.SizeX;
                        spaces.Cells[row, 6].Value = s.SizeY;
                        spaces.Cells[row, 7].Value = s.SizeZ;
                        spaces.Cells[row, 1, row, 7].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;
                        row++;
                    }
                }

                if (ut.Dimension != null) ut.Cells[ut.Dimension.Address].AutoFitColumns();
                if (ug.Dimension != null) ug.Cells[ug.Dimension.Address].AutoFitColumns();
                if (tiles.Dimension != null) tiles.Cells[tiles.Dimension.Address].AutoFitColumns();
                if (spaces.Dimension != null) spaces.Cells[spaces.Dimension.Address].AutoFitColumns();
                return package.GetAsByteArray();
            }
        }
    }
}
