using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SanguoPlugin
{
    internal sealed class FloatingButtonForm : Form
    {
        private bool _hover;
        private bool _busy;
        private bool _dragging;
        private bool _dragMoved;
        private Point _dragStartScreen;
        private Point _dragStartForm;
        private Rectangle _lastAnchor = Rectangle.Empty;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _modeItem;

        public event EventHandler RewriteOrCancelRequested;
        public event EventHandler OpenSettingsRequested;
        public event EventHandler UndoRequested;
        public event EventHandler ToggleAnchorModeRequested;
        public event EventHandler HideFloatingRequested;
        public event EventHandler ExitRequested;
        public event Action<int, int, bool> PositionDragged;

        public FloatingButtonForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(145, 39, 27);
            ForeColor = Color.FromArgb(255, 249, 233);
            Cursor = Cursors.Hand;
            Text = "三国";

            int w = ScalePx(76);
            int h = ScalePx(32);
            Size = new Size(w, h);
            UpdateRoundRegion();

            _menu = new ContextMenuStrip();
            ToolStripMenuItem openItem = new ToolStripMenuItem("打开配置与测试");
            openItem.Click += delegate(object s, EventArgs e)
            {
                EventHandler hdl = OpenSettingsRequested;
                if (hdl != null) hdl(this, EventArgs.Empty);
            };
            _modeItem = new ToolStripMenuItem("切换为固定位置");
            _modeItem.Click += delegate(object s, EventArgs e)
            {
                EventHandler hdl = ToggleAnchorModeRequested;
                if (hdl != null) hdl(this, EventArgs.Empty);
            };
            ToolStripMenuItem hideItem = new ToolStripMenuItem("隐藏悬浮钮");
            hideItem.Click += delegate(object s, EventArgs e)
            {
                EventHandler hdl = HideFloatingRequested;
                if (hdl != null) hdl(this, EventArgs.Empty);
            };
            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出");
            exitItem.Click += delegate(object s, EventArgs e)
            {
                EventHandler hdl = ExitRequested;
                if (hdl != null) hdl(this, EventArgs.Empty);
            };

            _menu.Items.Add(openItem);
            _menu.Items.Add("回退上一版", null, delegate
            {
                EventHandler undo = UndoRequested;
                if (undo != null) undo(this, EventArgs.Empty);
            });
            _menu.Items.Add(_modeItem);
            _menu.Items.Add(hideItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(exitItem);
        }

        public bool IsBusy
        {
            get { return _busy; }
            set
            {
                if (_busy != value)
                {
                    _busy = value;
                    Invalidate();
                }
            }
        }

        public void SetAnchorModeLabel(bool isPinned)
        {
            _modeItem.Text = isPinned ? "切换为智能跟随" : "切换为固定位置";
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

        private int ScalePx(int basePx)
        {
            float scale = 1.0f;
            try
            {
                using (Graphics g = CreateGraphics())
                {
                    scale = g.DpiX / 96.0f;
                }
            }
            catch
            {
            }
            if (scale < 1.0f) scale = 1.0f;
            return (int)Math.Round(basePx * scale);
        }

        private void UpdateRoundRegion()
        {
            try
            {
                using (GraphicsPath gp = CreateRoundedRect(new Rectangle(0, 0, Width, Height), Height / 2))
                {
                    Region = new Region(gp);
                }
            }
            catch
            {
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateRoundRegion();
        }

        public void ShowAtClamped(int x, int y, Rectangle anchorRect)
        {
            _lastAnchor = anchorRect;
            Point clamped = ClampToWorkingArea(x, y);
            if (!Visible)
            {
                Location = clamped;
                Show();
                NativeMethods.SetWindowPos(
                    Handle,
                    NativeMethods.HWND_TOPMOST,
                    clamped.X,
                    clamped.Y,
                    Width,
                    Height,
                    NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
            }
            else if (Math.Abs(Left - clamped.X) >= 4 || Math.Abs(Top - clamped.Y) >= 4)
            {
                NativeMethods.SetWindowPos(
                    Handle,
                    NativeMethods.HWND_TOPMOST,
                    clamped.X,
                    clamped.Y,
                    Width,
                    Height,
                    NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOSIZE);
            }
        }

        public void HideQuietly()
        {
            if (Visible && !_dragging)
            {
                Hide();
            }
        }

        private Point ClampToWorkingArea(int x, int y)
        {
            Rectangle work = NativeMethods.GetWorkingAreaForPoint(new Point(x + Width / 2, y + Height / 2));
            int minX = work.Left + 4;
            int minY = work.Top + 4;
            int maxX = Math.Max(minX, work.Right - Width - 4);
            int maxY = Math.Max(minY, work.Bottom - Height - 4);
            int cx = Math.Max(minX, Math.Min(maxX, x));
            int cy = Math.Max(minY, Math.Min(maxY, y));
            return new Point(cx, cy);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _dragMoved = false;
                _dragStartScreen = Cursor.Position;
                _dragStartForm = Location;
                Capture = true;
            }
            else if (e.Button == MouseButtons.Right)
            {
                _menu.Show(Cursor.Position);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                Point cur = Cursor.Position;
                int dx = cur.X - _dragStartScreen.X;
                int dy = cur.Y - _dragStartScreen.Y;
                if (Math.Abs(dx) >= 5 || Math.Abs(dy) >= 5)
                {
                    _dragMoved = true;
                }
                if (_dragMoved)
                {
                    Point target = ClampToWorkingArea(_dragStartForm.X + dx, _dragStartForm.Y + dy);
                    NativeMethods.SetWindowPos(
                        Handle,
                        NativeMethods.HWND_TOPMOST,
                        target.X,
                        target.Y,
                        Width,
                        Height,
                        NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOSIZE);
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && _dragging)
            {
                _dragging = false;
                Capture = false;
                if (_dragMoved)
                {
                    Action<int, int, bool> dragHdl = PositionDragged;
                    if (dragHdl != null)
                    {
                        if (!_lastAnchor.IsEmpty)
                        {
                            dragHdl(Left - _lastAnchor.Left, Top - _lastAnchor.Top, true);
                        }
                        else
                        {
                            dragHdl(Left, Top, false);
                        }
                    }
                }
                else
                {
                    EventHandler clickHdl = (ModifierKeys & Keys.Shift) != 0 ? UndoRequested : RewriteOrCancelRequested;
                    if (clickHdl != null) clickHdl(this, EventArgs.Empty);
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.FromArgb(145, 39, 27));

            Color fillColor = _busy
                ? Color.FromArgb(110, 29, 20)
                : (_hover ? Color.FromArgb(168, 48, 34) : Color.FromArgb(145, 39, 27));
            Color borderColor = Color.FromArgb(223, 182, 92);
            Color textColor = Color.FromArgb(255, 249, 233);

            Rectangle rect = new Rectangle(1, 1, Width - 3, Height - 3);
            using (GraphicsPath gp = CreateRoundedRect(rect, (Height - 2) / 2))
            {
                using (SolidBrush br = new SolidBrush(fillColor))
                {
                    g.FillPath(br, gp);
                }
                using (Pen pen = new Pen(borderColor, 1.8f))
                {
                    g.DrawPath(pen, gp);
                }
            }

            string label = _busy ? "拟稿…" : "三国";
            using (Font font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold))
            {
                TextRenderer.DrawText(
                    g,
                    label,
                    font,
                    new Rectangle(0, 0, Width, Height),
                    textColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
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
