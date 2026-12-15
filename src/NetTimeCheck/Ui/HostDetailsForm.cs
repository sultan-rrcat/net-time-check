using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NetTimeCheck
{
    /// <summary>
    /// Code-built, modeless window with the structured details of one host.
    /// MainForm owns the only instance and pushes fresh results into it, so a
    /// re-check started from the grid shows up here as it completes. The
    /// content itself comes from <see cref="HostDetailsModel"/>; this class only
    /// renders label/value rows.
    /// </summary>
    public class HostDetailsForm : Form
    {
        private const int DefaultWindowWidth = 560;
        private const int DefaultWindowHeight = 700;
        private const int MinimumWindowWidth = 440;
        private const int MinimumWindowHeight = 320;
        private const int LabelColumnWidth = 130;
        private const int BodySidePadding = 10;
        private const int ValueWrapPadding = 26;     // label column, padding, scrollbar
        private const int MinimumValueWidth = 160;
        private const float HeadingSizeDelta = 2F;

        private readonly Label _heading = new Label();
        private readonly Label _summary = new Label();
        private readonly Panel _body = new Panel();
        private readonly FlowLayoutPanel _buttons = new FlowLayoutPanel();
        private readonly Button _copyButton = new Button();
        private readonly Button _closeButton = new Button();
        private readonly Font _headingFont;
        private readonly Font _sectionFont;
        private readonly List<Label> _valueLabels = new List<Label>();

        private string _ip = string.Empty;
        private string _plainText = string.Empty;

        public HostDetailsForm(Form owner)
        {
            AutoScaleMode = AutoScaleMode.Dpi;

            // Own copy of the owner's font: each form disposes its own fonts,
            // so closing order can never leave a disposed handle behind.
            Font sourceFont = owner != null ? owner.Font : SystemFonts.MessageBoxFont;
            Font = new Font(sourceFont.FontFamily, sourceFont.SizeInPoints);
            _headingFont = new Font(Font.FontFamily, Font.SizeInPoints + HeadingSizeDelta, FontStyle.Bold);
            _sectionFont = new Font(Font, FontStyle.Bold);

            Text = "Host details";
            Size = new Size(DefaultWindowWidth, DefaultWindowHeight);
            MinimumSize = new Size(MinimumWindowWidth, MinimumWindowHeight);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;

            BuildLayout();
            WireEvents();
        }

        /// <summary>IP of the host on display; MainForm routes results by it.</summary>
        public string Ip
        {
            get { return _ip; }
        }

        /// <summary>
        /// Replaces the content. Called before the first Show and again for every
        /// result of the same host, so an open window follows a re-check.
        /// </summary>
        public void UpdateDetails(HostResult result, HostNameEntry entry)
        {
            if (result == null || IsDisposed)
            {
                return;
            }

            List<HostDetailsModel.Section> sections = HostDetailsModel.Build(result, entry);

            _ip = result.Ip;
            _plainText = HostDetailsModel.ToPlainText(sections);
            Text = HostDetailsModel.WindowTitle(result);
            _heading.Text = result.Ip;
            _summary.Text = HostDetailsModel.StatusText(result.Status)
                + "  |  " + (result.Classification != null ? result.Classification.Label : "Unknown")
                + "  |  " + HostDetailsModel.PingText(result);

            RebuildBody(sections);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _headingFont.Dispose();
                _sectionFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private void BuildLayout()
        {
            _heading.Font = _headingFont;
            _heading.AutoSize = true;
            _heading.Margin = new Padding(0, 0, 0, 2);

            _summary.AutoSize = true;
            _summary.ForeColor = SystemColors.GrayText;
            _summary.Margin = new Padding(0, 0, 0, 4);

            TableLayoutPanel header = new TableLayoutPanel
            {
                ColumnCount = 1,
                RowCount = 2,
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            header.Controls.Add(_heading, 0, 0);
            header.Controls.Add(_summary, 0, 1);

            _body.Dock = DockStyle.Fill;
            _body.AutoScroll = true;
            _body.Margin = Padding.Empty;
            _body.Padding = Padding.Empty;

            _copyButton.Text = "Copy all";
            _copyButton.AutoSize = true;
            _copyButton.Margin = new Padding(6, 0, 0, 0);

            _closeButton.Text = "Close";
            _closeButton.AutoSize = true;
            _closeButton.Margin = new Padding(6, 0, 0, 0);

            // RightToLeft: the first control added sits at the far right.
            _buttons.AutoSize = true;
            _buttons.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _buttons.Dock = DockStyle.Fill;
            _buttons.FlowDirection = FlowDirection.RightToLeft;
            _buttons.WrapContents = false;
            _buttons.Margin = new Padding(0, 8, 0, 0);
            _buttons.Controls.Add(_closeButton);
            _buttons.Controls.Add(_copyButton);

            TableLayoutPanel root = new TableLayoutPanel
            {
                ColumnCount = 1,
                RowCount = 3,
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.Controls.Add(header, 0, 0);
            root.Controls.Add(_body, 0, 1);
            root.Controls.Add(_buttons, 0, 2);

            Padding = new Padding(10);
            Controls.Add(root);
            CancelButton = _closeButton;
        }

        private void WireEvents()
        {
            _closeButton.Click += OnCloseClick;
            _copyButton.Click += OnCopyClick;
            _body.Resize += OnBodyResize;
        }

        private void OnCloseClick(object sender, EventArgs e)
        {
            Close();
        }

        private void OnBodyResize(object sender, EventArgs e)
        {
            ApplyWrapWidth();
        }

        private void OnCopyClick(object sender, EventArgs e)
        {
            if (_plainText.Length == 0)
            {
                return;
            }

            try
            {
                Clipboard.SetText(_plainText);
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

        private void RebuildBody(List<HostDetailsModel.Section> sections)
        {
            _body.SuspendLayout();
            try
            {
                _valueLabels.Clear();
                while (_body.Controls.Count > 0)
                {
                    Control old = _body.Controls[0];
                    _body.Controls.Remove(old);
                    old.Dispose();
                }

                TableLayoutPanel stack = new TableLayoutPanel
                {
                    ColumnCount = 1,
                    Dock = DockStyle.Top,
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    Margin = Padding.Empty,
                    Padding = new Padding(BodySidePadding, 0, BodySidePadding, 0)
                };
                stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

                foreach (HostDetailsModel.Section section in sections)
                {
                    stack.Controls.Add(MakeSectionTitle(section.Title));
                    stack.Controls.Add(MakeSectionFields(section));
                }

                _body.Controls.Add(stack);
                ApplyWrapWidth();
            }
            finally
            {
                _body.ResumeLayout(true);
            }
        }

        private Label MakeSectionTitle(string title)
        {
            return new Label
            {
                Text = title,
                AutoSize = true,
                Font = _sectionFont,
                Margin = new Padding(0, 8, 0, 4)
            };
        }

        private TableLayoutPanel MakeSectionFields(HostDetailsModel.Section section)
        {
            TableLayoutPanel fields = new TableLayoutPanel
            {
                ColumnCount = 2,
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LabelColumnWidth));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            int row = 0;
            foreach (HostDetailsModel.Field field in section.Fields)
            {
                fields.Controls.Add(MakeValueLabel(field.Label, SystemColors.GrayText), 0, row);
                fields.Controls.Add(MakeValueLabel(field.Value, SystemColors.ControlText), 1, row);
                row++;
            }

            return fields;
        }

        private Label MakeValueLabel(string text, Color color)
        {
            Label label = new Label
            {
                Text = text,
                AutoSize = true,
                ForeColor = color,
                Margin = new Padding(0, 2, 8, 2)
            };

            if (color == SystemColors.ControlText)
            {
                // Values may be long (evidence, MAC + vendor); let them wrap with
                // the window instead of forcing a horizontal scrollbar.
                label.MaximumSize = new Size(ValueWidth(), 0);
                _valueLabels.Add(label);
            }

            return label;
        }

        private void ApplyWrapWidth()
        {
            int width = ValueWidth();
            foreach (Label label in _valueLabels)
            {
                label.MaximumSize = new Size(width, 0);
            }
        }

        private int ValueWidth()
        {
            return Math.Max(
                MinimumValueWidth,
                _body.ClientSize.Width - LabelColumnWidth - ValueWrapPadding);
        }
    }
}
