using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using PocTrace.Core.Engine.SpareNozzle;

namespace PocTrace.Admin
{
    /// <summary>Nozzle Matching 유량(SLPM) 표·여유율 편집. SharedCachePath\SlpmTables.json.</summary>
    internal sealed class SlpmSettingsForm : Form
    {
        private readonly NumericUpDown _margin;
        private readonly TextBox _liquid;
        private readonly DataGridView _grid;
        private readonly ComboBox _family;
        private SlpmFlowConfig _cfg;

        public SlpmSettingsForm()
        {
            Text = "SLPM 유량 설정 (Nozzle Matching)";
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(720, 480);
            Size = new Size(860, 560);
            Font = new Font("Segoe UI", 10F);

            var top = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 96,
                ColumnCount = 2,
                RowCount = 3,
                Padding = new Padding(12)
            };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            top.Controls.Add(new Label { Text = "여유율 (margin)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            _margin = new NumericUpDown
            {
                DecimalPlaces = 2,
                Minimum = 0.5M,
                Maximum = 5M,
                Increment = 0.1M,
                Value = 1.2M,
                Dock = DockStyle.Fill
            };
            top.Controls.Add(_margin, 1, 0);

            top.Controls.Add(new Label { Text = "액체 UT 포함문자", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
            _liquid = new TextBox { Dock = DockStyle.Fill };
            top.Controls.Add(_liquid, 1, 1);

            top.Controls.Add(new Label { Text = "표 계열", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
            _family = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill
            };
            _family.Items.AddRange(new object[] { "PA", "HPA", "LIQUID", "DEFAULT" });
            _family.SelectedIndexChanged += (s, e) => LoadFamilyGrid();
            top.Controls.Add(_family, 1, 2);

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = true,
                AllowUserToDeleteRows = true,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                RowHeadersVisible = false
            };
            _grid.Columns.Add("size", "Size(mm)");
            _grid.Columns.Add("slpm", "SLPM");

            var bottom = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 52,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(12, 8, 12, 8)
            };
            var save = new Button { Text = "저장", Width = 120, Height = 36 };
            var cancel = new Button { Text = "닫기", Width = 100, Height = 36 };
            var reset = new Button { Text = "기본값", Width = 100, Height = 36 };
            save.Click += (s, e) => Save();
            cancel.Click += (s, e) => Close();
            reset.Click += (s, e) =>
            {
                _cfg = SlpmFlowConfig.CreateDefault();
                BindConfig();
            };
            bottom.Controls.Add(save);
            bottom.Controls.Add(cancel);
            bottom.Controls.Add(reset);

            var path = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 28,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 12, 0),
                Text = SlpmFlowConfig.ConfigPath()
            };

            Controls.Add(_grid);
            Controls.Add(bottom);
            Controls.Add(path);
            Controls.Add(top);

            _cfg = SlpmFlowConfig.Current();
            BindConfig();
            if (_family.Items.Count > 0)
                _family.SelectedIndex = 0;
        }

        private void BindConfig()
        {
            if (_cfg == null)
                _cfg = SoftpmDefault();
            decimal m = (decimal)_cfg.Margin;
            if (m < _margin.Minimum) m = _margin.Minimum;
            if (m > _margin.Maximum) m = _margin.Maximum;
            _margin.Value = m;
            _liquid.Text = _cfg.LiquidUtContains == null
                ? ""
                : string.Join(",", _cfg.LiquidUtContains);
            LoadFamilyGrid();
        }

        private static SlpmFlowConfig SoftpmDefault()
        {
            return SlpmFlowConfig.CreateDefault();
        }

        private void LoadFamilyGrid()
        {
            _grid.Rows.Clear();
            if (_cfg == null || _cfg.Tables == null || _family.SelectedItem == null)
                return;
            string family = _family.SelectedItem.ToString();
            Dictionary<string, double> table;
            if (!_cfg.Tables.TryGetValue(family, out table) || table == null)
                return;
            foreach (var kv in table.OrderBy(x => ParseMm(x.Key)))
                _grid.Rows.Add(kv.Key, kv.Value.ToString(CultureInfo.InvariantCulture));
        }

        private static int ParseMm(string key)
        {
            int n;
            return int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : int.MaxValue;
        }

        private void Save()
        {
            try
            {
                PersistCurrentFamily();
                _cfg.Margin = (double)_margin.Value;
                _cfg.LiquidUtContains = (_liquid.Text ?? "")
                    .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim())
                    .Where(x => x.Length > 0)
                    .ToList();
                _cfg.Save();
                SlpmFlowConfig.Reload();
                MessageBox.Show(this, "저장했습니다.\n" + SlpmFlowConfig.ConfigPath(), Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void PersistCurrentFamily()
        {
            if (_cfg.Tables == null)
                _cfg.Tables = new Dictionary<string, Dictionary<string, double>>(StringComparer.OrdinalIgnoreCase);
            string family = _family.SelectedItem != null ? _family.SelectedItem.ToString() : "DEFAULT";
            var map = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (row.IsNewRow) continue;
                string size = Convert.ToString(row.Cells[0].Value);
                string slpmText = Convert.ToString(row.Cells[1].Value);
                if (string.IsNullOrWhiteSpace(size) || string.IsNullOrWhiteSpace(slpmText))
                    continue;
                double slpm;
                if (!double.TryParse(slpmText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out slpm)
                    && !double.TryParse(slpmText.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out slpm))
                    continue;
                map[size.Trim()] = slpm;
            }
            _cfg.Tables[family] = map;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            try { PersistCurrentFamily(); }
            catch { /* ignore */ }
            base.OnFormClosing(e);
        }
    }
}
