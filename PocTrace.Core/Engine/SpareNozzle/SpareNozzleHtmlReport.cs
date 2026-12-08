using System;
using System.Globalization;
using System.Text;

namespace PocTrace.Core.Engine.SpareNozzle
{
    public static class SpareNozzleHtmlReport
    {
        public static string Build(SpareNozzleMatchReport report)
        {
            var sb = new StringBuilder(32 * 1024);
            sb.Append("<!DOCTYPE html><html lang=\"ko\"><head><meta charset=\"utf-8\"/>");
            sb.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"/>");
            sb.Append("<title>Spare Nozzle</title><style>");
            sb.Append("body{font-family:-apple-system,BlinkMacSystemFont,'Segoe UI','Malgun Gothic',sans-serif;margin:20px;background:#f4f4f6;color:#1c1c1e;}");
            sb.Append("h1{font-size:22px;margin:0 0 8px;} .meta{color:#6e6e73;font-size:13px;margin-bottom:16px;}");
            sb.Append("table{border-collapse:collapse;width:100%;background:#fff;margin:12px 0 24px;}");
            sb.Append("th,td{border:1px solid #e4e0d8;padding:6px 8px;font-size:13px;} th{background:#e7f3f1;text-align:left;}");
            sb.Append("tr.skip{color:#8e8e93;} tr.fail{color:#c0504d;} tr.ok{color:#1c1c1e;}");
            sb.Append("canvas{width:100%;max-width:1100px;height:auto;background:#fff;border-radius:12px;display:block;margin:12px 0;}");
            sb.Append(".note{font-size:12px;color:#6e6e73;} details{margin:8px 0 20px;}");
            sb.Append("</style></head><body>");
            sb.Append("<h1>Spare 노즐 매칭</h1>");
            sb.Append("<div class=\"meta\">");
            sb.Append(Esc(report != null ? report.DbName : ""));
            sb.Append(" · ");
            sb.Append(Esc(report != null ? report.LookupKind : ""));
            sb.Append("=");
            sb.Append(Esc(report != null ? report.InputKey : ""));
            sb.Append(" · Matched ");
            sb.Append(report != null ? report.MatchedCount : 0);
            sb.Append(" / Skip ");
            sb.Append(report != null ? report.SkippedCount : 0);
            sb.Append(" / Unmatched ");
            sb.Append(report != null ? report.UnmatchedCount : 0);
            sb.Append("</div>");

            sb.Append("<p class=\"note\">표가 기본입니다. 3D canvas는 아래에서 펼칩니다.</p>");
            sb.Append("<table><thead><tr>");
            string[] heads = { "Status", "Reason", "Eqp", "UT", "Dist(m)", "Score", "Nozzle", "ConnTag", "Size" };
            for (int i = 0; i < heads.Length; i++)
                sb.Append("<th>").Append(heads[i]).Append("</th>");
            sb.Append("</tr></thead><tbody>");

            var scene = new StringBuilder();
            scene.Append("[");
            bool first = true;
            if (report != null && report.Rows != null)
            {
                for (int i = 0; i < report.Rows.Count; i++)
                {
                    var r = report.Rows[i];
                    string cls = r.Status == SpareMatchStatus.Matched ? "ok"
                        : (r.Status == SpareMatchStatus.Skipped || r.GrayExcluded ? "skip" : "fail");
                    sb.Append("<tr class=\"").Append(cls).Append("\">");
                    sb.Append("<td>").Append(Esc(r.StatusText)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.ExcludeReason)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.EquipmentTag)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.UtilityName)).Append("</td>");
                    sb.Append("<td>").Append(r.Status == SpareMatchStatus.Matched
                        ? r.DistanceM.ToString("0.000", CultureInfo.InvariantCulture) : "").Append("</td>");
                    sb.Append("<td>").Append(r.Status == SpareMatchStatus.Matched ? r.Score.ToString() : "").Append("</td>");
                    sb.Append("<td>").Append(Esc(r.NozzleTag ?? r.NozzleName)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.NozzleConnTag)).Append("</td>");
                    sb.Append("<td>").Append(r.EquipSize.ToString(CultureInfo.InvariantCulture))
                        .Append("→").Append(r.NozzleSize.ToString(CultureInfo.InvariantCulture)).Append("</td>");
                    sb.Append("</tr>");

                    if (r.Status == SpareMatchStatus.Matched || r.GrayExcluded)
                    {
                        if (!first) scene.Append(",");
                        first = false;
                        scene.Append("{");
                        scene.Append("\"s\":\"").Append(r.Status == SpareMatchStatus.Matched ? "m" : "g").Append("\",");
                        scene.Append("\"ex\":").Append(Num(r.EquipX)).Append(",\"ey\":").Append(Num(r.EquipY)).Append(",\"ez\":").Append(Num(r.EquipZ)).Append(",");
                        scene.Append("\"nx\":").Append(Num(r.NozzleX)).Append(",\"ny\":").Append(Num(r.NozzleY)).Append(",\"nz\":").Append(Num(r.NozzleZ)).Append(",");
                        scene.Append("\"et\":\"").Append(Js(r.EquipmentTag)).Append("\",\"nt\":\"").Append(Js(r.NozzleTag ?? r.NozzleName)).Append("\"");
                        scene.Append("}");
                    }
                }
            }
            scene.Append("]");
            sb.Append("</tbody></table>");

            sb.Append("<details><summary>3D canvas (설비·노즐·거리, 제외 POC 회색)</summary>");
            sb.Append("<canvas id=\"c\" width=\"1100\" height=\"640\"></canvas>");
            sb.Append("<script>(function(){");
            sb.Append("var pts=").Append(scene).Append(";");
            sb.Append("var cv=document.getElementById('c'); if(!cv||!pts.length) return;");
            sb.Append("var ctx=cv.getContext('2d');");
            sb.Append("var yaw=0.6,pitch=0.35,drag=false,lx=0,ly=0;");
            sb.Append("function proj(x,y,z){var cy=Math.cos(yaw),sy=Math.sin(yaw),cp=Math.cos(pitch),sp=Math.sin(pitch);");
            sb.Append("var x1=x*cy+z*sy,z1=-x*sy+z*cy,y1=y*cp-z1*sp,z2=y*sp+z1*cp;");
            sb.Append("return {x:550+x1*0.02,y:320-y1*0.02};}");
            sb.Append("function bounds(){var m={minX:1e99,minY:1e99,minZ:1e99,maxX:-1e99,maxY:-1e99,maxZ:-1e99};");
            sb.Append("for(var i=0;i<pts.length;i++){var p=pts[i];");
            sb.Append("m.minX=Math.min(m.minX,p.ex,p.nx);m.maxX=Math.max(m.maxX,p.ex,p.nx);");
            sb.Append("m.minY=Math.min(m.minY,p.ey,p.ny);m.maxY=Math.max(m.maxY,p.ey,p.ny);");
            sb.Append("m.minZ=Math.min(m.minZ,p.ez,p.nz);m.maxZ=Math.max(m.maxZ,p.ez,p.nz);}return m;}");
            sb.Append("function draw(){ctx.clearRect(0,0,cv.width,cv.height);var b=bounds();");
            sb.Append("var cx=(b.minX+b.maxX)/2,cy=(b.minY+b.maxY)/2,cz=(b.minZ+b.maxZ)/2;");
            sb.Append("var span=Math.max(b.maxX-b.minX,b.maxY-b.minY,b.maxZ-b.minZ,1);");
            sb.Append("function P(x,y,z){return proj((x-cx)/span*20000,(y-cy)/span*20000,(z-cz)/span*20000);}");
            sb.Append("for(var i=0;i<pts.length;i++){var p=pts[i],a=P(p.ex,p.ey,p.ez),n=P(p.nx,p.ny,p.nz);");
            sb.Append("ctx.strokeStyle=p.s==='g'?'#b0b0b5':'#0a84ff';ctx.beginPath();ctx.moveTo(a.x,a.y);ctx.lineTo(n.x,n.y);ctx.stroke();");
            sb.Append("ctx.fillStyle=p.s==='g'?'#8e8e93':'#34c759';ctx.beginPath();ctx.arc(a.x,a.y,5,0,6.3);ctx.fill();");
            sb.Append("ctx.fillStyle=p.s==='g'?'#aeaeb2':'#ff9f0a';ctx.beginPath();ctx.arc(n.x,n.y,5,0,6.3);ctx.fill();}");
            sb.Append("}");
            sb.Append("cv.onmousedown=function(e){drag=true;lx=e.clientX;ly=e.clientY;};");
            sb.Append("window.onmouseup=function(){drag=false;};");
            sb.Append("window.onmousemove=function(e){if(!drag)return;yaw+=(e.clientX-lx)*0.01;pitch+=(e.clientY-ly)*0.01;lx=e.clientX;ly=e.clientY;draw();};");
            sb.Append("draw();");
            sb.Append("})();</script></details>");
            sb.Append("</body></html>");
            return sb.ToString();
        }

        private static string Num(double v)
        {
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s))
                return "";
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        private static string Js(string s)
        {
            if (string.IsNullOrEmpty(s))
                return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " ");
        }
    }
}
