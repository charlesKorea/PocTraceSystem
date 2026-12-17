using System;
using PocTrace.Core.Infrastructure.Data;

namespace PocTrace.Core.Infrastructure
{
    /// <summary>
    /// 보고서·Admin에 보이는 라인 이름. 캐시 폴더 키(x2_m)는 바꾸지 않는다.
    /// </summary>
    public static class LineNames
    {
        public static string Display(string dbName)
        {
            string key = (dbName ?? "").Trim();
            if (key.Length == 0)
                return "";
            if (string.Equals(key, "x1", StringComparison.OrdinalIgnoreCase))
                return "X1";
            if (string.Equals(key, "x2", StringComparison.OrdinalIgnoreCase))
                return "X2-PH1";
            if (string.Equals(key, "x2_2", StringComparison.OrdinalIgnoreCase))
                return "X2-PH2";
            if (DdwLine.IsCacheKey(key))
                return "X2-M";
            return key.ToUpperInvariant();
        }
    }
}
