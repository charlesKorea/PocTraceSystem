using System.Drawing;
using System.IO;
using OfficeOpenXml;
using OfficeOpenXml.Style;

namespace PocTrace.Core.Engine.Reporting
{
    /// <summary>x2_m Pipe 배치 업로드용 Excel 양식 (헤더 + 입력 5행 테두리).</summary>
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

                // 헤더 + 아래 입력 5행 테두리
                var box = ws.Cells[1, 1, 6, headers.Length];
                box.Style.Border.Top.Style = ExcelBorderStyle.Thin;
                box.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;
                box.Style.Border.Left.Style = ExcelBorderStyle.Thin;
                box.Style.Border.Right.Style = ExcelBorderStyle.Thin;
                box.Style.Border.Top.Color.SetColor(Color.Black);
                box.Style.Border.Bottom.Color.SetColor(Color.Black);
                box.Style.Border.Left.Color.SetColor(Color.Black);
                box.Style.Border.Right.Color.SetColor(Color.Black);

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
