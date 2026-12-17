using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using PocTrace.Core.Infrastructure;

namespace PocTrace.Admin
{
    /// <summary>Cache Only에서 갱신할 라인을 고른다. 취소면 null.</summary>
    internal static class LineSelectDialog
    {
        public static string[] Pick(IWin32Window owner, string[] lines)
        {
            if (lines == null || lines.Length == 0)
                return new string[0];

            using (var form = new Form())
            {
                form.Text = "캐시할 라인";
                form.StartPosition = FormStartPosition.CenterParent;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.MinimizeBox = false;
                form.MaximizeBox = false;
                form.ClientSize = new Size(360, 320);
                form.Font = new Font("Segoe UI", 10F);

                var hint = new Label
                {
                    Dock = DockStyle.Top,
                    Height = 36,
                    Text = "갱신할 라인을 고르세요. X2-M은 DDW 캐시입니다.",
                    Padding = new Padding(12, 8, 12, 0)
                };
                var list = new CheckedListBox
                {
                    Dock = DockStyle.Fill,
                    CheckOnClick = true,
                    BorderStyle = BorderStyle.None
                };
                for (int i = 0; i < lines.Length; i++)
                {
                    string key = lines[i];
                    list.Items.Add(new LineChoice(key), true);
                }

                var buttons = new FlowLayoutPanel
                {
                    Dock = DockStyle.Bottom,
                    Height = 48,
                    FlowDirection = FlowDirection.RightToLeft,
                    Padding = new Padding(8)
                };
                var cancel = new Button { Text = "취소", DialogResult = DialogResult.Cancel, Width = 88, Height = 32 };
                var ok = new Button { Text = "실행", DialogResult = DialogResult.OK, Width = 88, Height = 32 };
                buttons.Controls.Add(cancel);
                buttons.Controls.Add(ok);
                form.Controls.Add(list);
                form.Controls.Add(buttons);
                form.Controls.Add(hint);
                form.AcceptButton = ok;
                form.CancelButton = cancel;

                if (form.ShowDialog(owner) != DialogResult.OK)
                    return null;

                var picked = new List<string>();
                foreach (var item in list.CheckedItems)
                {
                    var choice = item as LineChoice;
                    if (choice != null)
                        picked.Add(choice.Key);
                }
                return picked.ToArray();
            }
        }

        private sealed class LineChoice
        {
            public LineChoice(string key)
            {
                Key = key ?? "";
            }

            public string Key { get; private set; }

            public override string ToString()
            {
                return LineNames.Display(Key);
            }
        }
    }
}
