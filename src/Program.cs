using System;
using System.Drawing;
using System.Windows.Forms;

namespace HelloWin
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var form = new Form { Text = "Hello", Width = 420, Height = 200 };

            var label = new Label
            {
                Text = "Hello12, World!12",
                AutoSize = true,
                Font = new Font("Segoe UI", 16),
                Location = new Point(20, 20)
            };

            var button = new Button
            {
                Text = "Show UTC time",
                Width = 160,
                Location = new Point(20, 90)
            };
            button.Click += (sender, e) =>
            {
                label.Text = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss") + " UTC";
            };

            form.Controls.Add(label);
            form.Controls.Add(button);
            Application.Run(form);
        }
    }
}