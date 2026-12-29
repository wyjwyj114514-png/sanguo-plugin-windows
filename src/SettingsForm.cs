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
        private Button _btnResetPos;
        private Button _btnApplyRecommended;
        private CheckBox _chkHotkey;
        private TextBox _txtHotkey;
        private CheckBox _chkQuickCompose;
        private TextBox _txtQuickComposeHotkey;
        private CheckBox _chkPauseFullscreenGame;
        private Label _lblCustomApps;
        private Button _btnClearCustomApps;
        private CheckBox _chkAutoStart;

        private ComboBox _cmbPreset;
        private bool _suppressPresetEvent;
        private TextBox _txtApiUrl;
        private TextBox _txtApiKey;
        private Button _btnToggleKey;
        private TextBox _txtModel;
        private Button _btnProbe;
        private Button _btnImportCfg;
        private Button _btnExportCfg;
        private Button _btnSave;
        private Label _lblStatus;

        private int _pendingMods;
        private int _pendingKey;
        private int _pendingQuickMods;
        private int _pendingQuickKey;
        private CancellationTokenSource _testCts;
        private CancellationTokenSource _probeCts;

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
            _pendingQuickMods = config.QuickComposeModifiers;
            _pendingQuickKey = config.QuickComposeKey;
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
            ClientSize = new Size(580, 820);
            MinimumSize = new Size(540, 640);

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
            GroupBox grpTest = CreateSection("快捷测试区 · #要求# 直接创作，文末追加可改稿");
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
            _txtDraft.Text = "哥们，晚上7点一起吃火锅吗#热情一点#";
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
            Label lblRailHint = CreateRowLabel("贴在输入框上沿，可左右拖动调节");
            lblRailHint.ForeColor = Color.FromArgb(110, 88, 72);
            lblRailHint.Margin = new Padding(0, 6, 4, 6);
            _btnResetPos = new Button();
            _btnResetPos.Text = "重置水平位置";
            _btnResetPos.Width = 104;
            _btnResetPos.Height = 27;
            _btnResetPos.Margin = new Padding(10, 1, 0, 0);
            _btnResetPos.Click += delegate(object s, EventArgs e)
            {
                _config.BarX = AppConfig.DefaultBarX;
                _config.Save();
                if (_configSaved != null) _configSaved();
                SetStatus("悬浮钮水平位置已重置为默认（靠右）");
            };
            anchorRow.Controls.Add(lblRailHint);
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

            _chkQuickCompose = new CheckBox();
            _chkQuickCompose.Text = "启用古风快写条";
            _chkQuickCompose.AutoSize = true;
            _chkQuickCompose.Margin = new Padding(2, 7, 2, 4);
            compGrid.Controls.Add(_chkQuickCompose, 0, 3);

            _txtQuickComposeHotkey = new TextBox();
            _txtQuickComposeHotkey.ReadOnly = true;
            _txtQuickComposeHotkey.Width = 220;
            _txtQuickComposeHotkey.BackColor = Color.White;
            _txtQuickComposeHotkey.Margin = new Padding(3, 5, 3, 5);
            _txtQuickComposeHotkey.KeyDown += OnQuickComposeHotkeyKeyDown;
            _txtQuickComposeHotkey.Enter += delegate(object s, EventArgs e)
            {
                SetStatus("快写条热键（默认 Alt + Shift + Q），只写剪贴板、游戏零风险");
            };
            compGrid.Controls.Add(_txtQuickComposeHotkey, 1, 3);

            _chkPauseFullscreenGame = new CheckBox();
            _chkPauseFullscreenGame.Text = "全屏/游戏时自动静默（防掉帧，绝不向游戏发送按键）";
            _chkPauseFullscreenGame.AutoSize = true;
            _chkPauseFullscreenGame.Margin = new Padding(2, 6, 2, 4);
            compGrid.Controls.Add(_chkPauseFullscreenGame, 0, 4);
            compGrid.SetColumnSpan(_chkPauseFullscreenGame, 2);

            compGrid.Controls.Add(CreateRowLabel("自定义支持："), 0, 5);
            FlowLayoutPanel customRow = new FlowLayoutPanel();
            customRow.AutoSize = true;
            customRow.WrapContents = true;
            _lblCustomApps = CreateRowLabel("无（可在托盘一键加入当前软件）");
            _lblCustomApps.ForeColor = Color.FromArgb(110, 88, 72);
            _lblCustomApps.MaximumSize = new Size(300, 0);
            _lblCustomApps.Margin = new Padding(0, 6, 6, 4);
            _btnClearCustomApps = new Button();
            _btnClearCustomApps.Text = "清空";
            _btnClearCustomApps.Width = 56;
            _btnClearCustomApps.Height = 25;
            _btnClearCustomApps.Margin = new Padding(4, 2, 0, 0);
            _btnClearCustomApps.Click += delegate
            {
                _config.CustomSupportedApps.Clear();
                _config.Save();
                UpdateCustomAppsLabel();
                if (_configSaved != null) _configSaved();
                SetStatus("已清空自定义支持名单");
            };
            customRow.Controls.Add(_lblCustomApps);
            customRow.Controls.Add(_btnClearCustomApps);
            compGrid.Controls.Add(customRow, 1, 5);

            _chkAutoStart = new CheckBox();
            _chkAutoStart.Text = "开机自动启动（静默驻留系统托盘）";
            _chkAutoStart.AutoSize = true;
            _chkAutoStart.Margin = new Padding(2, 6, 2, 2);
            compGrid.Controls.Add(_chkAutoStart, 0, 6);
            compGrid.SetColumnSpan(_chkAutoStart, 2);

            _btnApplyRecommended = new Button();
            _btnApplyRecommended.Text = "一键应用推荐设置";
            _btnApplyRecommended.Width = 148;
            _btnApplyRecommended.Height = 29;
            _btnApplyRecommended.Margin = new Padding(2, 8, 2, 2);
            _btnApplyRecommended.Click += OnApplyRecommendedClick;
            compGrid.Controls.Add(_btnApplyRecommended, 0, 7);
            compGrid.SetColumnSpan(_btnApplyRecommended, 2);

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

            apiGrid.Controls.Add(CreateRowLabel("服务商预设："), 0, 0);
            _cmbPreset = new ComboBox();
            _cmbPreset.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbPreset.Dock = DockStyle.Fill;
            _cmbPreset.Margin = new Padding(3, 4, 3, 6);
            _cmbPreset.Items.Add("自定义（保持当前）");
            for (int i = 0; i < ConfigTransfer.ApiPresets.Length; i++)
            {
                _cmbPreset.Items.Add(ConfigTransfer.ApiPresets[i]);
            }
            _cmbPreset.SelectedIndex = 0;
            _cmbPreset.SelectedIndexChanged += OnPresetChanged;
            apiGrid.Controls.Add(_cmbPreset, 1, 0);

            apiGrid.Controls.Add(CreateRowLabel("API 接口地址："), 0, 1);
            _txtApiUrl = new TextBox();
            _txtApiUrl.Dock = DockStyle.Fill;
            _txtApiUrl.Margin = new Padding(3, 4, 3, 6);
            apiGrid.Controls.Add(_txtApiUrl, 1, 1);

            apiGrid.Controls.Add(CreateRowLabel("API Key："), 0, 2);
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
            apiGrid.Controls.Add(keyPanel, 1, 2);

            apiGrid.Controls.Add(CreateRowLabel("模型名称："), 0, 3);
            _txtModel = new TextBox();
            _txtModel.Dock = DockStyle.Fill;
            _txtModel.Margin = new Padding(3, 4, 3, 4);
            apiGrid.Controls.Add(_txtModel, 1, 3);

            FlowLayoutPanel apiActionRow = new FlowLayoutPanel();
            apiActionRow.AutoSize = true;
            apiActionRow.WrapContents = true;
            apiActionRow.Margin = new Padding(2, 6, 2, 4);

            _btnProbe = new Button();
            _btnProbe.Text = "测试连通性";
            _btnProbe.Width = 104;
            _btnProbe.Height = 28;
            _btnProbe.Click += OnProbeClick;

            _btnImportCfg = new Button();
            _btnImportCfg.Text = "导入配置";
            _btnImportCfg.Width = 92;
            _btnImportCfg.Height = 28;
            _btnImportCfg.Margin = new Padding(8, 0, 0, 0);
            _btnImportCfg.Click += OnImportConfigClick;

            _btnExportCfg = new Button();
            _btnExportCfg.Text = "导出配置";
            _btnExportCfg.Width = 92;
            _btnExportCfg.Height = 28;
            _btnExportCfg.Margin = new Padding(8, 0, 0, 0);
            _btnExportCfg.Click += OnExportConfigClick;

            apiActionRow.Controls.Add(_btnProbe);
            apiActionRow.Controls.Add(_btnImportCfg);
            apiActionRow.Controls.Add(_btnExportCfg);
            apiGrid.Controls.Add(apiActionRow, 0, 4);
            apiGrid.SetColumnSpan(apiActionRow, 2);

            Label lblHint = new Label();
            lblHint.Text = "选预设可保留已有 Key；支持与安卓端互导 SANGUO1: 配置串。默认使用 DeepSeek 官方 deepseek-flash（旧版 deepseek-chat 会自动迁移），Key 仅保存在本机配置文件。";
            lblHint.ForeColor = Color.FromArgb(110, 88, 72);
            lblHint.Font = new Font("Microsoft YaHei UI", 8.2F, FontStyle.Regular);
            lblHint.AutoSize = true;
            lblHint.MaximumSize = new Size(510, 0);
            lblHint.Margin = new Padding(2, 6, 2, 2);
            apiGrid.Controls.Add(lblHint, 0, 5);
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
            _chkHotkey.Checked = _config.HotkeyEnabled;
            _pendingMods = _config.HotkeyModifiers;
            _pendingKey = _config.HotkeyKey;
            _txtHotkey.Text = AppConfig.FormatHotkey(_pendingMods, _pendingKey);
            _chkQuickCompose.Checked = _config.QuickComposeEnabled;
            _pendingQuickMods = _config.QuickComposeModifiers;
            _pendingQuickKey = _config.QuickComposeKey;
            _txtQuickComposeHotkey.Text = AppConfig.FormatHotkey(_pendingQuickMods, _pendingQuickKey);
            _chkPauseFullscreenGame.Checked = _config.PauseInFullscreenGame;
            UpdateCustomAppsLabel();
            _chkAutoStart.Checked = _config.AutoStart;
            SyncPresetSelectionFromFields();
        }

        private void SyncPresetSelectionFromFields()
        {
            if (_cmbPreset == null) return;
            _suppressPresetEvent = true;
            try
            {
                string curUrl = (_txtApiUrl.Text ?? string.Empty).Trim().TrimEnd('/');
                string curModel = (_txtModel.Text ?? string.Empty).Trim();
                int matchIdx = 0;
                for (int i = 0; i < ConfigTransfer.ApiPresets.Length; i++)
                {
                    ApiPreset p = ConfigTransfer.ApiPresets[i];
                    if (string.Equals(p.ApiUrl.TrimEnd('/'), curUrl, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(p.Model, curModel, StringComparison.Ordinal))
                    {
                        matchIdx = i + 1;
                        break;
                    }
                }
                _cmbPreset.SelectedIndex = matchIdx;
            }
            finally
            {
                _suppressPresetEvent = false;
            }
        }

        private void OnPresetChanged(object sender, EventArgs e)
        {
            if (_suppressPresetEvent) return;
            int idx = _cmbPreset.SelectedIndex;
            if (idx <= 0 || idx > ConfigTransfer.ApiPresets.Length) return;
            ApiPreset preset = ConfigTransfer.ApiPresets[idx - 1];
            _txtApiUrl.Text = preset.ApiUrl;
            _txtModel.Text = preset.Model;
            SetStatus("已填入「" + preset.Name + "」预设（已保留现有 API Key），可点「测试连通性」或保存");
        }

        private void OnApplyRecommendedClick(object sender, EventArgs e)
        {
            _chkFloat.Checked = true;
            _chkHotkey.Checked = true;
            if (_pendingKey == 0)
            {
                _pendingMods = NativeMethods.MOD_ALT;
                _pendingKey = (int)Keys.Q;
                _txtHotkey.Text = AppConfig.FormatHotkey(_pendingMods, _pendingKey);
            }
            _chkQuickCompose.Checked = true;
            if (_pendingQuickKey == 0)
            {
                _pendingQuickMods = NativeMethods.MOD_ALT | NativeMethods.MOD_SHIFT;
                _pendingQuickKey = (int)Keys.Q;
                _txtQuickComposeHotkey.Text = AppConfig.FormatHotkey(_pendingQuickMods, _pendingQuickKey);
            }
            _chkPauseFullscreenGame.Checked = true;
            _chkAutoStart.Checked = true;
            SaveUiToConfig();
            SetStatus("已一键应用推荐设置并生效（浮钮 + 热键 + 游戏静默 + 开机自启）");
        }

        private async void OnProbeClick(object sender, EventArgs e)
        {
            if (_probeCts != null)
            {
                _probeCts.Cancel();
                return;
            }

            string url = _txtApiUrl.Text.Trim();
            if (url.Length == 0) url = AppConfig.DefaultApiUrl;
            string model = AppConfig.EffectiveModel(url, _txtModel.Text);
            _txtApiUrl.Text = url;
            _txtModel.Text = model;

            AppConfig probeCfg = new AppConfig();
            probeCfg.ApiUrl = url;
            probeCfg.ApiKey = _txtApiKey.Text.Trim();
            probeCfg.Model = model;

            _probeCts = new CancellationTokenSource();
            _btnProbe.Text = "取消检测";
            SetStatus("正在检测接口连通性…");

            try
            {
                ProbeResult result = await SanguoRewriter.ProbeConnectionAsync(probeCfg, _probeCts.Token);
                SetStatus(result.Message);
            }
            catch (OperationCanceledException)
            {
                SetStatus("已取消连通性检测");
            }
            catch (Exception ex)
            {
                SetStatus("检测失败：" + ex.Message);
            }
            finally
            {
                if (_probeCts != null)
                {
                    _probeCts.Dispose();
                    _probeCts = null;
                }
                _btnProbe.Text = "测试连通性";
            }
        }

        private void OnExportConfigClick(object sender, EventArgs e)
        {
            string url = _txtApiUrl.Text.Trim();
            if (url.Length == 0) url = AppConfig.DefaultApiUrl;
            string model = AppConfig.EffectiveModel(url, _txtModel.Text);
            string key = _txtApiKey.Text.Trim();

            DialogResult choice = MessageBox.Show(
                this,
                "是否将 API Key 一并写入导出的配置串？\n\n· 点「是」：完整导出（含 Key，请勿公开分享）\n· 点「否」：仅导出接口地址和模型名（不含 Key）\n· 点「取消」：不导出",
                "导出双端配置（SANGUO1:）",
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);

            if (choice == DialogResult.Cancel) return;
            bool includeKey = (choice == DialogResult.Yes);
            string exported = ConfigTransfer.ExportConfig(url, model, key, includeKey);
            TextReplacer.CopyTextSafe(this, exported);
            if (includeKey && key.Length > 0)
            {
                SetStatus("已复制含 Key 的配置串（SANGUO1:），可直接导入安卓端");
            }
            else
            {
                SetStatus("已复制不含 Key 的配置串（SANGUO1:），可直接导入安卓端");
            }
        }

        private void OnImportConfigClick(object sender, EventArgs e)
        {
            string prefill = string.Empty;
            try
            {
                if (Clipboard.ContainsText())
                {
                    string clip = (Clipboard.GetText() ?? string.Empty).Trim();
                    if (clip.StartsWith(ConfigTransfer.Prefix, StringComparison.OrdinalIgnoreCase)
                        || clip.StartsWith("{", StringComparison.Ordinal))
                    {
                        prefill = clip;
                    }
                }
            }
            catch
            {
            }

            using (Form dlg = new Form())
            {
                dlg.Text = "导入双端配置";
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.ClientSize = new Size(460, 200);
                dlg.Font = Font;
                dlg.BackColor = BackColor;

                Label lbl = new Label();
                lbl.Text = "粘贴 SANGUO1:... 配置串或 JSON 配置（支持兼容 config.json）：";
                lbl.AutoSize = true;
                lbl.Location = new Point(14, 12);
                dlg.Controls.Add(lbl);

                TextBox txt = new TextBox();
                txt.Multiline = true;
                txt.ScrollBars = ScrollBars.Vertical;
                txt.Location = new Point(14, 38);
                txt.Size = new Size(432, 102);
                txt.Text = prefill;
                dlg.Controls.Add(txt);

                Button btnOk = CreatePrimaryButton("导入并保存");
                btnOk.Width = 112;
                btnOk.Location = new Point(236, 154);
                btnOk.DialogResult = DialogResult.OK;
                dlg.Controls.Add(btnOk);

                Button btnCancel = new Button();
                btnCancel.Text = "取消";
                btnCancel.Width = 90;
                btnCancel.Height = 32;
                btnCancel.Location = new Point(356, 154);
                btnCancel.DialogResult = DialogResult.Cancel;
                dlg.Controls.Add(btnCancel);

                dlg.AcceptButton = btnOk;
                dlg.CancelButton = btnCancel;

                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    ImportedConfig imported = ConfigTransfer.ImportConfig(txt.Text);
                    _txtApiUrl.Text = imported.ApiUrl;
                    _txtModel.Text = imported.Model;
                    if (imported.HasApiKey && imported.ApiKey != null)
                    {
                        _txtApiKey.Text = imported.ApiKey;
                    }
                    SaveUiToConfig();
                    SyncPresetSelectionFromFields();
                    string keyNote = imported.HasApiKey ? "已同步 API Key" : "未含 Key，已保留本机 Key";
                    SetStatus("导入成功：" + imported.Model + "（" + keyNote + "）");
                }
                catch (Exception ex)
                {
                    SetStatus("导入失败：" + ex.Message);
                    MessageBox.Show(this, ex.Message, "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void UpdateCustomAppsLabel()
        {
            if (_lblCustomApps == null) return;
            if (_config.CustomSupportedApps == null || _config.CustomSupportedApps.Count == 0)
            {
                _lblCustomApps.Text = "无（可在托盘一键加入当前软件）";
                if (_btnClearCustomApps != null) _btnClearCustomApps.Enabled = false;
            }
            else
            {
                _lblCustomApps.Text = string.Join("、", _config.CustomSupportedApps.ToArray());
                if (_btnClearCustomApps != null) _btnClearCustomApps.Enabled = true;
            }
        }

        private void OnHotkeyKeyDown(object sender, KeyEventArgs e)
        {
            HandleHotkeyKeyDown(e, ref _pendingMods, ref _pendingKey, _txtHotkey, "改写热键");
        }

        private void OnQuickComposeHotkeyKeyDown(object sender, KeyEventArgs e)
        {
            HandleHotkeyKeyDown(e, ref _pendingQuickMods, ref _pendingQuickKey, _txtQuickComposeHotkey, "快写条热键");
        }

        private void HandleHotkeyKeyDown(KeyEventArgs e, ref int modsOut, ref int keyOut, TextBox targetBox, string label)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;

            if (e.KeyCode == Keys.Back || e.KeyCode == Keys.Delete)
            {
                modsOut = 0;
                keyOut = 0;
                targetBox.Text = AppConfig.FormatHotkey(0, 0);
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

            modsOut = mods;
            keyOut = (int)e.KeyCode;
            targetBox.Text = AppConfig.FormatHotkey(modsOut, keyOut);
            SetStatus("已录制" + label + "：" + targetBox.Text + "，点「保存配置并生效」启用");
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
            _config.HotkeyEnabled = _chkHotkey.Checked;
            _config.HotkeyModifiers = _pendingMods;
            _config.HotkeyKey = _pendingKey;
            _config.QuickComposeEnabled = _chkQuickCompose.Checked;
            _config.QuickComposeModifiers = _pendingQuickMods;
            _config.QuickComposeKey = _pendingQuickKey;
            _config.PauseInFullscreenGame = _chkPauseFullscreenGame.Checked;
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
