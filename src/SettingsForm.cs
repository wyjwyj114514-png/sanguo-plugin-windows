using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SanguoPlugin
{
    internal sealed class SettingsForm : Form
    {
        private readonly AppConfig _config;
        private readonly Action _configSaved;
        private readonly Icon _appIcon;

        private TextBox _txtDraft;
        private Button _btnConvert;
        private Button _btnCopy;
        private TextBox _txtOutput;
        private readonly Expansion _preview = new Expansion();
        private string _previewSource;

        private CheckBox _chkFloat;
        private ComboBox _cmbAnchorMode;
        private Button _btnResetPos;
        private CheckBox _chkHotkey;
        private TextBox _txtHotkey;
        private CheckBox _chkAutoStart;

        private TextBox _txtApiUrl;
        private TextBox _txtApiKey;
        private Button _btnToggleKey;
        private TextBox _txtModel;
        private Button _btnSave;
        private Label _lblStatus;

        private int _pendingMods;
        private int _pendingKey;
        private CancellationTokenSource _testCts;

        public bool AllowClose { get; set; }

        public TextBox DraftTextBox
        {
            get { return _txtDraft; }
        }

        public SettingsForm(AppConfig config, Icon appIcon, Action onConfigSaved)
        {
            _config = config;
            _appIcon = appIcon;
            _configSaved = onConfigSaved;
            _pendingMods = config.HotkeyModifiers;
            _pendingKey = config.HotkeyKey;
            AllowClose = false;

            Text = "三国台词插件 · Windows 电脑版 v" + AppConfig.AppVersion;
            if (_appIcon != null)
            {
                Icon = _appIcon;
            }
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular);
            BackColor = Color.FromArgb(250, 246, 238);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(560, 680);
            MinimumSize = new Size(520, 620);

            BuildLayout();
            LoadConfigIntoUi();
        }

        private void BuildLayout()
        {
            // Top vermilion banner
            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 68;
            header.BackColor = Color.FromArgb(145, 39, 27);
            header.Padding = new Padding(18, 12, 18, 10);

            PictureBox pbIcon = new PictureBox();
            pbIcon.Size = new Size(42, 42);
            pbIcon.Location = new Point(18, 13);
            pbIcon.SizeMode = PictureBoxSizeMode.Zoom;
            if (_appIcon != null)
            {
                pbIcon.Image = _appIcon.ToBitmap();
            }
            header.Controls.Add(pbIcon);

            Label lblTitle = new Label();
            lblTitle.Text = "三国台词插件 · Windows 电脑版 v" + AppConfig.AppVersion;
            lblTitle.ForeColor = Color.FromArgb(255, 249, 233);
            lblTitle.Font = new Font("Microsoft YaHei UI", 12.5F, FontStyle.Bold);
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(72, 12);
            header.Controls.Add(lblTitle);

            Label lblSub = new Label();
            lblSub.Text = "输入法伴侣 · 保留搜狗/微软拼音，一键改写为纯正 94 版老三国台词（只改不发）";
            lblSub.ForeColor = Color.FromArgb(245, 224, 173);
            lblSub.Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular);
            lblSub.AutoSize = true;
            lblSub.Location = new Point(73, 39);
            header.Controls.Add(lblSub);

            // Scrollable body
            Panel scroll = new Panel();
            scroll.Dock = DockStyle.Fill;
            scroll.AutoScroll = true;
            scroll.Padding = new Padding(18, 14, 18, 16);

            TableLayoutPanel main = new TableLayoutPanel();
            main.Dock = DockStyle.Top;
            main.AutoSize = true;
            main.ColumnCount = 1;
            main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            // 1. Quick test group
            GroupBox grpTest = CreateSection("快捷测试区（可在此框直接试按悬浮钮或热键）");
            TableLayoutPanel testGrid = new TableLayoutPanel();
            testGrid.Dock = DockStyle.Fill;
            testGrid.AutoSize = true;
            testGrid.ColumnCount = 1;
            testGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            _txtDraft = new TextBox();
            _txtDraft.Multiline = true;
            _txtDraft.ScrollBars = ScrollBars.Vertical;
            _txtDraft.Height = 68;
            _txtDraft.Dock = DockStyle.Top;
            _txtDraft.MaxLength = 0;
            _txtDraft.TextChanged += delegate { _previewSource = null; };
            _txtDraft.Text = "哥们，晚上7点一起吃火锅吗";
            testGrid.Controls.Add(_txtDraft);

            FlowLayoutPanel btnRow = new FlowLayoutPanel();
            btnRow.AutoSize = true;
            btnRow.FlowDirection = FlowDirection.LeftToRight;
            btnRow.Margin = new Padding(0, 8, 0, 8);

            _btnConvert = CreatePrimaryButton("三国台词化");
            _btnConvert.Width = 128;
            _btnConvert.Click += OnConvertClick;

            _btnCopy = new Button();
            _btnCopy.Text = "复制结果";
            _btnCopy.Width = 96;
            _btnCopy.Height = 32;
            _btnCopy.FlatStyle = FlatStyle.System;
            _btnCopy.Margin = new Padding(10, 0, 0, 0);
            _btnCopy.Click += delegate(object s, EventArgs e)
            {
                if (!string.IsNullOrEmpty(_txtOutput.Text))
                {
                    TextReplacer.CopyTextSafe(this, _txtOutput.Text);
                    SetStatus("已复制改写结果到剪贴板");
                }
            };

            btnRow.Controls.Add(_btnConvert);
            btnRow.Controls.Add(_btnCopy);
            testGrid.Controls.Add(btnRow);

            _txtOutput = new TextBox();
            _txtOutput.Multiline = true;
            _txtOutput.MaxLength = 0;
            _txtOutput.ReadOnly = true;
            _txtOutput.ScrollBars = ScrollBars.Vertical;
            _txtOutput.Height = 62;
            _txtOutput.BackColor = Color.FromArgb(255, 252, 245);
            _txtOutput.Dock = DockStyle.Top;
            testGrid.Controls.Add(_txtOutput);

            grpTest.Controls.Add(testGrid);
            main.Controls.Add(grpTest);

            // 2. Companion / Trigger group
            GroupBox grpCompanion = CreateSection("输入法伴侣与触发设置");
            TableLayoutPanel compGrid = new TableLayoutPanel();
            compGrid.Dock = DockStyle.Fill;
            compGrid.AutoSize = true;
            compGrid.ColumnCount = 2;
            compGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118F));
            compGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            _chkFloat = new CheckBox();
            _chkFloat.Text = "启用输入框贴边「三国」悬浮钮（不抢焦点、避开密码框）";
            _chkFloat.AutoSize = true;
            _chkFloat.Margin = new Padding(2, 4, 2, 6);
            compGrid.Controls.Add(_chkFloat, 0, 0);
            compGrid.SetColumnSpan(_chkFloat, 2);

            compGrid.Controls.Add(CreateRowLabel("悬浮钮定位："), 0, 1);
            FlowLayoutPanel anchorRow = new FlowLayoutPanel();
            anchorRow.AutoSize = true;
            anchorRow.WrapContents = false;
            _cmbAnchorMode = new ComboBox();
            _cmbAnchorMode.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbAnchorMode.Width = 175;
            _cmbAnchorMode.Items.Add("智能跟随输入框");
            _cmbAnchorMode.Items.Add("固定屏幕位置");
            _btnResetPos = new Button();
            _btnResetPos.Text = "重置位置";
            _btnResetPos.Width = 84;
            _btnResetPos.Height = 27;
            _btnResetPos.Margin = new Padding(10, 0, 0, 0);
            _btnResetPos.Click += delegate(object s, EventArgs e)
            {
                _config.FollowOffsetX = 12;
                _config.FollowOffsetY = -42;
                _config.PinnedX = -1;
                _config.PinnedY = -1;
                _config.Save();
                if (_configSaved != null) _configSaved();
                SetStatus("悬浮钮位置已重置为默认偏移");
            };
            anchorRow.Controls.Add(_cmbAnchorMode);
            anchorRow.Controls.Add(_btnResetPos);
            compGrid.Controls.Add(anchorRow, 1, 1);

            _chkHotkey = new CheckBox();
            _chkHotkey.Text = "启用全局热键";
            _chkHotkey.AutoSize = true;
            _chkHotkey.Margin = new Padding(2, 7, 2, 4);
            compGrid.Controls.Add(_chkHotkey, 0, 2);

            _txtHotkey = new TextBox();
            _txtHotkey.ReadOnly = true;
            _txtHotkey.Width = 220;
            _txtHotkey.BackColor = Color.White;
            _txtHotkey.Margin = new Padding(3, 5, 3, 5);
            _txtHotkey.KeyDown += OnHotkeyKeyDown;
            _txtHotkey.Enter += delegate(object s, EventArgs e)
            {
                SetStatus("请直接按下新的组合键（如 Alt + Q / Ctrl + Shift + S），Backspace 清除");
            };
            compGrid.Controls.Add(_txtHotkey, 1, 2);

            _chkAutoStart = new CheckBox();
            _chkAutoStart.Text = "开机自动启动（静默驻留系统托盘）";
            _chkAutoStart.AutoSize = true;
            _chkAutoStart.Margin = new Padding(2, 6, 2, 2);
            compGrid.Controls.Add(_chkAutoStart, 0, 3);
            compGrid.SetColumnSpan(_chkAutoStart, 2);

            grpCompanion.Controls.Add(compGrid);
            main.Controls.Add(grpCompanion);

            // 3. API configuration group
            GroupBox grpApi = CreateSection("接口配置（兼容 OpenAI Chat Completions 格式）");
            TableLayoutPanel apiGrid = new TableLayoutPanel();
            apiGrid.Dock = DockStyle.Fill;
            apiGrid.AutoSize = true;
            apiGrid.ColumnCount = 2;
            apiGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108F));
            apiGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            apiGrid.Controls.Add(CreateRowLabel("API 接口地址："), 0, 0);
            _txtApiUrl = new TextBox();
            _txtApiUrl.Dock = DockStyle.Fill;
            _txtApiUrl.Margin = new Padding(3, 4, 3, 6);
            apiGrid.Controls.Add(_txtApiUrl, 1, 0);

            apiGrid.Controls.Add(CreateRowLabel("API Key："), 0, 1);
            Panel keyPanel = new Panel();
            keyPanel.Dock = DockStyle.Fill;
            keyPanel.Height = 28;
            keyPanel.Margin = new Padding(3, 3, 3, 6);

            _btnToggleKey = new Button();
            _btnToggleKey.Text = "显示";
            _btnToggleKey.Width = 58;
            _btnToggleKey.Dock = DockStyle.Right;
            _btnToggleKey.Click += delegate(object s, EventArgs e)
            {
                _txtApiKey.UseSystemPasswordChar = !_txtApiKey.UseSystemPasswordChar;
                _btnToggleKey.Text = _txtApiKey.UseSystemPasswordChar ? "显示" : "隐藏";
            };

            _txtApiKey = new TextBox();
            _txtApiKey.Dock = DockStyle.Fill;
            _txtApiKey.UseSystemPasswordChar = true;

            keyPanel.Controls.Add(_txtApiKey);
            keyPanel.Controls.Add(_btnToggleKey);
            apiGrid.Controls.Add(keyPanel, 1, 1);

            apiGrid.Controls.Add(CreateRowLabel("模型名称："), 0, 2);
            _txtModel = new TextBox();
            _txtModel.Dock = DockStyle.Fill;
            _txtModel.Margin = new Padding(3, 4, 3, 4);
            apiGrid.Controls.Add(_txtModel, 1, 2);

            Label lblHint = new Label();
            lblHint.Text = "默认使用 DeepSeek 官方 deepseek-flash（旧版 deepseek-chat 会自动迁移）。Key 仅保存在本机配置文件，不经过任何中转服务器。";
            lblHint.ForeColor = Color.FromArgb(110, 88, 72);
            lblHint.Font = new Font("Microsoft YaHei UI", 8.2F, FontStyle.Regular);
            lblHint.AutoSize = true;
            lblHint.MaximumSize = new Size(490, 0);
            lblHint.Margin = new Padding(2, 6, 2, 2);
            apiGrid.Controls.Add(lblHint, 0, 3);
            apiGrid.SetColumnSpan(lblHint, 2);

            grpApi.Controls.Add(apiGrid);
            main.Controls.Add(grpApi);

            // Bottom save bar
            FlowLayoutPanel bottomRow = new FlowLayoutPanel();
            bottomRow.Dock = DockStyle.Top;
            bottomRow.AutoSize = true;
            bottomRow.Margin = new Padding(0, 12, 0, 6);
            bottomRow.FlowDirection = FlowDirection.LeftToRight;

            _btnSave = CreatePrimaryButton("保存配置并生效");
            _btnSave.Width = 148;
            _btnSave.Click += OnSaveClick;
            bottomRow.Controls.Add(_btnSave);

            _lblStatus = new Label();
            _lblStatus.Text = "就绪 · 关闭窗口将最小化到系统托盘";
            _lblStatus.ForeColor = Color.FromArgb(95, 65, 50);
            _lblStatus.AutoSize = true;
            _lblStatus.Margin = new Padding(12, 8, 0, 0);
            bottomRow.Controls.Add(_lblStatus);

            main.Controls.Add(bottomRow);
            scroll.Controls.Add(main);

            Controls.Add(scroll);
            Controls.Add(header);
        }

        private static GroupBox CreateSection(string title)
        {
            GroupBox g = new GroupBox();
            g.Text = title;
            g.Dock = DockStyle.Top;
            g.AutoSize = true;
            g.Padding = new Padding(12, 10, 12, 10);
            g.Margin = new Padding(0, 0, 0, 10);
            g.ForeColor = Color.FromArgb(120, 38, 28);
            g.BackColor = Color.FromArgb(253, 250, 243);
            return g;
        }

        private static Label CreateRowLabel(string text)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.AutoSize = true;
            lbl.ForeColor = Color.FromArgb(55, 36, 28);
            lbl.Anchor = AnchorStyles.Left;
            lbl.Margin = new Padding(2, 6, 4, 6);
            return lbl;
        }

        private static Button CreatePrimaryButton(string text)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Height = 32;
            btn.BackColor = Color.FromArgb(145, 39, 27);
            btn.ForeColor = Color.FromArgb(255, 249, 233);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(223, 182, 92);
            btn.FlatAppearance.BorderSize = 1;
            btn.Font = new Font("Microsoft YaHei UI", 9.2F, FontStyle.Bold);
            btn.Cursor = Cursors.Hand;
            return btn;
        }

        public void LoadConfigIntoUi()
        {
            _txtApiUrl.Text = _config.ApiUrl;
            _txtApiKey.Text = _config.ApiKey;
            _txtModel.Text = AppConfig.EffectiveModel(_config.ApiUrl, _config.Model);
            _chkFloat.Checked = _config.ShowFloatingButton;
            _cmbAnchorMode.SelectedIndex = string.Equals(_config.AnchorMode, "Pinned", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            _chkHotkey.Checked = _config.HotkeyEnabled;
            _pendingMods = _config.HotkeyModifiers;
            _pendingKey = _config.HotkeyKey;
            _txtHotkey.Text = AppConfig.FormatHotkey(_pendingMods, _pendingKey);
            _chkAutoStart.Checked = _config.AutoStart;
        }

        private void OnHotkeyKeyDown(object sender, KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;

            if (e.KeyCode == Keys.Back || e.KeyCode == Keys.Delete)
            {
                _pendingMods = 0;
                _pendingKey = 0;
                _txtHotkey.Text = AppConfig.FormatHotkey(0, 0);
                return;
            }

            if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.Menu
                || e.KeyCode == Keys.LWin || e.KeyCode == Keys.RWin)
            {
                return;
            }

            int mods = 0;
            if (e.Control) mods |= NativeMethods.MOD_CONTROL;
            if (e.Alt) mods |= NativeMethods.MOD_ALT;
            if (e.Shift) mods |= NativeMethods.MOD_SHIFT;

            // Require at least one modifier unless it's a function key (F1-F12).
            bool isFnKey = e.KeyCode >= Keys.F1 && e.KeyCode <= Keys.F12;
            if (mods == 0 && !isFnKey)
            {
                SetStatus("热键需配合 Ctrl / Alt / Shift，或单独使用 F1-F12");
                return;
            }

            _pendingMods = mods;
            _pendingKey = (int)e.KeyCode;
            _txtHotkey.Text = AppConfig.FormatHotkey(_pendingMods, _pendingKey);
            SetStatus("已录制热键：" + _txtHotkey.Text + "，点「保存配置并生效」启用");
        }

        private void SaveUiToConfig()
        {
            string url = _txtApiUrl.Text.Trim();
            if (url.Length == 0) url = AppConfig.DefaultApiUrl;
            string model = AppConfig.EffectiveModel(url, _txtModel.Text);
            _txtApiUrl.Text = url;
            _txtModel.Text = model;

            _config.ApiUrl = url;
            _config.ApiKey = _txtApiKey.Text.Trim();
            _config.Model = model;
            _config.ShowFloatingButton = _chkFloat.Checked;
            _config.AnchorMode = _cmbAnchorMode.SelectedIndex == 1 ? "Pinned" : "FollowInput";
            _config.HotkeyEnabled = _chkHotkey.Checked;
            _config.HotkeyModifiers = _pendingMods;
            _config.HotkeyKey = _pendingKey;
            _config.AutoStart = _chkAutoStart.Checked;
            _config.Save();
            AppConfig.ApplyAutoStart(_config.AutoStart);
            if (_configSaved != null) _configSaved();
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            SaveUiToConfig();
            SetStatus("配置已保存并热生效（" + DateTime.Now.ToString("HH:mm:ss") + "）");
        }

        private async void OnConvertClick(object sender, EventArgs e)
        {
            if (_testCts != null)
            {
                _testCts.Cancel();
                return;
            }

            string text = _txtDraft.Text.Trim();
            if (text.Length == 0)
            {
                SetStatus("请先输入或粘贴测试文字");
                _txtDraft.Focus();
                return;
            }
            if (_txtApiKey.Text.Trim().Length == 0)
            {
                SetStatus("请先填写 API Key");
                _txtApiKey.Focus();
                return;
            }

            SaveUiToConfig();
            _testCts = new CancellationTokenSource();
            _btnConvert.Text = "取消";
            string input = text == _previewSource && _txtOutput.TextLength > 0 ? _txtOutput.Text : text;
            SetStatus("正在调用接口改写…");

            try
            {
                Expansion.Change change = await _preview.PrepareAsync(_config, Handle, input, false, _testCts.Token);
                _testCts.Token.ThrowIfCancellationRequested();
                if (text != _txtDraft.Text.Trim()) { SetStatus("原稿已变，未替换"); return; }
                string rewritten = change.After.Text.Replace("\n", "\r\n");
                _preview.Accept(change);
                _previewSource = text;
                _txtOutput.Text = rewritten;
                SetStatus("第" + change.After.Round + "轮 · " + rewritten.Length + "字，再点继续扩写");
            }
            catch (OperationCanceledException)
            {
                SetStatus("已取消本次改写");
            }
            catch (Exception ex)
            {
                SetStatus("改写失败：" + ex.Message);
            }
            finally
            {
                if (_testCts != null)
                {
                    _testCts.Dispose();
                    _testCts = null;
                }
                _btnConvert.Text = "三国台词化";
            }
        }

        public void SetStatus(string text)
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
    }
}
