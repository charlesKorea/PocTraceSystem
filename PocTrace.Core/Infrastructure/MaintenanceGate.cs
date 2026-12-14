using System;
using System.IO;
using System.Text;

namespace PocTrace.Core.Infrastructure
{
    /// <summary>
    /// SVDI 배포 중 표시. 고정 경로 Y:\jHook\Maintenance.lock (구버전 파일명·exe옆도 보조 검색).
    /// Admin은 통과, 그 외는 안내 후 종료.
    /// </summary>
    public static class MaintenanceGate
    {
        public const string LockFileName = "Maintenance.lock";
        public const string LegacyLockFileName = "MAINTENANCE.lock";
        public const string PrimaryLockPath = @"Y:\jHook\Maintenance.lock";

        public const string DefaultMessageKo =
            "시스템 업데이트 중입니다. 완료 후 사용 바랍니다.";
        public const string DefaultMessageZh =
            "系统正在更新中，请完成后再使用。";

        public static string FindLockPath()
        {
            string[] fixedPaths =
            {
                PrimaryLockPath,
                @"Y:\jHOOK\Maintenance.lock",
                @"Y:\jHook\MAINTENANCE.lock",
                @"Y:\jHOOK\MAINTENANCE.lock"
            };
            for (int i = 0; i < fixedPaths.Length; i++)
            {
                try
                {
                    if (File.Exists(fixedPaths[i]))
                        return Path.GetFullPath(fixedPaths[i]);
                }
                catch
                {
                }
            }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory ?? ".";
            string hit = FindInDirectory(baseDir);
            if (!string.IsNullOrEmpty(hit))
                return hit;
            try
            {
                string parent = Directory.GetParent(Path.GetFullPath(baseDir))?.FullName;
                if (!string.IsNullOrEmpty(parent))
                    return FindInDirectory(parent);
            }
            catch
            {
            }
            return null;
        }

        private static string FindInDirectory(string directory)
        {
            if (string.IsNullOrEmpty(directory))
                return null;
            string[] names = { LockFileName, LegacyLockFileName };
            for (int i = 0; i < names.Length; i++)
            {
                try
                {
                    string path = Path.Combine(directory, names[i]);
                    if (File.Exists(path))
                        return Path.GetFullPath(path);
                }
                catch
                {
                }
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
