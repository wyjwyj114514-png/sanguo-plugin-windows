using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SanguoPlugin
{
    internal sealed class ToastForm : Form
    {
        private string _message = string.Empty;
        private readonly Timer _timer;

        public ToastForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(62, 24, 19);
            ForeColor = Color.FromArgb(255, 249, 233);
            Size = new Size(200, 34);

            _timer = new Timer();
            _timer.Interval = 2600;
            _timer.Tick += delegate(object s, EventArgs e)
            {
                _timer.Stop();
                Hide();
            };
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_NOACTIVATE
                    | NativeMethods.WS_EX_TOPMOST
                    | NativeMethods.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(NativeMethods.MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }

        public void ShowMessage(string message, Point nearPoint)
        {
            _message = (message ?? string.Empty).Trim();
            if (_message.Length == 0) return;
            if (_message.Length > 72) _message = _message.Substring(0, 72) + "…";

            using (Font font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Regular))
            {
                Size measured = TextRenderer.MeasureText(_message, font);
                int w = Math.Max(110, Math.Min(420, measured.Width + 28));
                int h = Math.Max(32, measured.Height + 14);
                Size = new Size(w, h);
            }
            UpdateRoundRegion();

            Rectangle work = NativeMethods.GetWorkingAreaForPoint(nearPoint);
            int x = nearPoint.X;
            int y = nearPoint.Y - Height - 8;
            if (x == 0 && y < 0)
            {
                x = work.Right - Width - 20;
                y = work.Bottom - Height - 20;
            }
            x = Math.Max(work.Left + 8, Math.Min(work.Right - Width - 8, x));
            y = Math.Max(work.Top + 8, Math.Min(work.Bottom - Height - 8, y));

            Location = new Point(x, y);
            if (!Visible) Show();
            NativeMethods.SetWindowPos(
                Handle,
                NativeMethods.HWND_TOPMOST,
                x,
                y,
                Width,
                Height,
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
            Invalidate();
            _timer.Stop();
            _timer.Start();
        }

        internal void UpdateRoundRegion()
        {
            try
            {
                using (GraphicsPath gp = CreateRoundedRect(new Rectangle(0, 0, Width, Height), 10))
                {
                    Region old = Region;
                    Region = new Region(gp);
                    if (old != null)
                    {
                        old.Dispose();
                    }
                }
            }
            catch
            {
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try
                {
                    _timer.Stop();
                    _timer.Dispose();
                }
                catch
                {
                }
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(62, 24, 19));

            Rectangle rect = new Rectangle(1, 1, Width - 3, Height - 3);
            using (GraphicsPath gp = CreateRoundedRect(rect, 9))
            {
                using (SolidBrush br = new SolidBrush(Color.FromArgb(62, 24, 19)))
                {
                    g.FillPath(br, gp);
                }
                using (Pen pen = new Pen(Color.FromArgb(223, 182, 92), 1.4f))
                {
                    g.DrawPath(pen, gp);
                }
            }
            using (Font font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Regular))
            {
                TextRenderer.DrawText(
                    g,
                    _message,
                    font,
                    new Rectangle(8, 0, Width - 16, Height),
                    Color.FromArgb(255, 249, 233),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }

        private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            if (d > bounds.Width) d = bounds.Width;
            if (d > bounds.Height) d = bounds.Height;
            path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
