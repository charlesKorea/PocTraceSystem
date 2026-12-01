using System;
using System.Drawing;
using System.Text.RegularExpressions;
using OfficeOpenXml;
using OfficeOpenXml.Style;

namespace PocTrace.Core.Engine.Reporting
{
    /// <summary>
    /// 추적 결과 엑셀 공통 모양. 표마다 검정 얇은 테두리를 두르고, 수량과 길이는 천 단위 콤마를 쓴다.
    /// 헤더에 Id, GUID, Code, No가 들어간 열은 식별자라 콤마를 넣지 않는다.
    /// </summary>
    public static class ExcelLook
    {
        public static readonly Color BandGray = Color.FromArgb(0xD9, 0xD9, 0xD9);
        public static readonly Color OkGreen = Color.FromArgb(0x2E, 0x7D, 0x32);
        public static readonly Color ErrorRed = Color.FromArgb(0xC0, 0x50, 0x4D);
        public static readonly Color Apricot = Color.FromArgb(0xF0, 0x8A, 0x5D);

        private static readonly Regex IdHeader = new Regex(
            @"(\bid\b|guid|instance\s*id|\bcode\b|qcode|pocno|\bno\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>top 행은 헤더다. 테두리와 숫자 서식을 같이 건다.</summary>
        public static void Table(ExcelWorksheet ws, int top, int left, int bottom, int right)
        {
            if (ws == null || bottom < top || right < left)
                return;
            Border(ws.Cells[top, left, bottom, right]);
            if (bottom <= top)
                return;
            for (int c = left; c <= right; c++)
            {
                string header = Convert.ToString(ws.Cells[top, c].Value) ?? "";
                if (IdHeader.IsMatch(header))
                    continue;
                string format = ColumnFormat(ws, top + 1, bottom, c);
                if (format != null)
                    ws.Cells[top + 1, c, bottom, c].Style.Numberformat.Format = format;
            }
        }

        public static void Border(ExcelRange range)
        {
            if (range == null)
                return;
            var border = range.Style.Border;
            border.Top.Style = ExcelBorderStyle.Thin;
            border.Bottom.Style = ExcelBorderStyle.Thin;
            border.Left.Style = ExcelBorderStyle.Thin;
            border.Right.Style = ExcelBorderStyle.Thin;
            border.Top.Color.SetColor(Color.Black);
            border.Bottom.Color.SetColor(Color.Black);
            border.Left.Color.SetColor(Color.Black);
            border.Right.Color.SetColor(Color.Black);
        }

        /// <summary>정수만 있으면 #,##0, 실수가 하나라도 있으면 #,##0.0. 숫자가 없으면 null.</summary>
        private static string ColumnFormat(ExcelWorksheet ws, int fromRow, int toRow, int col)
        {
            bool any = false;
            for (int r = fromRow; r <= toRow; r++)
            {
                object value = ws.Cells[r, col].Value;
                if (value is double || value is float || value is decimal)
                    return "#,##0.0";
                if (value is int || value is long || value is short)
                    any = true;
            }
            return any ? "#,##0" : null;
        }
    }
}
