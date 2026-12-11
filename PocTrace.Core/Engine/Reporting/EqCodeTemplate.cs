using System.IO;
using OfficeOpenXml;

namespace PocTrace.Core.Engine.Reporting
{
    /// <summary>x2_m Pipe 배치 업로드용 Excel 양식 (헤더만).</summary>
    public static class EqCodeTemplate
    {
        public static byte[] BuildX2mBytes()
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using (var package = new ExcelPackage())
            {
                var ws = package.Workbook.Worksheets.Add("eq");
                string[] headers =
                {
                    "eq code",
                    "大分类",
                    "小分类",
                    "건설CODE",
                    "设计社",
                    "设备搬入日",
                    "出图需求日"
                };
                for (int i = 0; i < headers.Length; i++)
                    ws.Cells[1, i + 1].Value = headers[i];
                ws.Cells[1, 1, 1, headers.Length].Style.Font.Bold = true;
                ws.Cells.AutoFitColumns();
                return package.GetAsByteArray();
            }
        }

        public static void SaveX2m(string path)
        {
            File.WriteAllBytes(path, BuildX2mBytes());
        }
    }
}
