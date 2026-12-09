using System.Globalization;
using System.Text;

namespace PocTrace.Core.Engine.SpareNozzle
{
    public static class SpareNozzleHtmlReport
    {
        public static string Build(SpareNozzleMatchReport report)
        {
            var sb = new StringBuilder(48 * 1024);
            sb.Append("<!DOCTYPE html><html lang=\"ko\"><head><meta charset=\"utf-8\"/>");
            sb.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"/>");
            sb.Append("<title>Nozzle Matching</title><style>");
            sb.Append("body{font-family:-apple-system,BlinkMacSystemFont,'Segoe UI','Malgun Gothic',sans-serif;margin:20px;background:#f4f4f6;color:#1c1c1e;}");
            sb.Append("h1{font-size:22px;margin:0 0 8px;} .meta{color:#6e6e73;font-size:13px;margin-bottom:12px;}");
            sb.Append("table{border-collapse:collapse;width:100%;background:#fff;margin:12px 0 20px;}");
            sb.Append("th,td{border:1px solid #e4e0d8;padding:6px 8px;font-size:12px;text-align:center;} th{background:#e7f3f1;position:sticky;top:0;}");
            sb.Append("tr.skip{color:#8e8e93;} tr.fail{color:#c0504d;}");
            sb.Append("canvas{width:100%;max-width:1100px;background:#fff;border-radius:12px;display:block;touch-action:none;}");
            sb.Append(".tools{display:flex;flex-wrap:wrap;gap:10px 16px;align-items:center;margin:8px 0 12px;font-size:13px;}");
            sb.Append(".note{font-size:12px;color:#6e6e73;}");
            sb.Append("</style></head><body>");
            sb.Append("<h1>Nozzle Matching</h1>");
            sb.Append("<div class=\"meta\">");
            sb.Append(Esc(report != null ? report.DbName : ""));
            sb.Append(" · ");
            sb.Append(Esc(report != null ? report.InputKey : ""));
            sb.Append(" · 매칭 ");
            sb.Append(report != null ? report.MatchedCount : 0);
            sb.Append(" / 제외 ");
            sb.Append(report != null ? report.SkippedCount : 0);
            sb.Append(" / 미매칭 ");
            sb.Append(report != null ? report.UnmatchedCount : 0);
            sb.Append(" / SLA초과 ");
            sb.Append(report != null ? report.SlaExceededCount : 0);
            sb.Append("</div>");

            sb.Append("<table><thead><tr>");
            string[] heads =
            {
                "상태", "사유", "설비Tag", "설비Name", "건설코드", "Subdivision1", "Subdivision2",
                "설비POC", "UT", "UT Group", "설비Size",
                "POC_XYZ", "노즐Name", "노즐Numeric", "노즐Size", "거리(m)", "점수", "SLA", "BDI", "노즐BDI"
            };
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
                    if (r.Status == SpareMatchStatus.Skipped || r.GrayExcluded)
                        continue;
                    string status = string.IsNullOrEmpty(r.StatusTextKo) ? r.StatusText : r.StatusTextKo;
                    string reason = string.IsNullOrEmpty(r.ExcludeReasonKo) ? r.ExcludeReason : r.ExcludeReasonKo;
                    string cls = r.Status == SpareMatchStatus.Matched
                        ? (r.SlaExceeded ? "fail" : "")
                        : "fail";
                    sb.Append("<tr class=\"").Append(cls).Append("\">");
                    sb.Append("<td>").Append(Esc(status)).Append("</td>");
                    sb.Append("<td>").Append(Esc(reason)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.EquipmentTag)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.EquipmentName)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.ConstructionCode)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.Sub1Name)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.Sub2Name)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.EquipPocName)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.UtilityName)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.UtilityGroupName)).Append("</td>");
                    sb.Append("<td>").Append(Num(r.EquipSize)).Append("</td>");
                    sb.Append("<td>").Append(Num(r.EquipX)).Append(", ").Append(Num(r.EquipY)).Append(", ").Append(Num(r.EquipZ)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.NozzleName)).Append("</td>");
                    sb.Append("<td>").Append(r.NozzleNumericId == 0 ? "" : r.NozzleNumericId.ToString(CultureInfo.InvariantCulture)).Append("</td>");
                    sb.Append("<td>").Append(r.Status == SpareMatchStatus.Matched ? Num(r.NozzleSize) : "").Append("</td>");
                    sb.Append("<td>").Append(r.Status == SpareMatchStatus.Matched ? r.DistanceM.ToString("0.000", CultureInfo.InvariantCulture) : "").Append("</td>");
                    sb.Append("<td>").Append(r.Status == SpareMatchStatus.Matched ? r.Score.ToString() : "").Append("</td>");
                    sb.Append("<td>").Append(r.Status == SpareMatchStatus.Matched && r.SlaExceeded ? "Y" : "").Append("</td>");
                    sb.Append("<td>").Append(r.Status == SpareMatchStatus.Matched && r.BdiMatched ? "Y" : "").Append("</td>");
                    sb.Append("<td>").Append(Esc(r.NozzleBdiConstructionCode)).Append("</td>");
                    sb.Append("</tr>");

                    if (r.Status == SpareMatchStatus.Matched)
                    {
                        if (!first) scene.Append(",");
                        first = false;
                        scene.Append("{");
                        scene.Append("\"s\":\"m\",");
                        scene.Append("\"ex\":").Append(Num(r.EquipX)).Append(",\"ey\":").Append(Num(r.EquipY)).Append(",\"ez\":").Append(Num(r.EquipZ)).Append(",");
                        scene.Append("\"nx\":").Append(Num(r.NozzleX)).Append(",\"ny\":").Append(Num(r.NozzleY)).Append(",\"nz\":").Append(Num(r.NozzleZ)).Append(",");
                        scene.Append("\"et\":\"").Append(Js(r.EquipmentTag)).Append("\",");
                        scene.Append("\"en\":\"").Append(Js(r.EquipmentName)).Append("\",");
                        scene.Append("\"ut\":\"").Append(Js(r.UtilityName)).Append("\",");
                        scene.Append("\"nt\":\"").Append(Js(r.NozzleName ?? r.NozzleTag)).Append("\",");
                        scene.Append("\"d\":").Append(r.DistanceM.ToString("0.###", CultureInfo.InvariantCulture));
                        scene.Append("}");
                    }
                }
            }
            scene.Append("]");
            sb.Append("</tbody></table>");

            var spacesJs = new StringBuilder();
            spacesJs.Append("[");
            bool firstSpace = true;
            if (report != null && report.Spaces != null)
            {
                for (int si = 0; si < report.Spaces.Count; si++)
                {
                    var z = report.Spaces[si];
                    if (z == null) continue;
                    if (!firstSpace) spacesJs.Append(",");
                    firstSpace = false;
                    spacesJs.Append("{\"n\":\"").Append(Js(z.SpaceName)).Append("\",");
                    spacesJs.Append("\"x\":").Append(Num(z.PositionX)).Append(",");
                    spacesJs.Append("\"y\":").Append(Num(z.PositionY)).Append(",");
                    spacesJs.Append("\"z\":").Append(Num(z.PositionZ)).Append(",");
                    spacesJs.Append("\"sx\":").Append(Num(z.SizeX)).Append(",");
                    spacesJs.Append("\"sy\":").Append(Num(z.SizeY)).Append(",");
                    spacesJs.Append("\"sz\":").Append(Num(z.SizeZ)).Append("}");
                }
            }
            spacesJs.Append("]");

            sb.Append("<div class=\"tools\">");
            sb.Append("<label><input type=\"checkbox\" id=\"lbEq\" checked/> 설비 Tag/Name</label>");
            sb.Append("<label><input type=\"checkbox\" id=\"lbNz\" checked/> 노즐 Name</label>");
            sb.Append("<label><input type=\"checkbox\" id=\"lbDist\" checked/> 거리(m)</label>");
            sb.Append("<label><input type=\"checkbox\" id=\"lbUt\"/> UT</label>");
            sb.Append("<label><input type=\"checkbox\" id=\"lbSp\" checked/> Space</label>");
            sb.Append("<span class=\"note\">드래그=회전 · 휠=줌</span>");
            sb.Append("</div>");
            sb.Append("<canvas id=\"c\" width=\"1100\" height=\"640\"></canvas>");
            sb.Append("<script>(function(){");
            sb.Append("var pts=").Append(scene).Append(";");
            sb.Append("var spaces=").Append(spacesJs).Append(";");
            sb.Append("var cv=document.getElementById('c'); if(!cv||!pts.length) return;");
            sb.Append("var ctx=cv.getContext('2d');");
            sb.Append("var yaw=0.55,pitch=0.32,scale=1,drag=false,lx=0,ly=0;");
            sb.Append("function on(){return{eq:document.getElementById('lbEq').checked,nz:document.getElementById('lbNz').checked,dist:document.getElementById('lbDist').checked,ut:document.getElementById('lbUt').checked,sp:document.getElementById('lbSp').checked};}");
            sb.Append("function proj(x,y,z){var cy=Math.cos(yaw),sy=Math.sin(yaw),cp=Math.cos(pitch),sp=Math.sin(pitch);");
            sb.Append("var x1=x*cy+z*sy,z1=-x*sy+z*cy,y1=y*cp-z1*sp;");
            sb.Append("return {x:550+x1*0.02*scale,y:320-y1*0.02*scale};}");
            sb.Append("function bounds(){var m={minX:1e99,minY:1e99,minZ:1e99,maxX:-1e99,maxY:-1e99,maxZ:-1e99};");
            sb.Append("for(var i=0;i<pts.length;i++){var p=pts[i];");
            sb.Append("m.minX=Math.min(m.minX,p.ex,p.nx||p.ex);m.maxX=Math.max(m.maxX,p.ex,p.nx||p.ex);");
            sb.Append("m.minY=Math.min(m.minY,p.ey,p.ny||p.ey);m.maxY=Math.max(m.maxY,p.ey,p.ny||p.ey);");
            sb.Append("m.minZ=Math.min(m.minZ,p.ez,p.nz||p.ez);m.maxZ=Math.max(m.maxZ,p.ez,p.nz||p.ez);}return m;}");
            sb.Append("function draw(){ctx.clearRect(0,0,cv.width,cv.height);var b=bounds();");
            sb.Append("var cx=(b.minX+b.maxX)/2,cy=(b.minY+b.maxY)/2,cz=(b.minZ+b.maxZ)/2;");
            sb.Append("var span=Math.max(b.maxX-b.minX,b.maxY-b.minY,b.maxZ-b.minZ,1);");
            sb.Append("function P(x,y,z){return proj((x-cx)/span*20000,(y-cy)/span*20000,(z-cz)/span*20000);}");
            sb.Append("var o=on();");
            sb.Append("for(var i=0;i<pts.length;i++){var p=pts[i],a=P(p.ex,p.ey,p.ez),n=P(p.nx,p.ny,p.nz);");
            sb.Append("ctx.strokeStyle=p.s==='g'?'#b0b0b5':'#0a84ff';ctx.lineWidth=2;ctx.beginPath();ctx.moveTo(a.x,a.y);ctx.lineTo(n.x,n.y);ctx.stroke();");
            sb.Append("ctx.fillStyle=p.s==='g'?'#8e8e93':'#34c759';ctx.beginPath();ctx.arc(a.x,a.y,5,0,6.3);ctx.fill();");
            sb.Append("ctx.fillStyle=p.s==='g'?'#aeaeb2':'#ff9f0a';ctx.beginPath();ctx.arc(n.x,n.y,5,0,6.3);ctx.fill();");
            sb.Append("ctx.fillStyle='#1c1c1e';ctx.font='12px sans-serif';");
            sb.Append("if(o.eq){ctx.fillText((p.et||'')+' '+(p.en||''),a.x+7,a.y-6);}");
            sb.Append("if(o.nz){ctx.fillText(p.nt||'',n.x+7,n.y-6);}");
            sb.Append("if(o.ut){ctx.fillText(p.ut||'',a.x+7,a.y+12);}");
            sb.Append("if(o.dist&&p.s==='m'){var mx=(a.x+n.x)/2,my=(a.y+n.y)/2;ctx.fillText((p.d||0)+' m',mx+4,my-4);}");
            sb.Append("}");
            sb.Append("if(o.sp&&spaces&&spaces.length){for(var si=0;si<spaces.length;si++){var z=spaces[si];");
            sb.Append("var x0=z.x,y0=z.y,z0=z.z,x1=z.x+(z.sx||0),y1=z.y+(z.sy||0),z1=z.z+(z.sz||0);");
            sb.Append("var c0=[[x0,y0,z0],[x1,y0,z0],[x1,y1,z0],[x0,y1,z0],[x0,y0,z1],[x1,y0,z1],[x1,y1,z1],[x0,y1,z1]];");
            sb.Append("var e=[[0,1],[1,2],[2,3],[3,0],[4,5],[5,6],[6,7],[7,4],[0,4],[1,5],[2,6],[3,7]];");
            sb.Append("ctx.strokeStyle='rgba(29,79,145,0.75)';ctx.lineWidth=1;");
            sb.Append("for(var ei=0;ei<e.length;ei++){var a1=P(c0[e[ei][0]][0],c0[e[ei][0]][1],c0[e[ei][0]][2]);");
            sb.Append("var a2=P(c0[e[ei][1]][0],c0[e[ei][1]][1],c0[e[ei][1]][2]);");
            sb.Append("ctx.beginPath();ctx.moveTo(a1.x,a1.y);ctx.lineTo(a2.x,a2.y);ctx.stroke();}");
            sb.Append("var lab=P((x0+x1)/2,(y0+y1)/2,(z0+z1)/2);ctx.fillStyle='#1d4f91';ctx.fillText(z.n||'',lab.x+4,lab.y-4);}");
            sb.Append("}");
            sb.Append("}");
            sb.Append("['lbEq','lbNz','lbDist','lbUt','lbSp'].forEach(function(id){var el=document.getElementById(id); if(el) el.onchange=draw;});");
            sb.Append("cv.onmousedown=function(e){drag=true;lx=e.clientX;ly=e.clientY;};");
            sb.Append("window.onmouseup=function(){drag=false;};");
            sb.Append("window.onmousemove=function(e){if(!drag)return;yaw+=(e.clientX-lx)*0.01;pitch=Math.max(-1.2,Math.min(1.2,pitch+(e.clientY-ly)*0.01));lx=e.clientX;ly=e.clientY;draw();};");
            sb.Append("cv.onwheel=function(e){e.preventDefault();scale=Math.max(0.4,Math.min(3,scale*(e.deltaY<0?1.1:0.9)));draw();};");
            sb.Append("draw();");
            sb.Append("})();</script>");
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
