using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PocTrace.Core.Engine.SpareNozzle;
using Serilog;

namespace PocTrace.Core.Infrastructure.Repositories
{
    /// <summary>
    /// tb_space → SpaceCache_{db}/spaces.json sidecar.
    /// Admin 저장 연동 전에도 Web이 파일이 있으면 Hitmap에 박스를 그린다.
    /// </summary>
    public static class SpaceCacheRepository
    {
        public static string GetDirectory(string dbName)
        {
            return GlobalConfig.GetSpaceCacheDirectory(dbName);
        }

        public static List<SpareSpaceZone> TryLoadZones(string dbName)
        {
            var list = new List<SpareSpaceZone>();
            try
            {
                string path = Path.Combine(GetDirectory(dbName), SpaceCacheConstants.SpacesFileName);
                if (!File.Exists(path))
                    return list;

                string json = File.ReadAllText(path, Encoding.UTF8);
                // 최소 의존: 단순 JSON 배열 수동 파싱 대신 줄 단위 키=값 포맷도 허용.
                // 기본은 간단 JSON array of objects with known keys.
                list = ParseSpacesJson(json);
                Log.Information("[SpaceCache] Loaded {Db}: zones={Count}", dbName, list.Count);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "[SpaceCache] TryLoad failed for {Db}", dbName);
            }
            return list;
        }

        public static void SaveZones(string dbName, IList<SpareSpaceZone> zones)
        {
            string dir = GetDirectory(dbName);
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, SpaceCacheConstants.SpacesFileName);
            var sb = new StringBuilder();
            sb.AppendLine("[");
            if (zones != null)
            {
                for (int i = 0; i < zones.Count; i++)
                {
                    var z = zones[i];
                    if (z == null)
                        continue;
                    sb.Append("  {\"space_name\":\"")
                        .Append(Esc(z.SpaceName))
                        .Append("\",\"position_x\":")
                        .Append(Num(z.PositionX))
                        .Append(",\"position_y\":")
                        .Append(Num(z.PositionY))
                        .Append(",\"position_z\":")
                        .Append(Num(z.PositionZ))
                        .Append(",\"size_x\":")
                        .Append(Num(z.SizeX))
                        .Append(",\"size_y\":")
                        .Append(Num(z.SizeY))
                        .Append(",\"size_z\":")
                        .Append(Num(z.SizeZ))
                        .Append("}");
                    if (i < zones.Count - 1)
                        sb.Append(',');
                    sb.AppendLine();
                }
            }
            sb.AppendLine("]");
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            File.WriteAllText(
                Path.Combine(dir, SpaceCacheConstants.ManifestFileName),
                "v" + SpaceCacheConstants.CurrentVersion + " " + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                Encoding.UTF8);
            Log.Information("[SpaceCache] Saved {Db}: zones={Count}", dbName, zones == null ? 0 : zones.Count);
        }

        /// <summary>DDW SSMS용. 연결·카탈로그는 호출측에서 치환.</summary>
        public static string SelectSpacesSql(string quotedFrom)
        {
            return @"
SELECT
    CONVERT(nvarchar(256), SPACE_NAME) AS SpaceName,
    CONVERT(float, POSITION_X) AS PositionX,
    CONVERT(float, POSITION_Y) AS PositionY,
    CONVERT(float, POSITION_Z) AS PositionZ,
    CONVERT(float, SIZE_X) AS SizeX,
    CONVERT(float, SIZE_Y) AS SizeY,
    CONVERT(float, SIZE_Z) AS SizeZ
FROM " + quotedFrom + @" WITH (NOLOCK)
WHERE SPACE_NAME IS NOT NULL";
        }

        private static List<SpareSpaceZone> ParseSpacesJson(string json)
        {
            var list = new List<SpareSpaceZone>();
            if (string.IsNullOrWhiteSpace(json))
                return list;
            // 매우 단순한 객체 반복 추출 (Newtonsoft 없이).
            int i = 0;
            while (i < json.Length)
            {
                int start = json.IndexOf('{', i);
                if (start < 0)
                    break;
                int end = json.IndexOf('}', start);
                if (end < 0)
                    break;
                string obj = json.Substring(start, end - start + 1);
                var z = new SpareSpaceZone
                {
                    SpaceName = ReadString(obj, "space_name"),
                    PositionX = ReadDouble(obj, "position_x"),
                    PositionY = ReadDouble(obj, "position_y"),
                    PositionZ = ReadDouble(obj, "position_z"),
                    SizeX = ReadDouble(obj, "size_x"),
                    SizeY = ReadDouble(obj, "size_y"),
                    SizeZ = ReadDouble(obj, "size_z")
                };
                if (!string.IsNullOrWhiteSpace(z.SpaceName))
                    list.Add(z);
                i = end + 1;
            }
            return list;
        }

        private static string ReadString(string obj, string key)
        {
            string token = "\"" + key + "\"";
            int k = obj.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (k < 0)
                return null;
            int colon = obj.IndexOf(':', k + token.Length);
            if (colon < 0)
                return null;
            int q1 = obj.IndexOf('"', colon + 1);
            if (q1 < 0)
                return null;
            int q2 = obj.IndexOf('"', q1 + 1);
            if (q2 < 0)
                return null;
            return obj.Substring(q1 + 1, q2 - q1 - 1);
        }

        private static double ReadDouble(string obj, string key)
        {
            string token = "\"" + key + "\"";
            int k = obj.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (k < 0)
                return 0;
            int colon = obj.IndexOf(':', k + token.Length);
            if (colon < 0)
                return 0;
            int end = colon + 1;
            while (end < obj.Length && (char.IsDigit(obj[end]) || obj[end] == '-' || obj[end] == '.' || obj[end] == 'e' || obj[end] == 'E' || obj[end] == '+'))
                end++;
            string num = obj.Substring(colon + 1, end - colon - 1).Trim();
            double v;
            if (double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                return v;
            return 0;
        }

        private static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s))
                return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static string Num(double v)
        {
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}
