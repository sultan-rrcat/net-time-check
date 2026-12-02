using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace NetTimeCheck
{
    /// <summary>
    /// The whole UI, built in code (no designer). Owns the grid rows, the scan
    /// lifecycle, and everything the operator can click.
    /// </summary>
    public class MainForm : Form
    {
        private const string DefaultPrefix = "200.200.200";
        private const int DefaultThresholdSeconds = 5;
        private const int MaxThresholdSeconds = 3600;
        private const int DefaultRepeatSeconds = 30;
        private const int MinRepeatSeconds = 10;
        private const int ClockIntervalMs = 1000;

        private const string ColIp = "ip";
        private const string ColPing = "ping";
        private const string ColRtt = "rtt";
        private const string ColType = "type";
        private const string ColLocal = "remoteLocal";
        private const string ColUtc = "remoteUtc";
        private const string ColDrift = "drift";
        private const string ColStatus = "status";
        private const string ColMessage = "message";
        private const string ColChecked = "checked";

        private readonly TextBox _subnetBox = new TextBox();
        private readonly NumericUpDown _thresholdBox = new NumericUpDown();
        private readonly CheckBox _autoRepeatBox = new CheckBox();
        private readonly NumericUpDown _intervalBox = new NumericUpDown();
        private readonly CheckBox _problemsOnlyBox = new CheckBox();
        private readonly Button _scanButton = new Button();
        private readonly Button _stopButton = new Button();
        private readonly Button _logsButton = new Button();

        private readonly Label _localClock = new Label();
        private readonly Label _utcClock = new Label();
        private readonly Label _zoneClock = new Label();

        private readonly DataGridView _grid = new DataGridView();
        private readonly StatusStrip _statusStrip = new StatusStrip();
        private readonly Timer _clockTimer = new Timer { Interval = ClockIntervalMs };
        private readonly Stopwatch _scanWatch = new Stopwatch();

        // One entry per host, in host order; rows are kept separately because the
        // grid may be sorted while a scan is running.
        private DataGridViewRow[] _gridRows;
        private HostResult[] _results;
        private readonly Dictionary<string, DataGridViewRow> _rowsByIp =
            new Dictionary<string, DataGridViewRow>();

        private ToolStripStatusLabel _stateLabel;
        private ToolStripStatusLabel _countsLabel;
        private ToolStripStatusLabel _progressLabel;
        private ToolStripStatusLabel _durationLabel;

        private Scanner _scanner;
        private bool _scanRunning;
        private int _scanSequence;
        private DateTime? _lastFinishedUtc;

        public MainForm()
        {
            Text = "NetTimeCheck v" + typeof(MainForm).Assembly.GetName().Version.ToString(3);
            MinimumSize = new Size(1000, 600);
            Size = new Size(1200, 700);
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;

            BuildGrid();
            BuildLayout();
            PrepareRows(DefaultPrefix, HostStatus.Pending);
            WireEvents();
            UpdateClock();
            UpdateCounters();
            UpdateDuration();
            _clockTimer.Start();
        }

        private void BuildGrid()
        {
            _grid.Dock = DockStyle.Fill;
            _grid.Margin = new Padding(0);
            _grid.ReadOnly = true;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.AllowUserToOrderColumns = false;
            _grid.AllowUserToResizeRows = false;
            _grid.RowHeadersVisible = false;
            _grid.MultiSelect = true;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            _grid.BackgroundColor = Color.White;
            _grid.BorderStyle = BorderStyle.FixedSingle;
            EnableDoubleBuffer(_grid);

            _grid.Columns.Add(MakeColumn(ColIp, "IP", 90));
            _grid.Columns.Add(MakeColumn(ColPing, "Ping", 50));
            _grid.Columns.Add(MakeColumn(ColRtt, "RTT (ms)", 60));
            _grid.Columns.Add(MakeColumn(ColType, "Type", 70));
            _grid.Columns.Add(MakeColumn(ColLocal, "Remote Time (local)", 140));
            _grid.Columns.Add(MakeColumn(ColUtc, "Remote Time (UTC)", 140));
            _grid.Columns.Add(MakeColumn(ColDrift, "Drift (s)", 65));
            _grid.Columns.Add(MakeColumn(ColStatus, "Status", 100));
            _grid.Columns.Add(MakeColumn(ColMessage, "Message", 150));
            _grid.Columns.Add(MakeColumn(ColChecked, "Last Checked", 90));

            string[] addresses = SubnetInput.BuildAddresses(DefaultPrefix);
            _gridRows = new DataGridViewRow[addresses.Length];
            _results = new HostResult[addresses.Length];
            for (int i = 0; i < addresses.Length; i++)
            {
                _gridRows[i] = _grid.Rows[_grid.Rows.Add()];
            }
        }

        private void BuildLayout()
        {
            TableLayoutPanel root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            root.Controls.Add(BuildToolbar(), 0, 0);
            root.Controls.Add(BuildHeader(), 0, 1);
            root.Controls.Add(_grid, 0, 2);
            root.Controls.Add(BuildStatusStrip(), 0, 3);

            Padding = new Padding(6, 6, 6, 0);
            Controls.Add(root);
        }

        private FlowLayoutPanel BuildToolbar()
        {
            FlowLayoutPanel bar = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                Margin = new Padding(0, 0, 0, 4)
            };

            bar.Controls.Add(MakeLabel("Subnet /24:"));
            _subnetBox.Text = DefaultPrefix;
            _subnetBox.Width = 110;
            _subnetBox.Margin = new Padding(3, 6, 10, 3);
            bar.Controls.Add(_subnetBox);

            bar.Controls.Add(MakeLabel("Drift threshold (s):"));
            _thresholdBox.Minimum = 0;
            _thresholdBox.Maximum = MaxThresholdSeconds;
            _thresholdBox.Value = DefaultThresholdSeconds;
            _thresholdBox.Width = 60;
            _thresholdBox.Margin = new Padding(3, 6, 10, 3);
            bar.Controls.Add(_thresholdBox);

            _scanButton.Text = "Scan";
            _scanButton.AutoSize = true;
            _scanButton.Margin = new Padding(0, 3, 6, 3);
            bar.Controls.Add(_scanButton);

            _stopButton.Text = "Stop";
            _stopButton.AutoSize = true;
            _stopButton.Enabled = false;
            _stopButton.Margin = new Padding(0, 3, 6, 3);
            bar.Controls.Add(_stopButton);

            _logsButton.Text = "Show logs";
            _logsButton.AutoSize = true;
            _logsButton.Margin = new Padding(0, 3, 14, 3);
            bar.Controls.Add(_logsButton);

            _autoRepeatBox.Text = "Auto-repeat every";
            _autoRepeatBox.AutoSize = true;
            _autoRepeatBox.Margin = new Padding(3, 9, 3, 3);
            bar.Controls.Add(_autoRepeatBox);

            _intervalBox.Minimum = MinRepeatSeconds;
            _intervalBox.Maximum = MaxThresholdSeconds;
            _intervalBox.Value = DefaultRepeatSeconds;
            _intervalBox.Width = 60;
            _intervalBox.Enabled = false;
            _intervalBox.Margin = new Padding(3, 6, 3, 3);
            bar.Controls.Add(_intervalBox);

            bar.Controls.Add(MakeLabel("s"));

            _problemsOnlyBox.Text = "Problems only";
            _problemsOnlyBox.AutoSize = true;
            _problemsOnlyBox.Margin = new Padding(14, 9, 3, 3);
            bar.Controls.Add(_problemsOnlyBox);

            return bar;
        }

        private FlowLayoutPanel BuildHeader()
        {
            _localClock.AutoSize = true;
            _localClock.Margin = new Padding(0, 0, 20, 0);
            _utcClock.AutoSize = true;
            _utcClock.Margin = new Padding(0, 0, 20, 0);
            _zoneClock.AutoSize = true;
            _zoneClock.Margin = new Padding(0);

            FlowLayoutPanel header = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                Margin = new Padding(0, 0, 0, 6)
            };
            header.Controls.Add(_localClock);
            header.Controls.Add(_utcClock);
            header.Controls.Add(_zoneClock);
            return header;
        }

        private StatusStrip BuildStatusStrip()
        {
            _stateLabel = new ToolStripStatusLabel
            {
                Text = "Ready",
                AutoSize = false,
                Width = 150,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _countsLabel = new ToolStripStatusLabel
            {
                Spring = true,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _progressLabel = new ToolStripStatusLabel
            {
                AutoSize = false,
                Width = 90,
                TextAlign = ContentAlignment.MiddleRight
            };
            _durationLabel = new ToolStripStatusLabel
            {
                AutoSize = false,
                Width = 70,
                TextAlign = ContentAlignment.MiddleRight
            };

            _statusStrip.Dock = DockStyle.Fill;
            _statusStrip.Items.AddRange(new ToolStripItem[]
            {
                _stateLabel, _countsLabel, _progressLabel, _durationLabel
            });
            return _statusStrip;
        }

        private void WireEvents()
        {
            _scanButton.Click += OnScanClick;
            _stopButton.Click += OnStopClick;
            _logsButton.Click += OnShowLogsClick;
            _grid.SortCompare += OnSortCompare;
            _grid.CellDoubleClick += OnCellDoubleClick;
            _grid.KeyDown += OnGridKeyDown;
            _problemsOnlyBox.CheckedChanged += OnProblemsOnlyChanged;
            _autoRepeatBox.CheckedChanged += OnAutoRepeatChanged;
            _clockTimer.Tick += OnClockTick;
        }

        private void OnScanClick(object sender, EventArgs e)
        {
            StartScan();
        }

        private void OnStopClick(object sender, EventArgs e)
        {
            StopScan();
        }

        /// <summary>Opens today's log file in the operator's default text editor.</summary>
        private void OnShowLogsClick(object sender, EventArgs e)
        {
            string path = Logger.CurrentLogPath;

            try
            {
                if (!File.Exists(path))
                {
                    MessageBox.Show(
                        this,
                        "No log has been written yet." + Environment.NewLine + path,
                        "Show logs",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Win32Exception ex)
            {
                MessageBox.Show(
                    this,
                    "Could not open the log file: " + ex.Message,
                    "Show logs",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void StartScan()
        {
            if (_scanRunning)
            {
                return;
            }

            string prefix;
            if (!SubnetInput.TryParse(_subnetBox.Text, out prefix))
            {
                MessageBox.Show(
                    this,
                    "Enter three octets 0-255, for example 200.200.200.",
                    "Invalid subnet",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                _subnetBox.Focus();
                _subnetBox.SelectAll();
                return;
            }

            PrepareRows(prefix, HostStatus.Scanning);
            Logger.Info("Scan started for " + prefix
                + ", threshold " + (int)_thresholdBox.Value + " s");
            BeginScan(SubnetInput.BuildAddresses(prefix), "Scanning...");
        }

        /// <summary>Starts a scanner for the given addresses and flips the UI state.</summary>
        private void BeginScan(string[] addresses, string stateText)
        {
            _scanRunning = true;
            _scanSequence++;
            int sequence = _scanSequence;
            _scanWatch.Restart();
            _lastFinishedUtc = null;
            _stateLabel.Text = stateText;
            SetScanningUi(true);

            Scanner scanner = new Scanner(
                addresses,
                (int)_thresholdBox.Value,
                result => PostResult(sequence, result),
                () => PostFinished(sequence));
            _scanner = scanner;
            scanner.Start();
        }

        private void StopScan()
        {
            if (!_scanRunning)
            {
                return;
            }

            Scanner scanner = _scanner;
            if (scanner != null)
            {
                scanner.Stop();
            }

            _scanSequence++;   // drop results still in flight
            _scanRunning = false;
            _scanWatch.Stop();
            _autoRepeatBox.Checked = false;
            _lastFinishedUtc = DateTime.UtcNow;
            Logger.Info("Scan stopped by user");

            MarkUnfinishedRowsStopped();
            SetScanningUi(false);
            UpdateCounters();
            UpdateDuration();
            _stateLabel.Text = "Stopped";
        }

        /// <summary>Worker-thread callback: marshal one result to the UI thread.</summary>
        private void PostResult(int sequence, HostResult result)
        {
            if (sequence != _scanSequence)
            {
                return;
            }

            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (sequence == _scanSequence)
                    {
                        ApplyResult(result);
                    }
                }));
            }
            catch (InvalidOperationException)
            {
                // Form is closing.
            }
        }

        private void PostFinished(int sequence)
        {
            try
            {
                BeginInvoke(new Action(() => OnScanFinished(sequence)));
            }
            catch (InvalidOperationException)
            {
                // Form is closing.
            }
        }

        private void OnScanFinished(int sequence)
        {
            if (sequence != _scanSequence)
            {
                return;
            }

            _scanRunning = false;
            _scanWatch.Stop();
            _lastFinishedUtc = DateTime.UtcNow;
            SetScanningUi(false);
            UpdateCounters();
            UpdateDuration();
            _stateLabel.Text = "Scan complete";
            Logger.Info("Scan complete in "
                + _scanWatch.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)
                + " s: " + _countsLabel.Text);
        }

        private void ApplyResult(HostResult result)
        {
            DataGridViewRow row;
            if (!_rowsByIp.TryGetValue(result.Ip, out row))
            {
                return;
            }

            for (int i = 0; i < _results.Length; i++)
            {
                if (_results[i] != null && _results[i].Ip == result.Ip)
                {
                    _results[i] = result;
                    break;
                }
            }

            row.Tag = result;
            RenderRow(row, result);
            row.Visible = !_problemsOnlyBox.Checked || result.Status != HostStatus.Ok;
            UpdateCounters();
        }

        private void PrepareRows(string prefix, HostStatus initialStatus)
        {
            string[] addresses = SubnetInput.BuildAddresses(prefix);
            _rowsByIp.Clear();

            for (int i = 0; i < addresses.Length; i++)
            {
                HostResult result = new HostResult(addresses[i]) { Status = initialStatus };
                _results[i] = result;

                DataGridViewRow row = _gridRows[i];
                row.Tag = result;
                row.Visible = true;
                _rowsByIp[addresses[i]] = row;
                RenderRow(row, result);
            }
        }

        private void MarkUnfinishedRowsStopped()
        {
            foreach (HostResult result in _results)
            {
                if (result.Status != HostStatus.Pending && result.Status != HostStatus.Scanning)
                {
                    continue;
                }

                result.Status = HostStatus.Pending;
                result.Message = "Stopped";
                RenderRow(_rowsByIp[result.Ip], result);
            }
        }

        private static void RenderRow(DataGridViewRow row, HostResult result)
        {
            bool measured = result.Status != HostStatus.Pending
                && result.Status != HostStatus.Scanning;

            row.Cells[ColIp].Value = result.Ip;
            row.Cells[ColPing].Value = measured ? (result.Pingable ? "Yes" : "No") : string.Empty;
            row.Cells[ColRtt].Value = measured && result.RttMs.HasValue
                ? result.RttMs.Value.ToString(CultureInfo.InvariantCulture)
                : string.Empty;
            row.Cells[ColType].Value = measured ? DeviceText(result.Device) : string.Empty;
            row.Cells[ColLocal].Value = result.RemoteLocal.HasValue
                ? result.RemoteLocal.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                : string.Empty;
            row.Cells[ColUtc].Value = result.RemoteUtc.HasValue
                ? result.RemoteUtc.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                : string.Empty;
            row.Cells[ColDrift].Value = result.DriftSeconds.HasValue
                ? result.DriftSeconds.Value.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture)
                : string.Empty;
            row.Cells[ColStatus].Value = StatusText(result.Status);
            row.Cells[ColMessage].Value = result.Message;
            row.Cells[ColChecked].Value = result.CheckedAt.HasValue
                ? result.CheckedAt.Value.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
                : string.Empty;

            row.DefaultCellStyle.BackColor = StatusColor(result.Status);
        }

        private void OnProblemsOnlyChanged(object sender, EventArgs e)
        {
            bool problemsOnly = _problemsOnlyBox.Checked;
            foreach (HostResult result in _results)
            {
                if (result == null)
                {
                    continue;
                }

                _rowsByIp[result.Ip].Visible = !problemsOnly || result.Status != HostStatus.Ok;
            }
        }

        private void OnAutoRepeatChanged(object sender, EventArgs e)
        {
            _intervalBox.Enabled = _autoRepeatBox.Checked && !_scanRunning;
        }

        private void OnCellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _scanRunning)
            {
                return;
            }

            HostResult result = _grid.Rows[e.RowIndex].Tag as HostResult;
            if (result == null)
            {
                return;
            }

            // Mark just this row as scanning; the other rows keep their values.
            result.Status = HostStatus.Scanning;
            result.Message = string.Empty;
            RenderRow(_rowsByIp[result.Ip], result);
            UpdateCounters();
            Logger.Info("Re-check started for " + result.Ip);

            BeginScan(new[] { result.Ip }, "Re-checking " + result.Ip);
        }

        private void OnGridKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.C)
            {
                CopySelectedRows();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        private void CopySelectedRows()
        {
            if (_grid.SelectedRows.Count == 0)
            {
                return;
            }

            StringBuilder builder = new StringBuilder();
            foreach (DataGridViewRow row in _grid.SelectedRows)
            {
                for (int i = 0; i < _grid.Columns.Count; i++)
                {
                    if (i > 0)
                    {
                        builder.Append('\t');
                    }

                    builder.Append(Convert.ToString(row.Cells[i].Value, CultureInfo.InvariantCulture));
                }

                builder.AppendLine();
            }

            try
            {
                Clipboard.SetText(builder.ToString());
            }
            catch (ExternalException)
            {
                MessageBox.Show(
                    this,
                    "The clipboard is busy. Try again.",
                    "Copy",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }

        private void OnSortCompare(object sender, DataGridViewSortCompareEventArgs e)
        {
            if (e.Column.Name == ColIp)
            {
                e.SortResult = CompareIp(
                    Convert.ToString(e.CellValue1, CultureInfo.InvariantCulture),
                    Convert.ToString(e.CellValue2, CultureInfo.InvariantCulture));
                e.Handled = true;
            }
            else if (e.Column.Name == ColRtt || e.Column.Name == ColDrift)
            {
                e.SortResult = CompareNumeric(
                    Convert.ToString(e.CellValue1, CultureInfo.InvariantCulture),
                    Convert.ToString(e.CellValue2, CultureInfo.InvariantCulture));
                e.Handled = true;
            }
        }

        private void OnClockTick(object sender, EventArgs e)
        {
            UpdateClock();

            if (_scanRunning)
            {
                UpdateDuration();
                return;
            }

            if (!_autoRepeatBox.Checked || !_lastFinishedUtc.HasValue)
            {
                return;
            }

            TimeSpan interval = TimeSpan.FromSeconds((int)_intervalBox.Value);
            if (DateTime.UtcNow - _lastFinishedUtc.Value < interval)
            {
                return;
            }

            // Never pop a validation dialog on a timer: just stop repeating.
            string prefix;
            if (!SubnetInput.TryParse(_subnetBox.Text, out prefix))
            {
                _autoRepeatBox.Checked = false;
                return;
            }

            StartScan();
        }

        private void UpdateClock()
        {
            DateTime now = DateTime.Now;
            _localClock.Text = "Operator: "
                + now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            _utcClock.Text = "UTC: "
                + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            _zoneClock.Text = "Timezone: " + TimeZoneInfo.Local.Id
                + " (" + FormatOffset(TimeZoneInfo.Local.GetUtcOffset(now)) + ")";
        }

        private void UpdateCounters()
        {
            int alive = 0;
            int ok = 0;
            int drift = 0;
            int pingOnly = 0;
            int unreachable = 0;
            int errors = 0;
            int done = 0;

            foreach (HostResult result in _results)
            {
                if (result == null)
                {
                    continue;
                }

                if (result.CheckedAt.HasValue)
                {
                    done++;
                }

                if (result.Pingable)
                {
                    alive++;
                }

                switch (result.Status)
                {
                    case HostStatus.Ok:
                        ok++;
                        break;
                    case HostStatus.Drift:
                        drift++;
                        break;
                    case HostStatus.PingOnly:
                        pingOnly++;
                        break;
                    case HostStatus.Unreachable:
                        unreachable++;
                        break;
                    case HostStatus.Error:
                    case HostStatus.AccessDenied:
                        errors++;
                        break;
                }
            }

            _countsLabel.Text = string.Format(
                CultureInfo.InvariantCulture,
                "Alive {0}  |  OK {1}  |  Drift {2}  |  Ping only {3}  |  Unreachable {4}  |  Error {5}",
                alive,
                ok,
                drift,
                pingOnly,
                unreachable,
                errors);
            _progressLabel.Text = done + " / " + _results.Length;
        }

        private void UpdateDuration()
        {
            _durationLabel.Text =
                _scanWatch.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s";
        }

        private void SetScanningUi(bool scanning)
        {
            _scanButton.Enabled = !scanning;
            _stopButton.Enabled = scanning;
            _subnetBox.Enabled = !scanning;
            _thresholdBox.Enabled = !scanning;
            _autoRepeatBox.Enabled = !scanning;
            _intervalBox.Enabled = !scanning && _autoRepeatBox.Checked;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _clockTimer.Stop();

            Scanner scanner = _scanner;
            if (scanner != null)
            {
                scanner.Stop();
            }

            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _clockTimer.Dispose();
            }

            base.Dispose(disposing);
        }

        private static Label MakeLabel(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Margin = new Padding(3, 9, 3, 3)
            };
        }

        private static DataGridViewTextBoxColumn MakeColumn(
            string name,
            string header,
            int fillWeight)
        {
            return new DataGridViewTextBoxColumn
            {
                Name = name,
                HeaderText = header,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.Automatic,
                FillWeight = fillWeight
            };
        }

        private static void EnableDoubleBuffer(DataGridView grid)
        {
            PropertyInfo property = typeof(DataGridView).GetProperty(
                "DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
            if (property != null)
            {
                property.SetValue(grid, true, null);
            }
        }

        private static string FormatOffset(TimeSpan offset)
        {
            string sign = offset < TimeSpan.Zero ? "-" : "+";
            TimeSpan magnitude = offset.Duration();
            return string.Format(
                CultureInfo.InvariantCulture,
                "UTC{0}{1:00}:{2:00}",
                sign,
                magnitude.Hours,
                magnitude.Minutes);
        }

        private static string DeviceText(DeviceKind device)
        {
            switch (device)
            {
                case DeviceKind.Windows:
                    return "Windows";
                case DeviceKind.Other:
                    return "Other";
                default:
                    return string.Empty;
            }
        }

        private static string StatusText(HostStatus status)
        {
            switch (status)
            {
                case HostStatus.Ok:
                    return "OK";
                case HostStatus.Drift:
                    return "DRIFT";
                case HostStatus.PingOnly:
                    return "PING ONLY";
                case HostStatus.AccessDenied:
                    return "ACCESS DENIED";
                case HostStatus.Unreachable:
                    return "UNREACHABLE";
                case HostStatus.Error:
                    return "ERROR";
                case HostStatus.Scanning:
                    return "SCANNING";
                default:
                    return "PENDING";
            }
        }

        private static Color StatusColor(HostStatus status)
        {
            switch (status)
            {
                case HostStatus.Ok:
                    return Color.FromArgb(198, 239, 206);
                case HostStatus.Drift:
                    return Color.FromArgb(255, 235, 156);
                case HostStatus.PingOnly:
                    return Color.FromArgb(224, 224, 224);
                case HostStatus.AccessDenied:
                    return Color.FromArgb(252, 200, 140);
                case HostStatus.Unreachable:
                case HostStatus.Error:
                    return Color.FromArgb(255, 199, 206);
                default:
                    return Color.White;
            }
        }

        private static int CompareIp(string a, string b)
        {
            string[] left = a.Split('.');
            string[] right = b.Split('.');

            for (int i = 0; i < 4; i++)
            {
                int difference = Octet(left, i) - Octet(right, i);
                if (difference != 0)
                {
                    return difference;
                }
            }

            return string.CompareOrdinal(a, b);
        }

        private static int Octet(string[] parts, int index)
        {
            if (index >= parts.Length)
            {
                return 0;
            }

            int value;
            return int.TryParse(
                parts[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                ? value
                : 0;
        }

        private static int CompareNumeric(string a, string b)
        {
            double left;
            double right;
            bool hasLeft = double.TryParse(
                a, NumberStyles.Float, CultureInfo.InvariantCulture, out left);
            bool hasRight = double.TryParse(
                b, NumberStyles.Float, CultureInfo.InvariantCulture, out right);

            if (!hasLeft && !hasRight)
            {
                return 0;
            }

            if (!hasLeft)
            {
                return -1;
            }

            if (!hasRight)
            {
                return 1;
            }

            return left.CompareTo(right);
        }
    }
}
