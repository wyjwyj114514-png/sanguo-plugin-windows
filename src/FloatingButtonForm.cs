using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SanguoPlugin
{
    /// <summary>
    /// 古风悬浮钮：朱漆牌匾 + 双线金框（切角内框）+ 隶书「三國」+ 两侧金菱。
    /// 使用 per-pixel alpha 分层窗口（UpdateLayeredWindow）绘制，边缘抗锯齿并带柔和投影。
    /// </summary>
    internal sealed class FloatingButtonForm : Form
    {
        // ---- 配色（朱漆 / 鎏金 / 宣纸 / 松烟墨） ----
        internal static readonly Color Lacquer = Color.FromArgb(145, 39, 27);
        private static readonly Color LacquerTop = Color.FromArgb(182, 56, 38);
        private static readonly Color LacquerBottom = Color.FromArgb(118, 28, 18);
        private static readonly Color LacquerHoverTop = Color.FromArgb(198, 68, 46);
        private static readonly Color LacquerHoverBottom = Color.FromArgb(136, 34, 22);
        private static readonly Color LacquerBusyTop = Color.FromArgb(132, 36, 24);
        private static readonly Color LacquerBusyBottom = Color.FromArgb(86, 20, 12);
        private static readonly Color Gold = Color.FromArgb(223, 182, 92);
        private static readonly Color GoldBright = Color.FromArgb(244, 212, 128);
        private static readonly Color GoldTextTop = Color.FromArgb(255, 246, 214);
        private static readonly Color GoldTextBottom = Color.FromArgb(236, 196, 112);
        internal static readonly Color Paper = Color.FromArgb(255, 249, 233);
        internal static readonly Color Ink = Color.FromArgb(55, 36, 28);
        internal static readonly Color InkMuted = Color.FromArgb(140, 120, 105);

        private const string IdleLabel = "三國";
        private const string BusyLabel = "拟稿";
        private const string IdleTip = "单击：改写为三国台词\n长按或右键：弹出回退/反悔菜单\nShift+单击：回退　Ctrl+Shift+单击：反悔\n左右拖动：调整水平位置";
        private const string BusyTip = "正在拟稿，单击可取消";

        private static FontFamily s_titleFamily;
        private static bool s_titleIsCalligraphy;

        private bool _hover;
        private bool _busy;
        private bool _pressed;
        private bool _dragging;
        private bool _dragMoved;
        private Point _dragStartScreen;
        private Point _dragStartForm;
        private int _railMinX;
        private int _railMaxX;
        private int _railY;
        private readonly ContextMenuStrip _menu;
        private readonly Timer _anim;
        private readonly Timer _longPressTimer;
        private bool _longPressOpened;
        private readonly ToolTip _tip;
        private int _animTick;

        // 布局（物理像素）
        private readonly float _scale;
        private readonly int _padL, _padT, _padR, _padB, _plateW, _plateH;

        // 静态底板缓存（避免每帧重复绘制投影/渐变/矢量字路径）
        private Bitmap _cacheIdle;
        private Bitmap _cacheHover;
        private Bitmap _cachePressed;
        private Bitmap _cacheBusyBg;
        private Bitmap _cacheBusyFg;
        private Bitmap _animFrame;
        private GraphicsPath _cacheBusyPlatePath;

        public event EventHandler RewriteOrCancelRequested;
        public event EventHandler OpenSettingsRequested;
        public event EventHandler UndoRequested;
        public event EventHandler RedoRequested;
        public event EventHandler HideFloatingRequested;
        public event EventHandler ExitRequested;
        public event Action<double> HorizontalPositionDragged;

        public IntPtr MenuTargetHwnd { get; private set; }

        public void ClearMenuTarget()
        {
            MenuTargetHwnd = IntPtr.Zero;
        }

        private void ShowContextMenuAt(Point screenPos)
        {
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg != IntPtr.Zero && fg != Handle && (!_menu.IsHandleCreated || fg != _menu.Handle))
            {
                MenuTargetHwnd = fg;
            }
            _menu.Show(screenPos);
        }

        private void DispatchAfterMenuClose(EventHandler handler)
        {
            _menu.Close();
            if (handler == null) return;
            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke(new Action(delegate { handler(this, EventArgs.Empty); }));
            }
            else
            {
                handler(this, EventArgs.Empty);
            }
        }

        public FloatingButtonForm() : this(0f)
        {
        }

        private FloatingButtonForm(float forcedScale)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Lacquer;
            ForeColor = Paper;
            Cursor = Cursors.Hand;
            Text = "三国";

            _scale = forcedScale > 0f ? forcedScale : ScreenScale();
            _plateW = Px(86);
            _plateH = Px(32);
            _padL = Px(5);
            _padR = Px(5);
            _padT = Px(3);
            _padB = Px(7);
            Size = new Size(_plateW + _padL + _padR, _plateH + _padT + _padB);

            _anim = new Timer();
            _anim.Interval = 55;
            _anim.Tick += delegate
            {
                _animTick++;
                Render();
            };

            _longPressTimer = new Timer();
            _longPressTimer.Interval = 450;
            _longPressTimer.Tick += delegate
            {
                _longPressTimer.Stop();
                if (_dragging && !_dragMoved && !_busy && !IsDisposed)
                {
                    _dragging = false;
                    _pressed = false;
                    Capture = false;
                    _longPressOpened = true;
                    Cursor = Cursors.Hand;
                    Render();
                    ShowContextMenuAt(PointToScreen(new Point(0, Height)));
                }
            };

            _tip = new ToolTip();
            _tip.InitialDelay = 900;
            _tip.ReshowDelay = 400;
            _tip.AutoPopDelay = 6000;
            _tip.ShowAlways = true;
            _tip.SetToolTip(this, IdleTip);

            _menu = new ContextMenuStrip();
            _menu.ShowImageMargin = false;
            _menu.Renderer = new PaperMenuRenderer();
            _menu.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
            _menu.Padding = new Padding(2, 4, 2, 4);

            ToolStripLabel header = new ToolStripLabel(IdleLabel + " · 台词改写");
            header.Font = CreateTitleFont(11f);
            header.ForeColor = Lacquer;
            header.Margin = new Padding(6, 2, 6, 4);

            ToolStripMenuItem undoItem = NewItem("回退上一版", "Shift+单击", delegate
            {
                DispatchAfterMenuClose(UndoRequested);
            });
            ToolStripMenuItem redoItem = NewItem("反悔（恢复改写）", "Ctrl+Shift+单击", delegate
            {
                DispatchAfterMenuClose(RedoRequested);
            });
            ToolStripMenuItem openItem = NewItem("打开配置与测试", null, delegate
            {
                EventHandler hdl = OpenSettingsRequested;
                if (hdl != null) hdl(this, EventArgs.Empty);
            });
            ToolStripMenuItem hideItem = NewItem("隐藏悬浮钮", null, delegate
            {
                EventHandler hdl = HideFloatingRequested;
                if (hdl != null) hdl(this, EventArgs.Empty);
            });
            ToolStripMenuItem exitItem = NewItem("退出", null, delegate
            {
                EventHandler hdl = ExitRequested;
                if (hdl != null) hdl(this, EventArgs.Empty);
            });

            _menu.Items.Add(header);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(undoItem);
            _menu.Items.Add(redoItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(openItem);
            _menu.Items.Add(hideItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(exitItem);
        }

        private static ToolStripMenuItem NewItem(string text, string hint, EventHandler onClick)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(text);
            item.Padding = new Padding(6, 3, 6, 3);
            if (!string.IsNullOrEmpty(hint)) item.ShortcutKeyDisplayString = hint;
            item.Click += onClick;
            return item;
        }

        public bool IsBusy
        {
            get { return _busy; }
            set
            {
                if (_busy == value) return;
                _busy = value;
                _animTick = 0;
                if (_busy) _anim.Start(); else _anim.Stop();
                try { _tip.SetToolTip(this, _busy ? BusyTip : IdleTip); } catch { }
                Render();
            }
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
                    | NativeMethods.WS_EX_TOOLWINDOW
                    | Layered.WS_EX_LAYERED;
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

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Render();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // 分层窗口由 UpdateLayeredWindow 提供像素，不走 GDI 背景。
        }

        protected override void OnPaint(PaintEventArgs e)
        {
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _anim.Stop(); _anim.Dispose(); } catch { }
                try { _longPressTimer.Stop(); _longPressTimer.Dispose(); } catch { }
                try { _tip.Dispose(); } catch { }
                try { _menu.Dispose(); } catch { }
                DisposeCaches();
            }
            base.Dispose(disposing);
        }

        private void DisposeCaches()
        {
            if (_cacheIdle != null) { _cacheIdle.Dispose(); _cacheIdle = null; }
            if (_cacheHover != null) { _cacheHover.Dispose(); _cacheHover = null; }
            if (_cachePressed != null) { _cachePressed.Dispose(); _cachePressed = null; }
            if (_cacheBusyBg != null) { _cacheBusyBg.Dispose(); _cacheBusyBg = null; }
            if (_cacheBusyFg != null) { _cacheBusyFg.Dispose(); _cacheBusyFg = null; }
            if (_animFrame != null) { _animFrame.Dispose(); _animFrame = null; }
            if (_cacheBusyPlatePath != null) { _cacheBusyPlatePath.Dispose(); _cacheBusyPlatePath = null; }
        }

        private static float ScreenScale()
        {
            float scale = 1.0f;
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    scale = g.DpiX / 96.0f;
                }
            }
            catch
            {
            }
            if (scale < 1.0f) scale = 1.0f;
            return scale;
        }

        private int Px(int basePx)
        {
            return (int)Math.Round(basePx * _scale);
        }

        private float Pf(float basePx)
        {
            return basePx * _scale;
        }

        internal static Point ComputeTrackPosition(Rectangle track, Rectangle work, double barX, int width, int height, int padL, int padT, int padR, int padB, int gap, out int minX, out int maxX)
        {
            int plateW = Math.Max(1, width - padL - padR);
            int plateH = Math.Max(1, height - padT - padB);
            int workMinX = work.Left + 4 - padL;
            int workMaxX = Math.Max(workMinX, work.Right - width - 4 + padR);
            int workMinY = work.Top + 4 - padT;
            int workMaxY = Math.Max(workMinY, work.Bottom - height - 4 + padB);

            int rawMinX = track.Left - padL;
            int rawMaxX = track.Right - plateW - padL;
            minX = Math.Max(workMinX, Math.Min(workMaxX, rawMinX));
            maxX = Math.Max(minX, Math.Min(workMaxX, rawMaxX));

            double ratio = (double.IsNaN(barX) || double.IsInfinity(barX)) ? AppConfig.DefaultBarX : Math.Max(0.0, Math.Min(1.0, barX));
            int x = minX + (int)Math.Round((maxX - minX) * ratio);
            int rawY = track.Top - padT - plateH - gap;
            int y = Math.Max(workMinY, Math.Min(workMaxY, rawY));
            return new Point(x, y);
        }

        public void ShowOnTrack(Rectangle track, double barX)
        {
            if (_dragging) return;
            if (Visible && (_hover || _pressed || _busy || _menu.Visible)) return;
            Rectangle work = NativeMethods.GetWorkingAreaForPoint(new Point(track.Left + track.Width / 2, track.Top));
            int minX, maxX;
            Point target = ComputeTrackPosition(track, work, barX, Width, Height, _padL, _padT, _padR, _padB, Px(4), out minX, out maxX);
            _railMinX = minX;
            _railMaxX = maxX;
            _railY = target.Y;

            if (!Visible)
            {
                Location = target;
                Render();
                Show();
                NativeMethods.SetWindowPos(
                    Handle,
                    NativeMethods.HWND_TOPMOST,
                    target.X,
                    target.Y,
                    Width,
                    Height,
                    NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
            }
            else if (Math.Abs(Left - target.X) >= 8 || Math.Abs(Top - target.Y) >= 8)
            {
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

        public void HideQuietly()
        {
            if (Visible && !_dragging && !_pressed && !_busy && !_menu.Visible)
            {
                _hover = false;
                _pressed = false;
                Hide();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Render();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            if (!_dragging) _pressed = false;
            Render();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            try { _tip.Hide(this); } catch { }
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _dragMoved = false;
                _longPressOpened = false;
                _pressed = true;
                _dragStartScreen = Cursor.Position;
                _dragStartForm = Location;
                Capture = true;
                if (!_busy) _longPressTimer.Start();
                Render();
            }
            else if (e.Button == MouseButtons.Right)
            {
                ShowContextMenuAt(Cursor.Position);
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
                if (!_dragMoved && (Math.Abs(dx) >= 5 || Math.Abs(dy) >= 5))
                {
                    _dragMoved = true;
                    _longPressTimer.Stop();
                    _pressed = false;
                    Cursor = Cursors.SizeWE;
                    Render();
                }
                if (_dragMoved)
                {
                    int targetX = Math.Max(_railMinX, Math.Min(_railMaxX, _dragStartForm.X + dx));
                    NativeMethods.SetWindowPos(
                        Handle,
                        NativeMethods.HWND_TOPMOST,
                        targetX,
                        _railY,
                        Width,
                        Height,
                        NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOSIZE);
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left)
            {
                _longPressTimer.Stop();
                if (_longPressOpened)
                {
                    _longPressOpened = false;
                    return;
                }
            }
            if (e.Button == MouseButtons.Left && _dragging)
            {
                _dragging = false;
                _pressed = false;
                Capture = false;
                Cursor = Cursors.Hand;
                Render();
                if (_dragMoved)
                {
                    if (_railMaxX > _railMinX + 4)
                    {
                        Action<double> dragHdl = HorizontalPositionDragged;
                        if (dragHdl != null)
                        {
                            double ratio = Math.Max(0.0, Math.Min(1.0, (double)(Left - _railMinX) / (_railMaxX - _railMinX)));
                            dragHdl(ratio);
                        }
                    }
                }
                else
                {
                    EventHandler clickHdl;
                    if ((ModifierKeys & Keys.Shift) != 0 && (ModifierKeys & Keys.Control) != 0)
                    {
                        clickHdl = RedoRequested;
                    }
                    else if ((ModifierKeys & Keys.Shift) != 0)
                    {
                        clickHdl = UndoRequested;
                    }
                    else
                    {
                        clickHdl = RewriteOrCancelRequested;
                    }
                    if (clickHdl != null) clickHdl(this, EventArgs.Empty);
                }
            }
        }

        // ------------------------------------------------------------------
        // 绘制
        // ------------------------------------------------------------------

        private void Render()
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                Bitmap frame = GetCachedFrame();
                if (frame != null)
                {
                    Layered.Apply(Handle, frame);
                }
            }
            catch
            {
            }
        }

        private Bitmap GetCachedFrame()
        {
            if (_busy)
            {
                EnsureBusyCaches();
                ComposeBusyFrame(_animTick);
                return _animFrame;
            }
            if (_pressed)
            {
                if (_cachePressed == null) _cachePressed = RenderStaticBitmap(false, true);
                return _cachePressed;
            }
            if (_hover)
            {
                if (_cacheHover == null) _cacheHover = RenderStaticBitmap(true, false);
                return _cacheHover;
            }
            if (_cacheIdle == null) _cacheIdle = RenderStaticBitmap(false, false);
            return _cacheIdle;
        }

        private Bitmap RenderStaticBitmap(bool hover, bool pressed)
        {
            Bitmap bmp = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                ConfigureGraphics(g);
                RectangleF plate = new RectangleF(_padL, _padT + (pressed ? Pf(1f) : 0f), _plateW, _plateH);
                float radius = Pf(7f);
                DrawShadowAndPlate(g, plate, radius, hover, pressed, false);
                DrawFrameAndTitle(g, plate, radius, hover, false);
                DrawSideDiamonds(g, plate, hover, false, 0);
            }
            return bmp;
        }

        private void EnsureBusyCaches()
        {
            if (_cacheBusyBg != null && _cacheBusyFg != null && _animFrame != null && _cacheBusyPlatePath != null)
            {
                return;
            }
            RectangleF plate = new RectangleF(_padL, _padT, _plateW, _plateH);
            float radius = Pf(7f);

            _cacheBusyPlatePath = RoundRect(plate, radius);

            _cacheBusyBg = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(_cacheBusyBg))
            {
                g.Clear(Color.Transparent);
                ConfigureGraphics(g);
                DrawShadowAndPlate(g, plate, radius, false, false, true);
            }

            _cacheBusyFg = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(_cacheBusyFg))
            {
                g.Clear(Color.Transparent);
                ConfigureGraphics(g);
                DrawFrameAndTitle(g, plate, radius, false, true);
            }

            _animFrame = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
        }

        private void ComposeBusyFrame(int animTick)
        {
            RectangleF plate = new RectangleF(_padL, _padT, _plateW, _plateH);
            using (Graphics g = Graphics.FromImage(_animFrame))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImageUnscaled(_cacheBusyBg, 0, 0);

                g.CompositingMode = CompositingMode.SourceOver;
                ConfigureGraphics(g);
                DrawBusySweep(g, plate, _cacheBusyPlatePath, animTick);
                g.DrawImageUnscaled(_cacheBusyFg, 0, 0);
                DrawSideDiamonds(g, plate, false, true, animTick);
            }
        }

        private Bitmap RenderBitmap()
        {
            if (_busy)
            {
                EnsureBusyCaches();
                ComposeBusyFrame(_animTick);
                return new Bitmap(_animFrame);
            }
            return new Bitmap(GetCachedFrame());
        }

        private static void ConfigureGraphics(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }

        private void DrawShadowAndPlate(Graphics g, RectangleF plate, float radius, bool hover, bool pressed, bool busy)
        {
            // 1. 柔和投影：由外到内叠加多层半透明墨色
            float shadowDy = pressed ? Pf(1.2f) : Pf(2.6f);
            int layers = 6;
            for (int i = 0; i < layers; i++)
            {
                float grow = Pf(0.9f) * (layers - i);
                RectangleF sr = new RectangleF(plate.X - grow, plate.Y + shadowDy - grow * 0.6f, plate.Width + grow * 2, plate.Height + grow * 2 * 0.8f);
                using (GraphicsPath sp = RoundRect(sr, radius + grow))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(pressed ? 9 : 12, 40, 18, 10)))
                {
                    g.FillPath(sb, sp);
                }
            }

            using (GraphicsPath platePath = RoundRect(plate, radius))
            {
                // 2. 朱漆底：竖向渐变
                Color top, bottom;
                if (busy) { top = LacquerBusyTop; bottom = LacquerBusyBottom; }
                else if (pressed) { top = LacquerBottom; bottom = LacquerBusyBottom; }
                else if (hover) { top = LacquerHoverTop; bottom = LacquerHoverBottom; }
                else { top = LacquerTop; bottom = LacquerBottom; }
                RectangleF gradRect = new RectangleF(plate.X, plate.Y - 1, plate.Width, plate.Height + 2);
                using (LinearGradientBrush lb = new LinearGradientBrush(gradRect, top, bottom, 90f))
                {
                    g.FillPath(lb, platePath);
                }

                // 3. 上半部漆面高光
                RectangleF gloss = new RectangleF(plate.X + Pf(1.5f), plate.Y + Pf(1.2f), plate.Width - Pf(3f), plate.Height * 0.46f);
                using (GraphicsPath gp = RoundRect(gloss, radius - Pf(1.5f)))
                using (LinearGradientBrush gb = new LinearGradientBrush(new RectangleF(gloss.X, gloss.Y - 1, gloss.Width, gloss.Height + 2),
                    Color.FromArgb(pressed ? 14 : 34, 255, 240, 220), Color.FromArgb(0, 255, 240, 220), 90f))
                {
                    g.FillPath(gb, gp);
                }
            }
        }

        private void DrawBusySweep(Graphics g, RectangleF plate, GraphicsPath platePath, int animTick)
        {
            Region oldClip = g.Clip;
            g.SetClip(platePath, CombineMode.Intersect);
            float band = plate.Width * 0.42f;
            float phase = (animTick % 24) / 24f;
            float bx = plate.X - band + (plate.Width + band * 2) * phase - band * 0.5f;
            RectangleF br = new RectangleF(bx, plate.Y, band, plate.Height);
            using (LinearGradientBrush sweep = new LinearGradientBrush(br, Color.Transparent, Color.Transparent, 0f))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { Color.FromArgb(0, GoldBright), Color.FromArgb(72, GoldBright), Color.FromArgb(0, GoldBright) };
                cb.Positions = new float[] { 0f, 0.5f, 1f };
                sweep.InterpolationColors = cb;
                g.FillRectangle(sweep, br);
            }
            g.Clip = oldClip;
            oldClip.Dispose();
        }

        private void DrawFrameAndTitle(Graphics g, RectangleF plate, float radius, bool hover, bool busy)
        {
            // 5. 外金框
            Color goldLine = (hover && !busy) ? GoldBright : Gold;
            RectangleF outer = RectangleF.Inflate(plate, -Pf(0.7f), -Pf(0.7f));
            using (GraphicsPath op = RoundRect(outer, radius - Pf(0.7f)))
            using (Pen pen = new Pen(goldLine, Pf(1.4f)))
            {
                g.DrawPath(pen, op);
            }

            // 6. 切角内框（牌匾/窗棂式细金线）
            RectangleF inner = RectangleF.Inflate(plate, -Pf(3.6f), -Pf(3.6f));
            using (GraphicsPath ip = ChamferRect(inner, Pf(3.2f)))
            using (Pen ipen = new Pen(Color.FromArgb(busy ? 120 : 165, Gold), Pf(0.8f)))
            {
                g.DrawPath(ipen, ip);
            }

            // 8. 题字
            DrawTitle(g, busy ? BusyLabel : IdleLabel, plate);
        }

        private void DrawSideDiamonds(Graphics g, RectangleF plate, bool hover, bool busy, int animTick)
        {
            float cy = plate.Y + plate.Height / 2f;
            int diamondAlpha = 235;
            if (busy)
            {
                double t = (animTick % 18) / 18.0 * Math.PI * 2;
                diamondAlpha = 120 + (int)(115 * (0.5 + 0.5 * Math.Sin(t)));
            }
            Color dc = (hover && !busy) ? GoldBright : Gold;
            float dOff = Pf(11.5f);
            float dSize = Pf(3.1f);
            DrawDiamond(g, plate.X + dOff, cy, dSize, Color.FromArgb(diamondAlpha, dc));
            DrawDiamond(g, plate.Right - dOff, cy, dSize, Color.FromArgb(diamondAlpha, dc));
        }

        private void DrawTitle(Graphics g, string label, RectangleF plate)
        {
            EnsureTitleFamily();
            float em = s_titleIsCalligraphy ? Pf(19f) : Pf(15f);
            float gap = Pf(2.6f);
            FontStyle style = s_titleFamily.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold;
            if (!s_titleIsCalligraphy && s_titleFamily.IsStyleAvailable(FontStyle.Bold)) style = FontStyle.Bold;

            using (GraphicsPath text = new GraphicsPath())
            using (StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                float x = 0f;
                for (int i = 0; i < label.Length; i++)
                {
                    string ch = label.Substring(i, 1);
                    using (GraphicsPath one = new GraphicsPath())
                    {
                        one.AddString(ch, s_titleFamily, (int)style, em, new PointF(0, 0), sf);
                        RectangleF ob = one.GetBounds();
                        if (ob.Width <= 0) { x += em * 0.5f; continue; }
                        using (Matrix m = new Matrix())
                        {
                            m.Translate(x - ob.X, 0);
                            one.Transform(m);
                        }
                        text.AddPath(one, false);
                        x += ob.Width + gap;
                    }
                }
                RectangleF tb = text.GetBounds();
                if (tb.Width <= 0) return;
                float tx = plate.X + (plate.Width - tb.Width) / 2f - tb.X;
                float ty = plate.Y + (plate.Height - tb.Height) / 2f - tb.Y + Pf(0.3f);
                using (Matrix m = new Matrix())
                {
                    m.Translate(tx, ty);
                    text.Transform(m);
                }
                RectangleF fb = text.GetBounds();

                // 墨色投影
                using (GraphicsPath shadow = (GraphicsPath)text.Clone())
                {
                    using (Matrix m = new Matrix())
                    {
                        m.Translate(0, Pf(1.0f));
                        shadow.Transform(m);
                    }
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(150, 58, 12, 6)))
                    {
                        g.FillPath(sb, shadow);
                    }
                }
                // 鎏金字面
                using (LinearGradientBrush gb = new LinearGradientBrush(
                    new RectangleF(fb.X, fb.Y - 1, Math.Max(1f, fb.Width), fb.Height + 2), GoldTextTop, GoldTextBottom, 90f))
                {
                    g.FillPath(gb, text);
                }
            }
        }

        private static void DrawDiamond(Graphics g, float cx, float cy, float r, Color color)
        {
            PointF[] pts = new PointF[]
            {
                new PointF(cx, cy - r),
                new PointF(cx + r * 0.78f, cy),
                new PointF(cx, cy + r),
                new PointF(cx - r * 0.78f, cy)
            };
            using (SolidBrush b = new SolidBrush(color))
            {
                g.FillPolygon(b, pts);
            }
        }

        private static void EnsureTitleFamily()
        {
            if (s_titleFamily != null) return;
            string[] calligraphy = { "LiSu", "隶书", "STLiti", "华文隶书", "STKaiti", "华文楷体", "KaiTi", "楷体" };
            foreach (string name in calligraphy)
            {
                FontFamily f = TryFamily(name);
                if (f != null)
                {
                    s_titleFamily = f;
                    s_titleIsCalligraphy = true;
                    return;
                }
            }
            s_titleFamily = TryFamily("Microsoft YaHei UI") ?? FontFamily.GenericSansSerif;
            s_titleIsCalligraphy = false;
        }

        private static FontFamily TryFamily(string name)
        {
            try
            {
                FontFamily f = new FontFamily(name);
                if (f.IsStyleAvailable(FontStyle.Regular) || f.IsStyleAvailable(FontStyle.Bold)) return f;
                f.Dispose();
            }
            catch
            {
            }
            return null;
        }

        internal static Font CreateTitleFont(float pt)
        {
            EnsureTitleFamily();
            FontStyle style = s_titleFamily.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold;
            return new Font(s_titleFamily, s_titleIsCalligraphy ? pt + 1.5f : pt, style);
        }

        private static GraphicsPath RoundRect(RectangleF b, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Max(0.5f, Math.Min(radius * 2f, Math.Min(b.Width, b.Height)));
            path.AddArc(b.Left, b.Top, d, d, 180, 90);
            path.AddArc(b.Right - d, b.Top, d, d, 270, 90);
            path.AddArc(b.Right - d, b.Bottom - d, d, d, 0, 90);
            path.AddArc(b.Left, b.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static GraphicsPath ChamferRect(RectangleF b, float c)
        {
            GraphicsPath path = new GraphicsPath();
            path.AddPolygon(new PointF[]
            {
                new PointF(b.Left + c, b.Top),
                new PointF(b.Right - c, b.Top),
                new PointF(b.Right, b.Top + c),
                new PointF(b.Right, b.Bottom - c),
                new PointF(b.Right - c, b.Bottom),
                new PointF(b.Left + c, b.Bottom),
                new PointF(b.Left, b.Bottom - c),
                new PointF(b.Left, b.Top + c)
            });
            return path;
        }

        // ------------------------------------------------------------------
        // 预览/自检：把各状态渲染成一张 PNG（不创建窗口句柄）
        // ------------------------------------------------------------------

        internal static Bitmap RenderPreviewSheet(float scale)
        {
            string[] names = { "常态", "悬停", "按下", "拟稿中 A", "拟稿中 B" };
            using (FloatingButtonForm f = new FloatingButtonForm(scale))
            {
                int cellW = f.Width + (int)(scale * 24);
                int cellH = f.Height + (int)(scale * 26);
                Bitmap sheet = new Bitmap(cellW * names.Length, cellH * 2, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(sheet))
                using (Font cap = new Font("Microsoft YaHei UI", 8f * scale / (g.DpiX / 96f)))
                {
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    // 上排：宣纸底；下排：深色底（模拟深色主题编辑器）
                    using (SolidBrush paper = new SolidBrush(Color.FromArgb(246, 241, 228)))
                        g.FillRectangle(paper, 0, 0, sheet.Width, cellH);
                    using (SolidBrush dark = new SolidBrush(Color.FromArgb(32, 33, 36)))
                        g.FillRectangle(dark, 0, cellH, sheet.Width, cellH);
                    for (int row = 0; row < 2; row++)
                    {
                        for (int i = 0; i < names.Length; i++)
                        {
                            f._hover = i == 1;
                            f._pressed = i == 2;
                            f._busy = i >= 3;
                            f._animTick = i == 3 ? 7 : 14;
                            using (Bitmap one = f.RenderBitmap())
                            {
                                g.DrawImage(one, i * cellW + (cellW - f.Width) / 2, row * cellH + (int)(scale * 6));
                            }
                            using (SolidBrush tb = new SolidBrush(row == 0 ? Ink : Color.Gainsboro))
                            {
                                g.DrawString(names[i], cap, tb, i * cellW + (int)(scale * 8), row * cellH + f.Height + (int)(scale * 8));
                            }
                        }
                    }
                }
                return sheet;
            }
        }

        internal static Bitmap RenderSingleForTest(float scale, bool hover, bool busy, bool pressed)
        {
            using (FloatingButtonForm f = new FloatingButtonForm(scale))
            {
                f._hover = hover;
                f._busy = busy;
                f._pressed = pressed;
                return f.RenderBitmap();
            }
        }

        // ------------------------------------------------------------------
        // 宣纸风右键菜单
        // ------------------------------------------------------------------

        private sealed class PaperColorTable : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Paper; } }
            public override Color ImageMarginGradientBegin { get { return Paper; } }
            public override Color ImageMarginGradientMiddle { get { return Paper; } }
            public override Color ImageMarginGradientEnd { get { return Paper; } }
            public override Color MenuBorder { get { return Gold; } }
            public override Color MenuItemBorder { get { return Lacquer; } }
            public override Color MenuItemSelected { get { return Lacquer; } }
            public override Color SeparatorDark { get { return Color.FromArgb(226, 205, 160); } }
            public override Color SeparatorLight { get { return Paper; } }
        }

        private sealed class PaperMenuRenderer : ToolStripProfessionalRenderer
        {
            public PaperMenuRenderer() : base(new PaperColorTable())
            {
                RoundedEdges = false;
            }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using (SolidBrush b = new SolidBrush(Paper))
                {
                    e.Graphics.FillRectangle(b, e.AffectedBounds);
                }
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                Rectangle r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
                using (Pen p = new Pen(Gold, 1f))
                {
                    e.Graphics.DrawRectangle(p, r);
                }
                Rectangle r2 = Rectangle.Inflate(r, -2, -2);
                using (Pen p2 = new Pen(Color.FromArgb(110, Gold), 1f))
                {
                    e.Graphics.DrawRectangle(p2, r2);
                }
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return;
                Rectangle r = new Rectangle(3, 1, e.Item.Width - 6, e.Item.Height - 2);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath gp = RoundRect(r, 3f))
                using (LinearGradientBrush b = new LinearGradientBrush(r, LacquerTop, LacquerBottom, 90f))
                {
                    e.Graphics.FillPath(b, gp);
                }
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                if (e.Item is ToolStripLabel)
                {
                    e.TextColor = Lacquer;
                }
                else if (!e.Item.Enabled)
                {
                    e.TextColor = InkMuted;
                }
                else if (e.Item.Selected)
                {
                    e.TextColor = Paper;
                }
                else
                {
                    bool isHint = (e.TextFormat & TextFormatFlags.Right) != 0;
                    e.TextColor = isHint ? InkMuted : Ink;
                }
                base.OnRenderItemText(e);
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (Pen p = new Pen(Color.FromArgb(214, 186, 130), 1f))
                {
                    e.Graphics.DrawLine(p, 10, y, e.Item.Width - 10, y);
                }
                int cx = e.Item.Width / 2;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                DrawDiamond(e.Graphics, cx, y + 0.5f, 2.6f, Gold);
            }
        }

        // ------------------------------------------------------------------
        // UpdateLayeredWindow 封装
        // ------------------------------------------------------------------

        private static class Layered
        {
            public const int WS_EX_LAYERED = 0x00080000;
            private const int ULW_ALPHA = 0x00000002;
            private const byte AC_SRC_OVER = 0x00;
            private const byte AC_SRC_ALPHA = 0x01;

            [StructLayout(LayoutKind.Sequential)]
            private struct POINT { public int X; public int Y; }

            [StructLayout(LayoutKind.Sequential)]
            private struct SIZE { public int CX; public int CY; }

            [StructLayout(LayoutKind.Sequential, Pack = 1)]
            private struct BLENDFUNCTION
            {
                public byte BlendOp;
                public byte BlendFlags;
                public byte SourceConstantAlpha;
                public byte AlphaFormat;
            }

            [DllImport("user32.dll", SetLastError = true)]
            private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, IntPtr pptDst, ref SIZE psize,
                IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

            [DllImport("user32.dll")]
            private static extern IntPtr GetDC(IntPtr hWnd);

            [DllImport("user32.dll")]
            private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

            [DllImport("gdi32.dll")]
            private static extern IntPtr CreateCompatibleDC(IntPtr hDC);

            [DllImport("gdi32.dll")]
            private static extern bool DeleteDC(IntPtr hdc);

            [DllImport("gdi32.dll")]
            private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

            [DllImport("gdi32.dll")]
            private static extern bool DeleteObject(IntPtr hObject);

            public static void Apply(IntPtr hwnd, Bitmap bmp)
            {
                IntPtr screenDc = GetDC(IntPtr.Zero);
                IntPtr memDc = CreateCompatibleDC(screenDc);
                IntPtr hBitmap = IntPtr.Zero;
                IntPtr oldBitmap = IntPtr.Zero;
                try
                {
                    hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                    oldBitmap = SelectObject(memDc, hBitmap);
                    SIZE size = new SIZE { CX = bmp.Width, CY = bmp.Height };
                    POINT src = new POINT { X = 0, Y = 0 };
                    BLENDFUNCTION blend = new BLENDFUNCTION
                    {
                        BlendOp = AC_SRC_OVER,
                        BlendFlags = 0,
                        SourceConstantAlpha = 255,
                        AlphaFormat = AC_SRC_ALPHA
                    };
                    UpdateLayeredWindow(hwnd, screenDc, IntPtr.Zero, ref size, memDc, ref src, 0, ref blend, ULW_ALPHA);
                }
                finally
                {
                    ReleaseDC(IntPtr.Zero, screenDc);
                    if (hBitmap != IntPtr.Zero)
                    {
                        SelectObject(memDc, oldBitmap);
                        DeleteObject(hBitmap);
                    }
                    DeleteDC(memDc);
                }
            }
        }
    }
}
