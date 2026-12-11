using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace PocTrace.Web
{
    /// <summary>
    /// 로컬 Web.exe 전용: 결과 폴더 생성·열기. FolderBrowser는 STA에서만 연다(레거시 API).
    /// </summary>
    internal static class ShellIo
    {
        public const string HookupResultDriveRoot = @"D:\";

        /// <summary>
        /// D:\HookupResult_{licenseUser}_yyyyMMdd. create=true 이면 만들고, false면 경로만 계산한다.
        /// D: 실패 시 WorkRoot → exe 폴더.
        /// </summary>
        public static string AutoHookupResultDirectory(string licenseUserName, bool create = true)
        {
            string user = SanitizePathPart(licenseUserName, 40);
            if (string.IsNullOrEmpty(user))
                user = "USER";
            string folderName = "HookupResult_" + user + "_" + DateTime.Now.ToString("yyyyMMdd");

            string underD = Path.Combine(HookupResultDriveRoot, folderName);
            if (TryPrepareDirectory(underD, create))
                return Path.GetFullPath(underD);

            string root = PortalService.WorkRoot;
            if (!string.IsNullOrWhiteSpace(root))
            {
                string underWork = Path.Combine(root, folderName);
                if (TryPrepareDirectory(underWork, create))
                    return Path.GetFullPath(underWork);
            }

            string fallback = Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? ".", folderName);
            if (create)
                Directory.CreateDirectory(fallback);
            return Path.GetFullPath(fallback);
        }

        public static string DefaultSaveDirectory()
        {
            return AutoHookupResultDirectory(null, create: true);
        }

        private static bool TryPrepareDirectory(string path, bool create)
        {
            try
            {
                if (create)
                    Directory.CreateDirectory(path);
                else if (!Directory.Exists(Path.GetPathRoot(path) ?? ""))
                    return false;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string SanitizePathPart(string value, int maxLength)
        {
            string text = (value ?? "").Trim();
            foreach (char c in Path.GetInvalidFileNameChars())
                text = text.Replace(c, '_');
            text = text.Replace(' ', '_');
            if (text.Length > maxLength)
                text = text.Substring(0, maxLength);
            return text;
        }

        public static string PickFolder(string startDirectory)
        {
            string start = startDirectory;
            if (string.IsNullOrWhiteSpace(start) || !Directory.Exists(start))
                start = DefaultSaveDirectory();

            string chosen = null;
            Exception fail = null;
            var thread = new Thread(() =>
            {
                try
                {
                    using (var owner = new Form())
                    {
                        owner.ShowInTaskbar = false;
                        owner.FormBorderStyle = FormBorderStyle.FixedToolWindow;
                        owner.StartPosition = FormStartPosition.Manual;
                        owner.Location = new Point(-2000, -2000);
                        owner.Size = new Size(1, 1);
                        owner.TopMost = true;
                        owner.Show();
                        owner.Activate();
                        owner.BringToFront();

                        using (var dialog = new FolderBrowserDialog())
                        {
                            dialog.Description = WebLocalStore.Pick(
                                "결과 파일을 저장할 폴더를 선택하세요.",
                                "请选择要保存结果文件的文件夹。");
                            dialog.ShowNewFolderButton = true;
                            try { dialog.SelectedPath = start; }
                            catch { }
                            if (dialog.ShowDialog(owner) == DialogResult.OK)
                                chosen = dialog.SelectedPath;
                        }
                        owner.Close();
                    }
                }
                catch (Exception ex)
                {
                    fail = ex;
                }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (fail != null)
                throw fail;
            return chosen;
        }

        public static void OpenFolder(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new PortalInputException(WebLocalStore.Pick(
                    "폴더 경로가 비어 있습니다.",
                    "文件夹路径为空。"));
            string full = Path.GetFullPath(directory.Trim());
            if (!Directory.Exists(full))
                throw new PortalInputException(WebLocalStore.Pick(
                    "폴더가 없습니다: " + full,
                    "文件夹不存在: " + full));
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = full,
                UseShellExecute = true
            });
        }

        public static void EnsureWritableDirectory(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new PortalInputException(WebLocalStore.Pick(
                    "저장 폴더를 지정하세요.",
                    "请指定保存文件夹。"));
            string full = Path.GetFullPath(directory.Trim());
            Directory.CreateDirectory(full);
            string probe = Path.Combine(full, ".poctrace-write-" + Guid.NewGuid().ToString("N"));
            try
            {
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
            }
            catch (Exception ex)
            {
                throw new PortalInputException(WebLocalStore.Pick(
                    "이 폴더에 쓸 수 없습니다: " + full + " (" + ex.Message + ")",
                    "无法写入该文件夹: " + full + " (" + ex.Message + ")"));
            }
        }

        public static string CopyArtifact(string sourcePath, string directory, string preferredName)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
                throw new PortalInputException(WebLocalStore.Pick(
                    "원본 파일이 없습니다.",
                    "源文件不存在。"));
            EnsureWritableDirectory(directory);
            string name = string.IsNullOrWhiteSpace(preferredName)
                ? Path.GetFileName(sourcePath)
                : preferredName.Trim();
            string dest = Path.Combine(Path.GetFullPath(directory.Trim()), name);
            File.Copy(sourcePath, dest, true);
            return dest;
        }
    }
}
