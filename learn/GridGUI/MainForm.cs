using System;
using System.Net.NetworkInformation;
using System.Threading;
using System.Windows.Forms;


class MainForm : Form
{
    
    readonly TextBox subnetBox = new TextBox { Text = "192.168.1", Left = 10, Top = 10, Width = 120 };
    readonly Button scanBtn = new Button { Text = "Scan", Left = 140, Top = 8 };
    readonly DataGridView grid = new DataGridView();
    readonly StatusStrip strip = new StatusStrip();
    readonly ToolStripStatusLabel statusLabel = new ToolStripStatusLabel("Ready");

    int done;   // shared counter, updated with Interlocked

    public MainForm()
    {
        Text = "Mini scanner";
        Width = 520; Height = 600;

        // Grid setup
        grid.Left = 10; grid.Top = 40;
        grid.Width = ClientSize.Width - 20;
        grid.Height = ClientSize.Height - 90;
        grid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        grid.ReadOnly = true;
        grid.AllowUserToAddRows = false;
        grid.RowHeadersVisible = false;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.Columns.Add("ip", "IP");
        grid.Columns.Add("status", "Status");
        grid.Columns.Add("rtt", "RTT (ms)");

        strip.Items.Add(statusLabel);

        Controls.AddRange(new Control[] { subnetBox, scanBtn, grid, strip });
        scanBtn.Click += OnScanClick;
    }

    void OnScanClick(object sender, EventArgs e)
    {
        string prefix = subnetBox.Text.Trim();   // UI thread: read the control now
        Logger.Info("Scan started, prefix " + prefix);
        scanBtn.Enabled = false;
        done = 0;

        // Pre-create all 254 rows so each worker knows which row is its own
        grid.Rows.Clear();
        for (int i = 1; i <= 254; i++)
            grid.Rows.Add(prefix + "." + i, "Pending", "");
        statusLabel.Text = "Scanning... 0 / 254";

        var gate = new SemaphoreSlim(32);   // max 32 pings at once

        for (int i = 1; i <= 254; i++)
        {
            int row = i - 1;                 // copy for the closure
            string ip = prefix + "." + i;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                gate.Wait();                 // wait for a free slot
                string status, rtt = "";
                try
                {
                    using (var p = new Ping())
                    {
                        var reply = p.Send(ip, 1000);
                        if (reply.Status == IPStatus.Success)
                        {
                            status = "Up";
                            rtt = reply.RoundtripTime.ToString();
                        }
                        else status = reply.Status.ToString();
                    }
                }
                catch (Exception ex) { status = "Error: " + ex.Message; Logger.Error("Ping failed for " + ip, ex);}
                finally { gate.Release(); }

                ReportResult(row, status, rtt);
            });
        }
    }

    void ReportResult(int row, string status, string rtt)
    {
        int n = Interlocked.Increment(ref done);
        if (IsDisposed) return;
        try
        {
            BeginInvoke(new Action(() =>
            {
                grid.Rows[row].Cells[1].Value = status;
                grid.Rows[row].Cells[2].Value = rtt;
                grid.Rows[row].DefaultCellStyle.BackColor =
                    status == "Up" ? System.Drawing.Color.LightGreen : System.Drawing.Color.White;

                statusLabel.Text = $"Scanning... {n} / 254";
                if (n == 254)
                {
                    Logger.Info("Scan finished");
                    statusLabel.Text = "Done";
                    scanBtn.Enabled = true;
                }
            }));
        }
        catch (InvalidOperationException) { }   // form closed meanwhile
    }
}