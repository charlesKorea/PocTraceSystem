using System;
using System.IO;
using System.Text;

namespace PocTrace.Core.Infrastructure
{
    /// <summary>
    /// SVDI 공용 폴더 배포 중 표시. exe 옆 또는 상위 폴더의 MAINTENANCE.lock.
    /// Admin은 통과, 그 외는 안내 후 종료.
    /// </summary>
    public static class MaintenanceGate
    {
        public const string LockFileName = "MAINTENANCE.lock";

        public const string DefaultMessageKo =
            "시스템 업데이트 중입니다. 완료 후 사용 바랍니다.";
        public const string DefaultMessageZh =
            "系统正在更新中，请完成后再使用。";

        public static string FindLockPath()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory ?? ".";
            string here = Path.Combine(baseDir, LockFileName);
            if (File.Exists(here))
                return here;
            try
            {
                string parent = Directory.GetParent(Path.GetFullPath(baseDir))?.FullName;
                if (!string.IsNullOrEmpty(parent))
                {
                    string up = Path.Combine(parent, LockFileName);
                    if (File.Exists(up))
                        return up;
                }
            }
            catch
            {
            }
            return null;
        }

        public static bool IsActive()
        {
            return !string.IsNullOrEmpty(FindLockPath());
        }

        /// <summary>
        /// Admin이면 false(계속 사용). 비Admin이고 lock이 있으면 true(종료해야 함).
        /// </summary>
        public static bool ShouldBlockNonAdmin(bool isAdmin, out string messageKo, out string messageZh, out string lockPath)
        {
            messageKo = DefaultMessageKo;
            messageZh = DefaultMessageZh;
            lockPath = FindLockPath();
            if (isAdmin || string.IsNullOrEmpty(lockPath))
                return false;

            try
            {
                string text = File.ReadAllText(lockPath, Encoding.UTF8);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    string[] lines = text.Replace("\r\n", "\n").Split('\n');
                    foreach (string line in lines)
                    {
                        string t = (line ?? "").Trim();
                        if (t.Length == 0 || t.StartsWith("#", StringComparison.Ordinal))
                            continue;
                        if (t.StartsWith("ko=", StringComparison.OrdinalIgnoreCase))
                        {
                            messageKo = t.Substring(3).Trim();
                            continue;
                        }
                        if (t.StartsWith("zh=", StringComparison.OrdinalIgnoreCase))
                        {
                            messageZh = t.Substring(3).Trim();
                            continue;
                        }
                        // 첫 일반 줄은 한글 메시지로 본다.
                        if (messageKo == DefaultMessageKo)
                            messageKo = t;
                    }
                }
            }
            catch
            {
            }

            return true;
        }

        public static string CombinedMessage(string ko, string zh)
        {
            ko = string.IsNullOrWhiteSpace(ko) ? DefaultMessageKo : ko.Trim();
            zh = string.IsNullOrWhiteSpace(zh) ? DefaultMessageZh : zh.Trim();
            return ko + "\r\n\r\n" + zh;
        }
    }
}
