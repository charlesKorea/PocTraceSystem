using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace PocTrace.Web
{
    /// <summary>
    /// 로컬 Web.exe 전용: 폴더 선택·열기. HttpListener 스레드가 아니므로 STA에서 다이얼로그를 연다.
    /// </summary>
    internal static class ShellIo
    {
        public const string HookupResultDefault = @"D:\HookupResult";

        public static string DefaultSaveDirectory()
        {
            try
            {
                Directory.CreateDirectory(HookupResultDefault);
                return Path.GetFullPath(HookupResultDefault);
            }
            catch
            {
            }

            string root = PortalService.WorkRoot;
            try
            {
                if (!string.IsNullOrWhiteSpace(root))
                {
                    Directory.CreateDirectory(root);
                    return Path.GetFullPath(root);
                }
            }
            catch
            {
            }
            return Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory ?? ".");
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
