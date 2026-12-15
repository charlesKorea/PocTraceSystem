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
            sb.Append("tr.fail{color:#c0504d;} tr.hide{display:none;}");
            sb.Append("canvas{width:100%;max-width:1100px;background:#fff;border-radius:12px;display:block;touch-action:none;}");
            sb.Append(".tools{display:flex;flex-wrap:wrap;gap:8px 12px;align-items:center;margin:8px 0 12px;font-size:13px;}");
            sb.Append(".tools button{padding:6px 12px;border:1px solid #c7c7cc;border-radius:8px;background:#fff;cursor:pointer;font:inherit;}");
            sb.Append(".tools button.on{background:#0a84ff;color:#fff;border-color:#0a84ff;}");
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

            sb.Append("<div class=\"tools\" id=\"flt\">");
            sb.Append("<button type=\"button\" class=\"on\" data-f=\"all\">전체</button>");
            sb.Append("<button type=\"button\" data-f=\"matched\">매칭</button>");
            sb.Append("<button type=\"button\" data-f=\"unmatched\">미매칭</button>");
            sb.Append("<button type=\"button\" data-f=\"sla\">SLA초과</button>");
            sb.Append("<span class=\"note\">Top view · Space 구역선 없음 · 휠=줌 · 드래그=이동</span>");
            sb.Append("</div>");

            sb.Append("<table id=\"tbl\"><thead><tr>");
            string[] heads =
            {
                "상태", "사유", "설비Tag", "설비Name", "건설코드", "Subdivision1", "Subdivision2",
                "설비POC", "UT", "UT Id", "매핑 UT", "UT Group", "설비Size",
                "POC_XYZ", "노즐Name", "노즐PocInstanceId", "노즐Numeric", "노즐Size", "거리(m)", "점수", "SLA", "BDI", "노즐BDI",
                "더나은조건", "대안노즐", "대안거리(m)", "설비SLPM", "노즐SLPM", "유량NG"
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
                    bool matched = r.Status == SpareMatchStatus.Matched;
                    string cls = matched ? (r.SlaExceeded ? "fail" : "") : "fail";
                    string fkind = matched ? (r.SlaExceeded ? "matched sla" : "matched") : "unmatched";
                    sb.Append("<tr class=\"").Append(cls).Append("\" data-f=\"").Append(fkind).Append("\">");
                    sb.Append("<td>").Append(Esc(status)).Append("</td>");
                    sb.Append("<td>").Append(Esc(reason)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.EquipmentTag)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.EquipmentName)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.ConstructionCode)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.Sub1Name)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.Sub2Name)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.EquipPocName)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.UtilityName)).Append("</td>");
                    sb.Append("<td>").Append(r.UtilityId == System.Guid.Empty
                        ? ""
                        : Esc(r.UtilityId.ToString("D"))).Append("</td>");
                    string mapped = r.MappedUtilityNames ?? "";
                    if (!string.IsNullOrWhiteSpace(r.MappedUtilityIds))
                        mapped = string.IsNullOrWhiteSpace(mapped)
                            ? r.MappedUtilityIds
                            : mapped + " · " + r.MappedUtilityIds;
                    sb.Append("<td>").Append(Esc(mapped)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.UtilityGroupName)).Append("</td>");
                    sb.Append("<td>").Append(Num(r.EquipSize)).Append("</td>");
                    sb.Append("<td>").Append(Num(r.EquipX)).Append(", ").Append(Num(r.EquipY)).Append(", ").Append(Num(r.EquipZ)).Append("</td>");
                    sb.Append("<td>").Append(Esc(r.NozzleName)).Append("</td>");
                    sb.Append("<td>").Append(r.NozzlePocId == System.Guid.Empty
                        ? ""
                        : Esc(r.NozzlePocId.ToString())).Append("</td>");
                    sb.Append("<td>").Append(r.NozzleNumericId == 0 ? "" : r.NozzleNumericId.ToString(CultureInfo.InvariantCulture)).Append("</td>");
                    sb.Append("<td>").Append(matched ? Num(r.NozzleSize) : "").Append("</td>");
                    sb.Append("<td>").Append(matched ? r.DistanceM.ToString("0.000", CultureInfo.InvariantCulture) : "").Append("</td>");
                    sb.Append("<td>").Append(matched ? r.Score.ToString() : "").Append("</td>");
                    sb.Append("<td>").Append(matched && r.SlaExceeded ? "Y" : "").Append("</td>");
                    sb.Append("<td>").Append(matched && r.BdiMatched ? "Y" : "").Append("</td>");
                    sb.Append("<td>").Append(Esc(r.NozzleBdiConstructionCode)).Append("</td>");
                    sb.Append("<td>").Append(matched && r.BetterAltAvailable ? "Y" : "").Append("</td>");
                    sb.Append("<td>").Append(matched && r.BetterAltAvailable
                        ? Esc(r.BetterAltNozzleName ?? r.BetterAltNozzleTag)
                        : "").Append("</td>");
                    sb.Append("<td>").Append(matched && r.BetterAltAvailable
                        ? r.BetterAltDistanceM.ToString("0.000", CultureInfo.InvariantCulture)
                        : "").Append("</td>");
                    sb.Append("<td>").Append(matched && r.EquipSlpm >= 0
                        ? r.EquipSlpm.ToString("0.###", CultureInfo.InvariantCulture)
                        : "").Append("</td>");
                    sb.Append("<td>").Append(matched && r.NozzleSlpm >= 0
                        ? r.NozzleSlpm.ToString("0.###", CultureInfo.InvariantCulture)
                        : "").Append("</td>");
                    sb.Append("<td>").Append(matched && r.FlowNg ? "유량NG" : "").Append("</td>");
                    sb.Append("</tr>");

                    if (!first) scene.Append(",");
                    first = false;
                    scene.Append("{");
                    scene.Append("\"s\":\"").Append(matched ? "m" : "u").Append("\",");
                    scene.Append("\"sla\":").Append(r.SlaExceeded ? "1" : "0").Append(",");
                    scene.Append("\"ex\":").Append(Num(r.EquipX)).Append(",\"ey\":").Append(Num(r.EquipY)).Append(",");
                    scene.Append("\"nx\":").Append(Num(r.NozzleX)).Append(",\"ny\":").Append(Num(r.NozzleY)).Append(",");
                    scene.Append("\"et\":\"").Append(Js(r.EquipmentTag)).Append("\",");
                    scene.Append("\"en\":\"").Append(Js(r.EquipmentName)).Append("\",");
                    scene.Append("\"ut\":\"").Append(Js(r.UtilityName)).Append("\",");
                    scene.Append("\"nt\":\"").Append(Js(r.NozzleName ?? r.NozzleTag)).Append("\",");
                    scene.Append("\"d\":").Append(r.DistanceM.ToString("0.###", CultureInfo.InvariantCulture));
                    scene.Append("}");
                }
            }
            scene.Append("]");
            sb.Append("</tbody></table>");

            sb.Append("<div class=\"tools\">");
            sb.Append("<label><input type=\"checkbox\" id=\"lbEq\" checked/> 설비 Tag</label>");
            sb.Append("<label><input type=\"checkbox\" id=\"lbNz\" checked/> 노즐 Name</label>");
            sb.Append("<label><input type=\"checkbox\" id=\"lbDist\" checked/> 거리(m)</label>");
            sb.Append("<label><input type=\"checkbox\" id=\"lbUt\"/> UT</label>");
            sb.Append("</div>");
            sb.Append("<canvas id=\"c\" width=\"1100\" height=\"640\"></canvas>");
            sb.Append("<script>(function(){");
            sb.Append("var pts=").Append(scene).Append(";");
            sb.Append("var filter='all';");
            sb.Append("var flt=document.getElementById('flt');");
            sb.Append("if(flt){flt.onclick=function(e){var b=e.target.closest('button[data-f]');if(!b)return;");
            sb.Append("filter=b.getAttribute('data-f');");
            sb.Append("[].forEach.call(flt.querySelectorAll('button'),function(x){x.classList.toggle('on',x===b);});");
            sb.Append("[].forEach.call(document.querySelectorAll('#tbl tbody tr'),function(tr){");
            sb.Append("var f=tr.getAttribute('data-f')||'';");
            sb.Append("var show=filter==='all'||f.indexOf(filter)>=0;");
            sb.Append("tr.classList.toggle('hide',!show);});");
            sb.Append("draw();};}");
            sb.Append("var cv=document.getElementById('c'); if(!cv) return;");
            sb.Append("var ctx=cv.getContext('2d');");
            sb.Append("var scale=1,ox=0,oy=0,drag=false,lx=0,ly=0;");
            sb.Append("function on(){return{eq:document.getElementById('lbEq').checked,nz:document.getElementById('lbNz').checked,dist:document.getElementById('lbDist').checked,ut:document.getElementById('lbUt').checked};}");
            sb.Append("function visible(p){if(filter==='all')return true;if(filter==='matched')return p.s==='m';if(filter==='unmatched')return p.s==='u';if(filter==='sla')return p.sla===1;return true;}");
            sb.Append("function bounds(){var m={minX:1e99,minY:1e99,maxX:-1e99,maxY:-1e99},n=0;");
            sb.Append("for(var i=0;i<pts.length;i++){var p=pts[i];if(!visible(p))continue;n++;");
            sb.Append("m.minX=Math.min(m.minX,p.ex,p.nx||p.ex);m.maxX=Math.max(m.maxX,p.ex,p.nx||p.ex);");
            sb.Append("m.minY=Math.min(m.minY,p.ey,p.ny||p.ey);m.maxY=Math.max(m.maxY,p.ey,p.ny||p.ey);}m.n=n;return m;}");
            sb.Append("function draw(){ctx.clearRect(0,0,cv.width,cv.height);ctx.fillStyle='#fafafa';ctx.fillRect(0,0,cv.width,cv.height);");
            sb.Append("var b=bounds(); if(!b.n){ctx.fillStyle='#8e8e93';ctx.font='14px sans-serif';ctx.fillText('No points',24,40);return;}");
            sb.Append("var cx=(b.minX+b.maxX)/2,cy=(b.minY+b.maxY)/2;");
            sb.Append("var span=Math.max(b.maxX-b.minX,b.maxY-b.minY,1);");
            sb.Append("function P(x,y){return{x:550+((x-cx)/span*480)*scale+ox,y:320-((y-cy)/span*480)*scale+oy};}");
            sb.Append("var o=on();");
            sb.Append("for(var i=0;i<pts.length;i++){var p=pts[i];if(!visible(p))continue;");
            sb.Append("var a=P(p.ex,p.ey),n=P(p.nx||p.ex,p.ny||p.ey);");
            sb.Append("if(p.s==='m'){ctx.strokeStyle=p.sla?'#c0504d':'#0a84ff';ctx.lineWidth=2;ctx.beginPath();ctx.moveTo(a.x,a.y);ctx.lineTo(n.x,n.y);ctx.stroke();}");
            sb.Append("ctx.fillStyle=p.s==='m'?(p.sla?'#c0504d':'#34c759'):'#c0504d';ctx.beginPath();ctx.arc(a.x,a.y,5,0,6.3);ctx.fill();");
            sb.Append("if(p.s==='m'){ctx.fillStyle='#ff9f0a';ctx.beginPath();ctx.arc(n.x,n.y,5,0,6.3);ctx.fill();}");
            sb.Append("ctx.fillStyle='#1c1c1e';ctx.font='12px sans-serif';");
            sb.Append("if(o.eq){ctx.fillText((p.et||'')+' '+(p.en||''),a.x+7,a.y-6);}");
            sb.Append("if(o.nz&&p.s==='m'){ctx.fillText(p.nt||'',n.x+7,n.y-6);}");
            sb.Append("if(o.ut){ctx.fillText(p.ut||'',a.x+7,a.y+12);}");
            sb.Append("if(o.dist&&p.s==='m'){var mx=(a.x+n.x)/2,my=(a.y+n.y)/2;ctx.fillText((p.d||0)+' m',mx+4,my-4);}");
            sb.Append("}");
            sb.Append("ctx.fillStyle='#6e6e73';ctx.font='12px sans-serif';ctx.fillText('Top view X→ Y↑',12,cv.height-12);");
            sb.Append("}");
            sb.Append("['lbEq','lbNz','lbDist','lbUt'].forEach(function(id){var el=document.getElementById(id); if(el) el.onchange=draw;});");
            sb.Append("cv.onmousedown=function(e){drag=true;lx=e.clientX;ly=e.clientY;};");
            sb.Append("window.onmouseup=function(){drag=false;};");
            sb.Append("window.onmousemove=function(e){if(!drag)return;ox+=e.clientX-lx;oy+=e.clientY-ly;lx=e.clientX;ly=e.clientY;draw();};");
            sb.Append("cv.onwheel=function(e){e.preventDefault();scale=Math.max(0.4,Math.min(4,scale*(e.deltaY<0?1.1:0.9)));draw();};");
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
