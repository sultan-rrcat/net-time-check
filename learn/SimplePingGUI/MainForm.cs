using System;
using System.Net.NetworkInformation;
using System.Threading;
using System.Windows.Forms;

class MainForm : Form
{
    readonly TextBox ipBox = new TextBox { Text="10.31.31.100", Left=10, Top=10, Width=150};
    readonly Button pingBtn = new Button { Text="Ping", Left=170, Top=8};
    readonly Label result = new Label {Left=10, Top=45, Width=300, Text="Ready"};

    public MainForm()
    {
        Text="My first GUI";
        Width=340; Height=140;
        Controls.AddRange(new Control[]{ipBox, pingBtn, result});
        pingBtn.Click += OnPingClick;
    }
    void OnPingClick(object sender, EventArgs e)
    {
        string ip = ipBox.Text.Trim();
        pingBtn.Enabled = false;
        result.Text="Pinging...";

        ThreadPool.QueueUserWorkItem(_ =>
        {
            string text;
            try
            {
                using(var p = new Ping())
                {
                    var reply = p.Send(ip, 1000);
                    text = reply.Status == IPStatus.Success ? $"Up, {reply.RoundtripTime} ms": reply.Status.ToString();
                }
            }
            catch (Exception ex){text = "Error: "+ex.Message;}

            BeginInvoke(new Action(() =>
            {
                result.Text = text;
                pingBtn.Enabled = true;
            }));
        });
    }
}