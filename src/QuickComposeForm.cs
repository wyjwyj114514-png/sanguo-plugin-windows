using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace SanguoPlugin
{
    /// <summary>
    /// 独立古风快写条：专为全屏/反作弊游戏及无障碍树缺失应用设计。
    /// 只调用 API 改写并写入剪贴板，绝不调用 SendInput 或向任何外部窗口发送按键。
    /// </summary>
    internal sealed class QuickComposeForm : Form
    {
        private static readonly Color Lacquer = Color.FromArgb(145, 39, 27);
        private static readonly Color Gold = Color.FromArgb(223, 182, 92);
        private static readonly Color Paper = Color.FromArgb(250, 246, 238);
        private static readonly Color TextPaper = Color.FromArgb(255, 252, 245);
        private static readonly Color Ink = Color.FromArgb(55, 36, 28);
        private static readonly Color InkMuted = Color.FromArgb(110, 88, 72);

        private readonly AppConfig _config;
        private readonly Action _openSettingsRequested;
        private readonly Expansion _session = new Expansion();

        private Panel _header;
        private TextBox _txtInput;
        private Button _btnRewrite;
        private Button _btnUndo;
        private Button _btnCopy;
        private Label _lblStatus;

        private CancellationTokenSource _cts;
        private bool _dragging;
        private Point _dragOffset;

        public bool AllowClose { get; set; }

        public TextBox InputTextBox
        {
            get { return _txtInput; }
        }

        public QuickComposeForm(AppConfig config, Icon appIcon, Action onOpenSettingsRequested)
        {
            _config = config;
            _openSettingsRequested = onOpenSettingsRequested;
            AllowClose = false;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Font = new Font("Microsoft YaHei UI", 9.0F, FontStyle.Regular);
            BackColor = Paper;
            Text = "三國 · 快写条";
            if (appIcon != null)
            {
                Icon = appIcon;
            }
            ClientSize = new Size(490, 140);
            Padding = new Padding(2);

            BuildLayout();
        }

        private void BuildLayout()
        {
            _header = new Panel();
            _header.Dock = DockStyle.Top;
            _header.Height = 32;
            _header.BackColor = Lacquer;
            _header.Cursor = Cursors.SizeAll;
            _header.MouseDown += OnHeaderMouseDown;
            _header.MouseMove += OnHeaderMouseMove;
            _header.MouseUp += OnHeaderMouseUp;

            Label lblTitle = new Label();
            lblTitle.Text = "三國 · 快写条（只写剪贴板 · 绝不向游戏发按键）";
            lblTitle.ForeColor = Color.FromArgb(255, 249, 233);
            lblTitle.Font = FloatingButtonForm.CreateTitleFont(9.5F);
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(10, 6);
            lblTitle.Cursor = Cursors.SizeAll;
            lblTitle.MouseDown += OnHeaderMouseDown;
            lblTitle.MouseMove += OnHeaderMouseMove;
            lblTitle.MouseUp += OnHeaderMouseUp;
            _header.Controls.Add(lblTitle);

            Button btnClose = new Button();
            btnClose.Text = "×";
            btnClose.Width = 30;
            btnClose.Height = 28;
            btnClose.Dock = DockStyle.Right;
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.FlatAppearance.MouseOverBackColor = Color.FromArgb(182, 56, 38);
            btnClose.ForeColor = Color.FromArgb(255, 249, 233);
            btnClose.Font = new Font("Microsoft YaHei UI", 11.0F, FontStyle.Bold);
            btnClose.Cursor = Cursors.Hand;
            btnClose.TabStop = false;
            btnClose.Click += delegate
            {
                CancelOrHide();
            };
            _header.Controls.Add(btnClose);

            Panel body = new Panel();
            body.Dock = DockStyle.Fill;
            body.BackColor = Paper;
            body.Padding = new Padding(10, 8, 10, 8);

            _txtInput = new TextBox();
            _txtInput.Dock = DockStyle.Top;
            _txtInput.Multiline = true;
            _txtInput.AcceptsReturn = false;
            _txtInput.ScrollBars = ScrollBars.Vertical;
            _txtInput.Height = 52;
            _txtInput.MaxLength = 0;
            _txtInput.BackColor = TextPaper;
            _txtInput.ForeColor = Ink;
            _txtInput.BorderStyle = BorderStyle.FixedSingle;
            _txtInput.KeyDown += OnInputKeyDown;

            FlowLayoutPanel actionRow = new FlowLayoutPanel();
            actionRow.Dock = DockStyle.Bottom;
            actionRow.Height = 32;
            actionRow.WrapContents = false;
            actionRow.FlowDirection = FlowDirection.LeftToRight;
            actionRow.Padding = new Padding(0, 2, 0, 0);

            _btnRewrite = new Button();
            _btnRewrite.Text = "改写并复制 (Enter)";
            _btnRewrite.Width = 132;
            _btnRewrite.Height = 27;
            _btnRewrite.BackColor = Lacquer;
            _btnRewrite.ForeColor = Color.FromArgb(255, 249, 233);
            _btnRewrite.FlatStyle = FlatStyle.Flat;
            _btnRewrite.FlatAppearance.BorderColor = Gold;
            _btnRewrite.FlatAppearance.BorderSize = 1;
            _btnRewrite.Font = new Font("Microsoft YaHei UI", 8.6F, FontStyle.Bold);
            _btnRewrite.Cursor = Cursors.Hand;
            _btnRewrite.Margin = new Padding(0, 1, 6, 0);
            _btnRewrite.Click += delegate { RunTransform(false); };

            _btnUndo = new Button();
            _btnUndo.Text = "回退";
            _btnUndo.Width = 52;
            _btnUndo.Height = 27;
            _btnUndo.FlatStyle = FlatStyle.System;
            _btnUndo.Margin = new Padding(0, 1, 6, 0);
            _btnUndo.Click += delegate { RunTransform(true); };

            _btnCopy = new Button();
            _btnCopy.Text = "复制";
            _btnCopy.Width = 52;
            _btnCopy.Height = 27;
            _btnCopy.FlatStyle = FlatStyle.System;
            _btnCopy.Margin = new Padding(0, 1, 8, 0);
            _btnCopy.Click += delegate
            {
                string t = (_txtInput.Text ?? string.Empty).Trim();
                if (t.Length == 0) return;
                TextReplacer.CopyTextSafe(this, t);
                SetStatus("已复制到剪贴板 · 切回窗口 Ctrl+V 即可");
            };

            _lblStatus = new Label();
            _lblStatus.Text = "可加 #要求# · 回车生成并复制";
            _lblStatus.ForeColor = InkMuted;
            _lblStatus.Font = new Font("Microsoft YaHei UI", 8.2F, FontStyle.Regular);
            _lblStatus.AutoSize = true;
            _lblStatus.Margin = new Padding(0, 6, 0, 0);

            actionRow.Controls.Add(_btnRewrite);
            actionRow.Controls.Add(_btnUndo);
            actionRow.Controls.Add(_btnCopy);
            actionRow.Controls.Add(_lblStatus);

            body.Controls.Add(actionRow);
            body.Controls.Add(_txtInput);

            Controls.Add(body);
            Controls.Add(_header);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(Gold, 2f))
            {
                e.Graphics.DrawRectangle(p, 1, 1, Width - 2, Height - 2);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                CancelOrHide();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void OnInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && !e.Shift)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                RunTransform(false);
            }
        }

        private void OnHeaderMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                Point cur = Cursor.Position;
                _dragOffset = new Point(cur.X - Left, cur.Y - Top);
            }
        }

        private void OnHeaderMouseMove(object sender, MouseEventArgs e)
        {
            if (_dragging)
            {
                Point cur = Cursor.Position;
                Location = new Point(cur.X - _dragOffset.X, cur.Y - _dragOffset.Y);
            }
        }

        private void OnHeaderMouseUp(object sender, MouseEventArgs e)
        {
            _dragging = false;
        }

        public void ShowAndFocus()
        {
            Point pt = Cursor.Position;
            Rectangle work = NativeMethods.GetWorkingAreaForPoint(pt);
            int x = work.Left + (work.Width - Width) / 2;
            int y = work.Bottom - Height - 36;
            x = Math.Max(work.Left + 8, Math.Min(work.Right - Width - 8, x));
            y = Math.Max(work.Top + 8, Math.Min(work.Bottom - Height - 8, y));

            Location = new Point(x, y);
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            NativeMethods.SetWindowPos(
                Handle,
                NativeMethods.HWND_TOPMOST,
                x,
                y,
                Width,
                Height,
                NativeMethods.SWP_SHOWWINDOW);
            Activate();
            _txtInput.Focus();
            _txtInput.SelectAll();
        }

        private void CancelOrHide()
        {
            if (_cts != null)
            {
                _cts.Cancel();
                SetStatus("已取消本次改写");
                return;
            }
            Hide();
        }

        private async void RunTransform(bool undo)
        {
            if (_cts != null)
            {
                _cts.Cancel();
                return;
            }

            if (string.IsNullOrEmpty(_config.ApiKey))
            {
                SetStatus("请先填写 API Key");
                if (_openSettingsRequested != null) _openSettingsRequested();
                return;
            }

            string text = (_txtInput.Text ?? string.Empty).Trim();
            if (text.Length == 0)
            {
                SetStatus("请先输入白话文字");
                _txtInput.Focus();
                return;
            }

            _cts = new CancellationTokenSource();
            _btnRewrite.Text = "取消";
            _btnUndo.Enabled = false;
            SetStatus(undo ? "正在回退…" : "正在改写并准备复制…");

            try
            {
                string snapshot = _txtInput.Text;
                Expansion.Change change = await _session.PrepareAsync(_config, Handle, text, undo, _cts.Token);
                _cts.Token.ThrowIfCancellationRequested();
                if (_txtInput.Text != snapshot)
                {
                    SetStatus("内容已变化，未覆盖");
                    return;
                }
                string rewritten = change.After.Text.Replace("\n", "\r\n");
                _txtInput.Text = rewritten;
                _txtInput.SelectionStart = _txtInput.Text.Length;
                _session.Accept(change);
                TextReplacer.CopyTextSafe(this, rewritten);
                SetStatus(undo
                    ? "已回退并复制（切回 Ctrl+V）"
                    : "已复制 · 第" + change.After.Round + "轮 · " + rewritten.Length + "字（切回 Ctrl+V）");
            }
            catch (OperationCanceledException)
            {
                SetStatus("已取消本次改写");
            }
            catch (Exception ex)
            {
                string msg = ex.Message ?? "失败";
                if (msg.Length > 26) msg = msg.Substring(0, 26) + "…";
                SetStatus("失败：" + msg);
            }
            finally
            {
                if (_cts != null)
                {
                    _cts.Dispose();
                    _cts = null;
                }
                _btnRewrite.Text = "改写并复制 (Enter)";
                _btnUndo.Enabled = true;
            }
        }

        private void SetStatus(string text)
        {
            if (_lblStatus != null)
            {
                _lblStatus.Text = text;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!AllowClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_cts != null)
                {
                    try { _cts.Cancel(); _cts.Dispose(); } catch { }
                    _cts = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
