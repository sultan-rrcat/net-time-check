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
        private const string ColType = "type";
        private const string HostName = "hostname";
        private const string ColLocal = "remoteLocal";
        private const string ColUtc = "remoteUtc";
        private const string ColDrift = "drift";
        private const string ColStatus = "status";
        private const string ColMessage = "message";
        private const string ColChecked = "checked";

        private const string DetailsHint =
            "Select a host to see the evidence behind its System Type (approx.). "
            + "Turn on Deep identify before scanning for ports, MAC vendor, NetBIOS and SMB details.";
        private readonly Dictionary<string, string> _hostnames = new Dictionary<string, string>();
        private bool _hostNameSaveErrorShown;
        private readonly TextBox _subnetBox = new TextBox();
        private readonly NumericUpDown _thresholdBox = new NumericUpDown();
        private readonly CheckBox _autoRepeatBox = new CheckBox();
        private readonly NumericUpDown _intervalBox = new NumericUpDown();
        private readonly CheckBox _deepIdentifyBox = new CheckBox();
        private readonly CheckBox _problemsOnlyBox = new CheckBox();
        private readonly Button _scanButton = new Button();
        private readonly Button _stopButton = new Button();
        private readonly Button _logsButton = new Button();

        private readonly Label _localClock = new Label();
        private readonly Label _utcClock = new Label();
        private readonly Label _zoneClock = new Label();

        private readonly DataGridView _grid = new DataGridView();
        private readonly TextBox _detailsBox = new TextBox();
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
            LoadHostNames();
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
            _grid.ReadOnly = false; //to make hostname field editble
            _grid.EditMode = DataGridViewEditMode.EditProgrammatically;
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
            _grid.Columns.Add(MakeColumn(ColPing, "Ping", 100));
            _grid.Columns.Add(MakeColumn(HostName, "Hostname", 60));
            _grid.Columns.Add(MakeColumn(ColType, "System Type (approx.)", 120));
            _grid.Columns.Add(MakeColumn(ColLocal, "Remote Time (local)", 140));
            _grid.Columns.Add(MakeColumn(ColUtc, "Remote Time (UTC)", 140));
            _grid.Columns.Add(MakeColumn(ColDrift, "Drift (s)", 65));
            _grid.Columns.Add(MakeColumn(ColStatus, "Status", 100));
            _grid.Columns.Add(MakeColumn(ColMessage, "Message", 150));
            _grid.Columns.Add(MakeColumn(ColChecked, "Last Checked", 90));

            foreach (DataGridViewColumn col in _grid.Columns)
            {
                col.ReadOnly = col.Name != HostName;
            }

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
                RowCount = 5
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 130F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            root.Controls.Add(BuildToolbar(), 0, 0);
            root.Controls.Add(BuildHeader(), 0, 1);
            root.Controls.Add(_grid, 0, 2);
            root.Controls.Add(BuildDetailsPanel(), 0, 3);
            root.Controls.Add(BuildStatusStrip(), 0, 4);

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

            _deepIdentifyBox.Text = "Deep identify";
            _deepIdentifyBox.AutoSize = true;
            _deepIdentifyBox.Checked = false;
            _deepIdentifyBox.Margin = new Padding(14, 9, 3, 3);
            bar.Controls.Add(_deepIdentifyBox);

            _problemsOnlyBox.Text = "Problems only";
            _problemsOnlyBox.AutoSize = true;
            _problemsOnlyBox.Margin = new Padding(14, 9, 3, 3);
            bar.Controls.Add(_problemsOnlyBox);

            return bar;
        }

        private GroupBox BuildDetailsPanel()
        {
            GroupBox box = new GroupBox
            {
                Text = "Selected host details",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 0, 4),
                Padding = new Padding(6)
            };

            _detailsBox.Dock = DockStyle.Fill;
            _detailsBox.Multiline = true;
            _detailsBox.ReadOnly = true;
            _detailsBox.ScrollBars = ScrollBars.Vertical;
            _detailsBox.BorderStyle = BorderStyle.None;
            _detailsBox.BackColor = Color.White;
            _detailsBox.TabStop = false;
            _detailsBox.Text = DetailsHint;
            box.Controls.Add(_detailsBox);
            return box;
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
            _grid.SelectionChanged += OnSelectionChanged;
            _problemsOnlyBox.CheckedChanged += OnProblemsOnlyChanged;
            _autoRepeatBox.CheckedChanged += OnAutoRepeatChanged;
            _clockTimer.Tick += OnClockTick;
            _grid.CellEndEdit += OnCellEndEdit;
        }

        private void LoadHostNames()
        {
            _hostnames.Clear();
            foreach (KeyValuePair<string, string> pair in HostNameStore.Load())
            {
                _hostnames[pair.Key] = pair.Value;
            }
        }

        /// <summary>
        /// Saves a hostname as soon as the operator finishes editing, so the file
        /// stays the source of truth even if the app is closed without warning.
        /// </summary>
        private void OnCellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0
                || e.ColumnIndex < 0
                || _grid.Columns[e.ColumnIndex].Name != HostName)
            {
                return;
            }

            DataGridViewRow row = _grid.Rows[e.RowIndex];
            HostResult result = row.Tag as HostResult;
            if (result == null)
            {
                return;
            }

            string text = Convert.ToString(row.Cells[HostName].Value, CultureInfo.InvariantCulture);
            text = (text ?? string.Empty).Trim();

            string existing;
            bool hadName = _hostnames.TryGetValue(result.Ip, out existing);
            if (text.Length == 0)
            {
                if (!hadName)
                {
                    return;
                }

                _hostnames.Remove(result.Ip);
            }
            else
            {
                if (hadName && string.Equals(existing, text, StringComparison.Ordinal))
                {
                    return;
                }

                _hostnames[result.Ip] = text;
            }

            row.Cells[HostName].Value = text;   // show the trimmed value that was saved

            string error;
            if (!HostNameStore.Save(_hostnames, out error))
            {
                ShowHostNameSaveError(error);
            }
        }

        private void ShowHostNameSaveError(string message)
        {
            if (_hostNameSaveErrorShown)
            {
                return;
            }

            _hostNameSaveErrorShown = true;
            MessageBox.Show(
                this,
                "The hostname was changed for this run, but it could not be saved to:"
                    + Environment.NewLine + HostNameStore.FilePath
                    + Environment.NewLine + Environment.NewLine + message,
                "Hostname file",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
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
                + ", threshold " + (int)_thresholdBox.Value + " s"
                + (_deepIdentifyBox.Checked ? ", deep identify on" : string.Empty));
            BeginScan(SubnetInput.BuildAddresses(prefix), "Scanning...");
        }

        /// <summary>Starts a scanner for the given addresses and flips the UI state.</summary>
        private void BeginScan(string[] addresses, string stateText)
        {
            _grid.EndEdit();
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
                () => PostFinished(sequence),
                _deepIdentifyBox.Checked);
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
            if (row.Selected)
            {
                UpdateDetails();
            }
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

            UpdateDetails();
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

            UpdateDetails();
        }

        private void RenderRow(DataGridViewRow row, HostResult result)
        {
            string name;
            row.Cells[HostName].Value = _hostnames.TryGetValue(result.Ip, out name) ? name : string.Empty;
            bool measured = result.Status != HostStatus.Pending
                && result.Status != HostStatus.Scanning;

            row.Cells[ColIp].Value = result.Ip;
            row.Cells[ColPing].Value = measured ? PingText(result) : string.Empty;
            row.Cells[ColType].Value = measured && result.Classification != null
                ? result.Classification.Label
                : string.Empty;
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

            UpdateDetails();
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
            if (_grid.Columns[e.ColumnIndex].Name == HostName)
            {
                _grid.CurrentCell = _grid.Rows[e.RowIndex].Cells[e.ColumnIndex];
                _grid.BeginEdit(true);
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
            // While a hostname cell is being edited, Ctrl+C belongs to the editor.
            if (_grid.IsCurrentCellInEditMode)
            {
                return;
            }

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
            else if (e.Column.Name == ColPing)
            {
                e.SortResult = ComparePing(
                    Convert.ToString(e.CellValue1, CultureInfo.InvariantCulture),
                    Convert.ToString(e.CellValue2, CultureInfo.InvariantCulture));
                e.Handled = true;
            }
            else if (e.Column.Name == ColDrift)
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
            _deepIdentifyBox.Enabled = !scanning;
            _intervalBox.Enabled = !scanning && _autoRepeatBox.Checked;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _grid.EndEdit();   // commit a hostname that was still being typed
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

        private static string PingText(HostResult result)
        {
            if (!result.Pingable)
            {
                return "Offline";
            }

            return result.RttMs.HasValue
                ? "Online (" + result.RttMs.Value.ToString(CultureInfo.InvariantCulture) + " ms)"
                : "Online";
        }

        private void OnSelectionChanged(object sender, EventArgs e)
        {
            UpdateDetails();
        }

        /// <summary>Shows the evidence behind the selected row's System Type.</summary>
        private void UpdateDetails()
        {
            _detailsBox.Text = _grid.SelectedRows.Count == 0
                ? DetailsHint
                : BuildDetailsText(_grid.SelectedRows[0].Tag as HostResult);
        }

        private static string BuildDetailsText(HostResult result)
        {
            if (result == null)
            {
                return DetailsHint;
            }

            if (result.Status == HostStatus.Pending || result.Status == HostStatus.Scanning)
            {
                return result.Ip + " - not measured yet. Start a scan.";
            }

            HostFingerprint fingerprint = result.Fingerprint ?? new HostFingerprint();
            SystemClassification classification = result.Classification;

            StringBuilder text = new StringBuilder();
            text.Append("System type: ")
                .Append(classification != null ? classification.Label : "Unknown")
                .Append(" (")
                .Append(ConfidenceText(
                    classification != null ? classification.Confidence : Confidence.Low))
                .AppendLine(" confidence)");
            text.Append("Deep identify: ")
                .AppendLine(fingerprint.DeepIdentify ? "on" : "off");
            text.Append("Evidence: ")
                .AppendLine(classification != null ? classification.Evidence : "none");

            if (fingerprint.MacAddress.Length > 0)
            {
                text.Append("MAC: ").Append(fingerprint.MacAddress);
                if (fingerprint.MacVendor.Length > 0)
                {
                    text.Append(" (").Append(fingerprint.MacVendor).Append(')');
                }

                text.AppendLine();
            }

            if (fingerprint.OpenPorts.Count > 0)
            {
                text.Append("Open ports: ").AppendLine(JoinPorts(fingerprint.OpenPorts));
            }

            if (fingerprint.NetBiosName.Length > 0 || fingerprint.NetBiosDomain.Length > 0)
            {
                text.Append("Detected (NetBIOS): ");
                if (fingerprint.NetBiosName.Length > 0)
                {
                    text.Append(fingerprint.NetBiosName);
                }

                if (fingerprint.NetBiosDomain.Length > 0)
                {
                    if (fingerprint.NetBiosName.Length > 0)
                    {
                        text.Append(" / ");
                    }

                    text.Append(fingerprint.NetBiosDomain);
                }

                if (fingerprint.NetBiosDomainController)
                {
                    text.Append(" / domain controller");
                }

                text.AppendLine();
            }

            if (fingerprint.SmbName.Length > 0)
            {
                text.Append("Detected (SMB): ")
                    .Append(fingerprint.SmbName)
                    .Append(" / OS ")
                    .Append(fingerprint.SmbVersionMajor.ToString(CultureInfo.InvariantCulture))
                    .Append('.')
                    .Append(fingerprint.SmbVersionMinor.ToString(CultureInfo.InvariantCulture));
                if (fingerprint.SmbDomainController)
                {
                    text.Append(" / domain controller");
                }

                if (fingerprint.SmbTimeSource)
                {
                    text.Append(" / time source");
                }

                if (fingerprint.SmbPrintServer)
                {
                    text.Append(" / print server");
                }

                text.AppendLine();
            }

            text.Append("Time source: ").Append(TimeSourceText(result));
            return text.ToString().TrimEnd();
        }

        private static string TimeSourceText(HostResult result)
        {
            string message = string.IsNullOrEmpty(result.Message) ? "none" : result.Message;
            if (!result.RemoteUtc.HasValue || !result.DriftSeconds.HasValue)
            {
                return message;
            }

            return message + " (drift "
                + result.DriftSeconds.Value.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture)
                + " s)";
        }

        private static string JoinPorts(List<int> ports)
        {
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < ports.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(", ");
                }

                builder.Append(ports[i].ToString(CultureInfo.InvariantCulture));
            }

            return builder.ToString();
        }

        private static string ConfidenceText(Confidence confidence)
        {
            switch (confidence)
            {
                case Confidence.High:
                    return "high";
                case Confidence.Medium:
                    return "medium";
                default:
                    return "low";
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
            // Four light colors only: online + on time, online + out of sync,
            // online + no time source, offline. Pending/scanning stay white.
            switch (status)
            {
                case HostStatus.Ok:
                    return Color.FromArgb(198, 239, 206);   // light green
                case HostStatus.Drift:
                    return Color.FromArgb(255, 199, 206);   // light red
                case HostStatus.PingOnly:
                case HostStatus.AccessDenied:
                case HostStatus.Error:
                    return Color.FromArgb(255, 235, 156);   // light yellow
                case HostStatus.Unreachable:
                    return Color.FromArgb(224, 224, 224);   // light grey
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

        private static int ComparePing(string a, string b)
        {
            // Blank rows first, then Online sorted by RTT, then Offline.
            bool blankA = string.IsNullOrEmpty(a);
            bool blankB = string.IsNullOrEmpty(b);
            if (blankA || blankB)
            {
                if (blankA == blankB)
                {
                    return 0;
                }

                return blankA ? -1 : 1;
            }

            bool onlineA = a.StartsWith("Online", StringComparison.Ordinal);
            bool onlineB = b.StartsWith("Online", StringComparison.Ordinal);
            if (onlineA != onlineB)
            {
                return onlineA ? -1 : 1;
            }

            return CompareNumeric(RttPart(a), RttPart(b));
        }

        private static string RttPart(string text)
        {
            int open = text.IndexOf('(');
            int space = open < 0 ? -1 : text.IndexOf(' ', open + 1);
            if (open < 0 || space < 0)
            {
                return string.Empty;
            }

            return text.Substring(open + 1, space - open - 1);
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
