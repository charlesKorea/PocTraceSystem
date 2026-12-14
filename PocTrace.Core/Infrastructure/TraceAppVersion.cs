using System.Reflection;

namespace PocTrace.Core.Infrastructure
{
    /// <summary>
    /// 빌드마다 build/stamp-version.ps1 이 0.001 올린 x.xxx.
    /// 엑셀 Summary V1, UI 폼, Web 헤더에 같은 문자열을 쓴다.
    /// </summary>
    public static class TraceAppVersion
    {
        public static string Current { get; set; }

        public static string Display()
        {
            if (!string.IsNullOrWhiteSpace(Current))
                return Current.Trim();
            try
            {
                string stamped = TraceAppVersionStamp.Text;
                if (!string.IsNullOrWhiteSpace(stamped))
                    return stamped.Trim();
            }
            catch
            {
            }
            var asm = Assembly.GetEntryAssembly();
            if (asm != null)
            {
                var attrs = asm.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false);
                if (attrs != null && attrs.Length > 0)
                {
                    var text = ((AssemblyInformationalVersionAttribute)attrs[0]).InformationalVersion;
                    if (!string.IsNullOrWhiteSpace(text))
                        return text.Trim();
                }
            }
            return "1.001";
        }
    }
}
