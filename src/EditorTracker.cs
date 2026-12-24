using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;

namespace SanguoPlugin
{
    internal class TrackedTarget
    {
        public bool Visible { get; set; }
        public IntPtr ForegroundHwnd { get; set; }
        public Rectangle AnchorRect { get; set; }
        public bool IsOwnDraftBox { get; set; }
        public string ProcessName { get; set; }
        public bool HasLiveCaret { get; set; }

        public TrackedTarget()
        {
            Visible = false;
            ForegroundHwnd = IntPtr.Zero;
            AnchorRect = Rectangle.Empty;
            IsOwnDraftBox = false;
            ProcessName = string.Empty;
            HasLiveCaret = false;
        }
    }

    internal sealed class EditorTracker : IDisposable
    {
        private struct PidCacheEntry
        {
            public string Name;
            public long TickMs;
        }

        private static readonly HashSet<string> BlockedClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Shell_TrayWnd",
            "Shell_SecondaryTrayWnd",
            "Progman",
            "WorkerW",
            "TaskSwitcherWnd",
            "MultitaskingViewFrame",
            "ForegroundStaging",
            "Windows.UI.Core.CoreWindow"
        };

        private static readonly HashSet<string> BlockedProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SearchHost",
            "SearchApp",
            "StartMenuExperienceHost",
            "ShellExperienceHost",
            "LockApp",
            "LogonUI"
        };

        private static readonly HashSet<string> KnownTallChatApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Weixin",
            "WeChat",
            "QQ",
            "TIM",
            "WXWork",
            "DingTalk",
            "Feishu",
            "Lark"
        };

        private static readonly HashSet<string> KnownCompactBottomChatApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "KOOK",
            "OOPZ",
            "YY",
            "Slack",
            "Discord",
            "Telegram"
        };

        private static readonly HashSet<string> KnownChatApps = BuildKnownChatApps();

        private static readonly HashSet<string> KnownChatOrEditorProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "WeChat",
            "Weixin",
            "WXWork",
            "QQ",
            "TIM",
            "DingTalk",
            "Feishu",
            "Lark",
            "Telegram",
            "Discord",
            "KOOK",
            "OOPZ",
            "YY",
            "Slack",
            "notepad",
            "Code",
            "Obsidian",
            "Typora"
        };

        private static readonly HashSet<string> KnownGameProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "cs2",
            "csgo",
            "VALORANT-Win64-Shipping",
            "VALORANT",
            "League of Legends",
            "YuanShen",
            "GenshinImpact",
            "StarRail",
            "ZenlessZoneZero",
            "TslGame",
            "r5apex",
            "NarakaBladepoint",
            "DeltaForceClient-Win64-Shipping",
            "Overwatch",
            "dota2",
            "FortniteClient-Win64-Shipping",
            "EscapeFromTarkov",
            "RainbowSix",
            "cod",
            "Minecraft.Windows",
            "helldivers2",
            "eldenring",
            "b1-Win64-Shipping",
            "GTA5",
            "RDR2",
            "Cyberpunk2077",
            "PUBG",
            "crossfire",
            "DNF",
            "Client-Win64-Shipping"
        };

        private static readonly HashSet<string> KnownNonGameFullscreenExempt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "chrome",
            "msedge",
            "firefox",
            "brave",
            "opera",
            "Code",
            "devenv",
            "KOOK",
            "OOPZ",
            "YY",
            "Slack",
            "Discord",
            "Telegram",
            "Weixin",
            "WeChat",
            "QQ",
            "TIM",
            "WXWork",
            "DingTalk",
            "Feishu",
            "Lark",
            "wps",
            "et",
            "wpp",
            "WINWORD",
            "EXCEL",
            "POWERPNT",
            "notepad",
            "Obsidian",
            "Typora",
            "WindowsTerminal",
            "SanguoPlugin"
        };

        private static readonly object PidCacheLock = new object();
        private static readonly Dictionary<uint, PidCacheEntry> PidCache = new Dictionary<uint, PidCacheEntry>();
        private const int PidCacheTtlMs = 60000;
        private const int PidCacheMaxEntries = 128;

        private readonly int _ownProcessId;
        private readonly object _sync = new object();
        private readonly AutoResetEvent _probeEvent = new AutoResetEvent(false);
        private readonly HashSet<string> _customSupportedApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<IntPtr> _hooks = new List<IntPtr>();
        private readonly NativeMethods.WinEventDelegate _winEventProc;

        private Thread _worker;
        private volatile bool _stopRequested;
        private volatile bool _enabled = true;
        private volatile bool _paused;
        private volatile bool _pauseInFullscreenGame = true;
        private volatile bool _probeRequested = true;
        private volatile string _lastExternalProcessName = string.Empty;

        private IntPtr _floatingHwnd = IntPtr.Zero;
        private IntPtr _toastHwnd = IntPtr.Zero;
        private IntPtr _settingsHwnd = IntPtr.Zero;
        private IntPtr _ownDraftHwnd = IntPtr.Zero;
        private IntPtr _quickComposeHwnd = IntPtr.Zero;

        private TrackedTarget _lastVisibleTarget;
        private DateTime _lastSeenUtc = DateTime.MinValue;
        private bool _pendingGraceExpiry;
        private readonly TimeSpan _hideGrace = TimeSpan.FromMilliseconds(350);

        private IntPtr _stableHwnd = IntPtr.Zero;
        private Rectangle _stableWinRect = Rectangle.Empty;
        private Rectangle _stableAnchor = Rectangle.Empty;
        private string _lastLogKey = string.Empty;

        private bool _hasEmitted;
        private bool _lastEmittedVisible;
        private IntPtr _lastEmittedHwnd = IntPtr.Zero;
        private Rectangle _lastEmittedAnchor = Rectangle.Empty;
        private bool _lastEmittedOwnDraft;

        public event Action<TrackedTarget> TargetChanged;

        public EditorTracker()
        {
            _ownProcessId = Process.GetCurrentProcess().Id;
            _winEventProc = new NativeMethods.WinEventDelegate(OnWinEvent);
        }

        private static HashSet<string> BuildKnownChatApps()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string s in KnownTallChatApps) set.Add(s);
            foreach (string s in KnownCompactBottomChatApps) set.Add(s);
            return set;
        }

        internal static bool IsKnownChatApp(string processName)
        {
            string norm = AppConfig.NormalizeProcessName(processName);
            return norm.Length > 0 && KnownChatApps.Contains(norm);
        }

        public string LastExternalProcessName
        {
            get { return _lastExternalProcessName; }
        }

        public bool Enabled
        {
            get { return _enabled; }
            set
            {
                bool changed = (_enabled != value);
                _enabled = value;
                if (changed)
                {
                    ResetEmissionCache();
                    if (value) RequestProbe();
                    else _probeEvent.Set();
                }
            }
        }

        public bool Paused
        {
            get { return _paused; }
            set
            {
                bool changed = (_paused != value);
                _paused = value;
                if (changed && !value && _enabled)
                {
                    RequestProbe();
                }
            }
        }

        public bool PauseInFullscreenGame
        {
            get { return _pauseInFullscreenGame; }
            set
            {
                bool changed = (_pauseInFullscreenGame != value);
                _pauseInFullscreenGame = value;
                if (changed)
                {
                    ResetEmissionCache();
                    RequestProbe();
                }
            }
        }

        public void SetCustomSupportedApps(IEnumerable<string> apps)
        {
            lock (_sync)
            {
                _customSupportedApps.Clear();
                if (apps != null)
                {
                    foreach (string app in apps)
                    {
                        string norm = AppConfig.NormalizeProcessName(app);
                        if (norm.Length > 0)
                        {
                            _customSupportedApps.Add(norm);
                        }
                    }
                }
            }
            ResetEmissionCache();
            RequestProbe();
        }

        private bool IsCustomSupportedApp(string processName)
        {
            if (string.IsNullOrEmpty(processName)) return false;
            lock (_sync)
            {
                return _customSupportedApps.Contains(processName);
            }
        }

        public void SetOwnHandles(IntPtr floatingHwnd, IntPtr toastHwnd, IntPtr settingsHwnd, IntPtr ownDraftHwnd)
        {
            SetOwnHandles(floatingHwnd, toastHwnd, settingsHwnd, ownDraftHwnd, IntPtr.Zero);
        }

        public void SetOwnHandles(IntPtr floatingHwnd, IntPtr toastHwnd, IntPtr settingsHwnd, IntPtr ownDraftHwnd, IntPtr quickComposeHwnd)
        {
            lock (_sync)
            {
                _floatingHwnd = floatingHwnd;
                _toastHwnd = toastHwnd;
                _settingsHwnd = settingsHwnd;
                _ownDraftHwnd = ownDraftHwnd;
                _quickComposeHwnd = quickComposeHwnd;
            }
        }

        public void ResetEmissionCache()
        {
            lock (_sync)
            {
                _hasEmitted = false;
            }
        }

        public void RequestProbe()
        {
            _probeRequested = true;
            try
            {
                _probeEvent.Set();
            }
            catch
            {
            }
        }

        public void InstallHooks()
        {
            if (_hooks.Count > 0) return;
            AddHook(NativeMethods.EVENT_SYSTEM_FOREGROUND, NativeMethods.EVENT_SYSTEM_FOREGROUND);
            AddHook(NativeMethods.EVENT_SYSTEM_CAPTURESTART, NativeMethods.EVENT_SYSTEM_CAPTURESTART);
            AddHook(NativeMethods.EVENT_SYSTEM_MOVESIZEEND, NativeMethods.EVENT_SYSTEM_MOVESIZEEND);
            AddHook(NativeMethods.EVENT_SYSTEM_MINIMIZESTART, NativeMethods.EVENT_SYSTEM_MINIMIZEEND);
            AddHook(NativeMethods.EVENT_OBJECT_FOCUS, NativeMethods.EVENT_OBJECT_FOCUS);
        }

        private void AddHook(uint eventMin, uint eventMax)
        {
            try
            {
                IntPtr h = NativeMethods.SetWinEventHook(
                    eventMin,
                    eventMax,
                    IntPtr.Zero,
                    _winEventProc,
                    0,
                    0,
                    NativeMethods.WINEVENT_OUTOFCONTEXT);
                if (h != IntPtr.Zero)
                {
                    _hooks.Add(h);
                }
            }
            catch
            {
            }
        }

        public void UninstallHooks()
        {
            for (int i = 0; i < _hooks.Count; i++)
            {
                try
                {
                    NativeMethods.UnhookWinEvent(_hooks[i]);
                }
                catch
                {
                }
            }
            _hooks.Clear();
        }

        private void OnWinEvent(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (_stopRequested || !_enabled || _paused) return;
            IntPtr floatH;
            IntPtr toastH;
            lock (_sync)
            {
                floatH = _floatingHwnd;
                toastH = _toastHwnd;
            }
            if (hwnd != IntPtr.Zero && (hwnd == floatH || hwnd == toastH)) return;
            RequestProbe();
        }

        public void Start()
        {
            if (_worker != null) return;
            _stopRequested = false;
            _probeRequested = true;
            _worker = new Thread(WorkerLoop);
            _worker.IsBackground = true;
            _worker.SetApartmentState(ApartmentState.MTA);
            _worker.Name = "SanguoEditorTracker";
            _worker.Start();
            _probeEvent.Set();
        }

        public void Stop()
        {
            _stopRequested = true;
            try
            {
                _probeEvent.Set();
            }
            catch
            {
            }
            Thread t = _worker;
            _worker = null;
            if (t != null && t.IsAlive)
            {
                t.Join(400);
            }
        }

        public void Dispose()
        {
            Stop();
            UninstallHooks();
            try
            {
                _probeEvent.Dispose();
            }
            catch
            {
            }
        }

        private void WorkerLoop()
        {
            while (!_stopRequested)
            {
                int waitMs = Timeout.Infinite;
                if (_enabled && !_paused && _pendingGraceExpiry)
                {
                    waitMs = 180;
                }

                if (!_probeRequested)
                {
                    try
                    {
                        _probeEvent.WaitOne(waitMs);
                    }
                    catch
                    {
                        if (_stopRequested) break;
                    }
                }

                if (_stopRequested) break;
                if (!_enabled || _paused)
                {
                    _probeRequested = false;
                    _pendingGraceExpiry = false;
                    continue;
                }

                // Coalesce rapid focus/foreground event bursts into a single probe.
                if (_probeRequested)
                {
                    _probeRequested = false;
                    Thread.Sleep(45);
                    _probeRequested = false;
                }

                try
                {
                    TrackedTarget next = ProbeCurrentTarget();
                    if (next != null)
                    {
                        if (next.Visible)
                        {
                            _lastVisibleTarget = next;
                            _lastSeenUtc = DateTime.UtcNow;
                            _pendingGraceExpiry = false;
                            EmitTargetIfChanged(next);
                        }
                        else
                        {
                            bool withinGrace = _lastVisibleTarget != null
                                && (DateTime.UtcNow - _lastSeenUtc) < _hideGrace
                                && !next.IsOwnDraftBox;
                            if (!withinGrace)
                            {
                                _lastVisibleTarget = null;
                                _pendingGraceExpiry = false;
                                _stableHwnd = IntPtr.Zero;
                                _stableWinRect = Rectangle.Empty;
                                _stableAnchor = Rectangle.Empty;
                                EmitTargetIfChanged(next);
                            }
                            else
                            {
                                _pendingGraceExpiry = true;
                            }
                        }
                    }
                }
                catch
                {
                }
            }
        }

        private void EmitTargetIfChanged(TrackedTarget target)
        {
            bool shouldEmit = false;
            lock (_sync)
            {
                if (!_hasEmitted
                    || _lastEmittedVisible != target.Visible
                    || _lastEmittedHwnd != target.ForegroundHwnd
                    || _lastEmittedAnchor != target.AnchorRect
                    || _lastEmittedOwnDraft != target.IsOwnDraftBox)
                {
                    _hasEmitted = true;
                    _lastEmittedVisible = target.Visible;
                    _lastEmittedHwnd = target.ForegroundHwnd;
                    _lastEmittedAnchor = target.AnchorRect;
                    _lastEmittedOwnDraft = target.IsOwnDraftBox;
                    shouldEmit = true;
                }
            }
            if (!shouldEmit) return;

            Action<TrackedTarget> handler = TargetChanged;
            if (handler != null)
            {
                try
                {
                    handler(target);
                }
                catch
                {
                }
            }
        }

        public static bool IsFocusedElementPassword()
        {
            try
            {
                AutomationElement el = AutomationElement.FocusedElement;
                if (el != null)
                {
                    object isPwd = el.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true);
                    if (isPwd is bool && (bool)isPwd)
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        internal static bool TryReadFocusedTextViaUia(out string selectedText, out string fullText)
        {
            selectedText = string.Empty;
            fullText = string.Empty;
            try
            {
                CacheRequest cr = new CacheRequest();
                cr.Add(AutomationElement.IsPasswordProperty);
                cr.Add(AutomationElement.IsEnabledProperty);
                cr.Add(AutomationElement.ControlTypeProperty);
                cr.Add(ValuePattern.Pattern);
                cr.Add(ValuePattern.IsReadOnlyProperty);
                cr.Add(TextPattern.Pattern);
                cr.TreeScope = TreeScope.Element;

                AutomationElement focused;
                using (cr.Activate())
                {
                    focused = AutomationElement.FocusedElement;
                }
                if (focused == null) return false;

                object isPwd = focused.GetCachedPropertyValue(AutomationElement.IsPasswordProperty, true);
                if (isPwd is bool && (bool)isPwd) return false;

                object enabledObj = focused.GetCachedPropertyValue(AutomationElement.IsEnabledProperty, true);
                if (enabledObj is bool && !((bool)enabledObj)) return false;

                object vpObj;
                if (focused.TryGetCachedPattern(ValuePattern.Pattern, out vpObj))
                {
                    ValuePattern vp = vpObj as ValuePattern;
                    if (vp != null && vp.Cached.IsReadOnly) return false;
                }

                object tpObj;
                if (focused.TryGetCachedPattern(TextPattern.Pattern, out tpObj))
                {
                    TextPattern tp = tpObj as TextPattern;
                    if (tp != null && IsTextPatternEditable(tp))
                    {
                        try
                        {
                            System.Windows.Automation.Text.TextPatternRange[] sels = tp.GetSelection();
                            if (sels != null && sels.Length > 0)
                            {
                                string s = sels[0].GetText(4096);
                                if (!string.IsNullOrEmpty(s))
                                {
                                    selectedText = s;
                                    return true;
                                }
                            }
                        }
                        catch
                        {
                        }
                        string doc = tp.DocumentRange.GetText(4096);
                        if (!string.IsNullOrEmpty(doc))
                        {
                            fullText = doc;
                            return true;
                        }
                    }
                }

                if (vpObj != null)
                {
                    ValuePattern vp = vpObj as ValuePattern;
                    if (vp != null && !vp.Cached.IsReadOnly)
                    {
                        ControlType ct = focused.Cached.ControlType;
                        if (ct == ControlType.Edit || ct == ControlType.Document)
                        {
                            string val = vp.Current.Value;
                            if (!string.IsNullOrEmpty(val))
                            {
                                fullText = val;
                                return true;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static CacheRequest CreateFocusCacheRequest()
        {
            CacheRequest cr = new CacheRequest();
            cr.Add(AutomationElement.IsPasswordProperty);
            cr.Add(AutomationElement.IsEnabledProperty);
            cr.Add(AutomationElement.ControlTypeProperty);
            cr.Add(AutomationElement.BoundingRectangleProperty);
            cr.Add(AutomationElement.HasKeyboardFocusProperty);
            cr.Add(ValuePattern.Pattern);
            cr.Add(ValuePattern.IsReadOnlyProperty);
            cr.Add(TextPattern.Pattern);
            cr.TreeScope = TreeScope.Element;
            return cr;
        }

        internal static bool IsKnownGameProcess(string procName)
        {
            string norm = AppConfig.NormalizeProcessName(procName);
            return norm.Length > 0 && KnownGameProcesses.Contains(norm);
        }

        internal static bool IsBorderlessFullscreenWindow(Rectangle winRect, Rectangle monitorRect, bool hasCaption, string procName)
        {
            if (winRect.IsEmpty || monitorRect.IsEmpty) return false;
            if (hasCaption) return false;
            string norm = AppConfig.NormalizeProcessName(procName);
            if (norm.Length > 0 && KnownNonGameFullscreenExempt.Contains(norm)) return false;
            return winRect.Left <= monitorRect.Left + 2
                && winRect.Top <= monitorRect.Top + 2
                && winRect.Right >= monitorRect.Right - 2
                && winRect.Bottom >= monitorRect.Bottom - 2;
        }

        public static bool IsForegroundGameBlocked(IntPtr fg, bool pauseInFullscreenGame)
        {
            if (fg == IntPtr.Zero) return false;
            uint pid;
            NativeMethods.GetWindowThreadProcessId(fg, out pid);
            if (pid == 0) return false;

            string procName = GetProcessNameCached(pid);
            if (IsKnownGameProcess(procName))
            {
                return true;
            }
            if (!pauseInFullscreenGame)
            {
                return false;
            }
            if (KnownNonGameFullscreenExempt.Contains(procName))
            {
                return false;
            }
            if (NativeMethods.IsD3dFullscreenActive())
            {
                return true;
            }

            NativeMethods.RECT fgRect;
            if (NativeMethods.GetWindowRect(fg, out fgRect))
            {
                Rectangle winRect = fgRect.ToRectangle();
                Rectangle monRect = NativeMethods.GetMonitorRectForWindow(fg);
                bool hasCaption = (NativeMethods.GetWindowLong(fg, NativeMethods.GWL_STYLE) & NativeMethods.WS_CAPTION) == NativeMethods.WS_CAPTION;
                if (IsBorderlessFullscreenWindow(winRect, monRect, hasCaption, procName))
                {
                    return true;
                }
            }
            return false;
        }

        private TrackedTarget ProbeCurrentTarget()
        {
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg == IntPtr.Zero)
            {
                return new TrackedTarget();
            }

            IntPtr floatingHwnd;
            IntPtr toastHwnd;
            IntPtr settingsHwnd;
            IntPtr ownDraftHwnd;
            IntPtr quickComposeHwnd;
            lock (_sync)
            {
                floatingHwnd = _floatingHwnd;
                toastHwnd = _toastHwnd;
                settingsHwnd = _settingsHwnd;
                ownDraftHwnd = _ownDraftHwnd;
                quickComposeHwnd = _quickComposeHwnd;
            }

            // Clicking our own non-activating overlays keeps previous target alive.
            if (fg == floatingHwnd || fg == toastHwnd)
            {
                return null;
            }
            if (quickComposeHwnd != IntPtr.Zero && fg == quickComposeHwnd)
            {
                return new TrackedTarget();
            }

            uint pid;
            uint tid = NativeMethods.GetWindowThreadProcessId(fg, out pid);
            if (pid == 0 || tid == 0)
            {
                return new TrackedTarget();
            }

            NativeMethods.GUITHREADINFO gui = new NativeMethods.GUITHREADINFO();
            gui.cbSize = Marshal.SizeOf(typeof(NativeMethods.GUITHREADINFO));
            bool hasGui = NativeMethods.GetGUIThreadInfo(tid, ref gui);

            // Inside our own SettingsForm: only show over txtDraft, hide on API Key/URL/Model/Output.
            if ((int)pid == _ownProcessId)
            {
                if (fg == settingsHwnd && hasGui && ownDraftHwnd != IntPtr.Zero && gui.hwndFocus == ownDraftHwnd)
                {
                    NativeMethods.RECT r;
                    if (NativeMethods.GetWindowRect(ownDraftHwnd, out r) && r.Width > 0 && r.Height > 0)
                    {
                        NativeMethods.RECT sr;
                        Rectangle settingsRect = NativeMethods.GetWindowRect(fg, out sr) ? sr.ToRectangle() : r.ToRectangle();
                        Rectangle rawTrack = r.ToRectangle();
                        Rectangle anchor = StabilizeAnchor(_stableHwnd, _stableWinRect, _stableAnchor, fg, settingsRect, rawTrack, "uia");
                        _stableHwnd = fg;
                        _stableWinRect = settingsRect;
                        _stableAnchor = anchor;
                        TrackedTarget ownTarget = new TrackedTarget();
                        ownTarget.Visible = true;
                        ownTarget.ForegroundHwnd = fg;
                        ownTarget.AnchorRect = anchor;
                        ownTarget.IsOwnDraftBox = true;
                        ownTarget.ProcessName = "SanguoPlugin";
                        ownTarget.HasLiveCaret = false;
                        return ownTarget;
                    }
                }
                return new TrackedTarget();
            }

            string cls = NativeMethods.GetWindowClassName(fg);
            if (BlockedClasses.Contains(cls))
            {
                return new TrackedTarget();
            }

            string procName = GetProcessNameCached(pid);
            if (BlockedProcesses.Contains(procName))
            {
                return new TrackedTarget();
            }

            // Ignore IME candidate popups themselves if one temporarily takes foreground.
            if (IsImeWindowClass(cls))
            {
                return null;
            }

            if (!string.IsNullOrEmpty(procName))
            {
                _lastExternalProcessName = procName;
            }

            // Zero-injection game/fullscreen protection: bail out BEFORE any UIA RPC call.
            if (IsForegroundGameBlocked(fg, _pauseInFullscreenGame))
            {
                LogTransition(procName, cls, false, false, "game-paused", "none", false);
                return new TrackedTarget();
            }

            Rectangle winRect = Rectangle.Empty;
            NativeMethods.RECT fgRect;
            if (NativeMethods.GetWindowRect(fg, out fgRect))
            {
                winRect = fgRect.ToRectangle();
            }
            if (!IsValidScreenRect(winRect))
            {
                LogTransition(procName, cls, false, false, "minimized", "none", false);
                return new TrackedTarget();
            }

            Rectangle liveCaret = GetCaretScreenRect(hasGui, gui);
            bool hasLiveCaret = !liveCaret.IsEmpty;
            bool isTallChat = KnownTallChatApps.Contains(procName);
            bool isCompactChat = KnownCompactBottomChatApps.Contains(procName);
            bool isChatApp = isTallChat || isCompactChat;
            bool isCustomApp = IsCustomSupportedApp(procName);

            bool editable = false;
            bool blockedByPassword = false;
            bool textPatEditable = false;
            Rectangle textCaret = Rectangle.Empty;
            Rectangle uiaRect = Rectangle.Empty;
            string ctName = "none";

            try
            {
                CacheRequest cr = CreateFocusCacheRequest();
                AutomationElement focused;
                using (cr.Activate())
                {
                    focused = AutomationElement.FocusedElement;
                }
                if (focused != null)
                {
                    object isPwd = focused.GetCachedPropertyValue(AutomationElement.IsPasswordProperty, true);
                    if (isPwd is bool && (bool)isPwd)
                    {
                        blockedByPassword = true;
                        LogTransition(procName, cls, hasLiveCaret, false, "password", ctName, false);
                        return new TrackedTarget();
                    }

                    object enabledObj = focused.GetCachedPropertyValue(AutomationElement.IsEnabledProperty, true);
                    bool isEnabled = !(enabledObj is bool) || (bool)enabledObj;
                    if (!isEnabled)
                    {
                        LogTransition(procName, cls, hasLiveCaret, false, "disabled", ctName, false);
                        return new TrackedTarget();
                    }

                    ControlType ct = focused.Cached.ControlType;
                    if (ct != null) ctName = ct.ProgrammaticName.Replace("ControlType.", string.Empty);

                    bool isReadOnly = false;
                    object valPatObj;
                    if (focused.TryGetCachedPattern(ValuePattern.Pattern, out valPatObj))
                    {
                        ValuePattern vp = valPatObj as ValuePattern;
                        if (vp != null && vp.Cached.IsReadOnly)
                        {
                            isReadOnly = true;
                        }
                    }

                    Rect br = focused.Cached.BoundingRectangle;
                    if (!br.IsEmpty && !double.IsInfinity(br.Width) && !double.IsInfinity(br.Height)
                        && br.Width >= 24 && br.Height >= 14)
                    {
                        Rectangle candidate = new Rectangle((int)Math.Round(br.Left), (int)Math.Round(br.Top), (int)Math.Round(br.Width), (int)Math.Round(br.Height));
                        if (IsValidScreenRect(candidate))
                        {
                            uiaRect = candidate;
                        }
                    }

                    bool hasTextPat = false;
                    object textPatObj;
                    TextPattern tp = null;
                    if (focused.TryGetCachedPattern(TextPattern.Pattern, out textPatObj))
                    {
                        tp = textPatObj as TextPattern;
                        hasTextPat = (tp != null);
                    }
                    if (tp != null)
                    {
                        textPatEditable = IsTextPatternEditable(tp);
                        if (textPatEditable && uiaRect.IsEmpty)
                        {
                            textCaret = GetTextPatternCaretRect(tp);
                        }
                    }

                    if (!isReadOnly && (ct == ControlType.Edit || ct == ControlType.Document))
                    {
                        editable = true;
                    }
                    else if (!isReadOnly && textPatEditable)
                    {
                        // Covers QQNT ProseMirror (ControlType.Group), ProseMirror-trailingBreak (Text), and web contenteditable.
                        editable = true;
                    }
                    else if (!isReadOnly && hasTextPat && hasLiveCaret)
                    {
                        editable = true;
                    }
                    else if (!isReadOnly && (KnownChatOrEditorProcesses.Contains(procName) || isCustomApp)
                        && ((hasLiveCaret) || (uiaRect.Width >= 60 && uiaRect.Height >= 16 && focused.Cached.HasKeyboardFocus)))
                    {
                        if (ct == ControlType.Edit || ct == ControlType.Document || ct == ControlType.Custom
                            || ct == ControlType.Pane || (ct == ControlType.Group && hasTextPat)
                            || (isChatApp && hasLiveCaret))
                        {
                            editable = true;
                        }
                    }
                }
            }
            catch
            {
                if (hasLiveCaret && (KnownChatOrEditorProcesses.Contains(procName) || isCustomApp))
                {
                    editable = true;
                }
            }

            if (!blockedByPassword && !editable && hasLiveCaret && !IsConsoleClass(cls))
            {
                editable = true;
            }

            bool isMainTallChat = isTallChat && IsValidScreenRect(winRect) && winRect.Width >= 500 && winRect.Height >= 400;
            bool isMainCompactChat = isCompactChat && IsValidScreenRect(winRect) && winRect.Width >= 500 && winRect.Height >= 360;
            bool isMainCustomApp = isCustomApp && IsValidScreenRect(winRect) && winRect.Width >= 320 && winRect.Height >= 220;
            if (!blockedByPassword && !editable && (isMainTallChat || isMainCompactChat || isMainCustomApp))
            {
                editable = true;
            }

            if (!editable)
            {
                LogTransition(procName, cls, hasLiveCaret, false, "not-editable", ctName, textPatEditable);
                return new TrackedTarget();
            }

            string anchorSrc;
            Rectangle chosenAnchor = SelectStableAnchor(uiaRect, winRect, liveCaret, textCaret, isMainTallChat, isMainCompactChat, isMainCustomApp, ctName, out anchorSrc);

            if (chosenAnchor.IsEmpty)
            {
                LogTransition(procName, cls, hasLiveCaret, false, anchorSrc == "no-anchor" ? "no-anchor" : "empty-anchor", ctName, textPatEditable);
                return new TrackedTarget();
            }

            chosenAnchor = StabilizeAnchor(_stableHwnd, _stableWinRect, _stableAnchor, fg, winRect, chosenAnchor, anchorSrc);
            _stableHwnd = fg;
            _stableWinRect = winRect;
            _stableAnchor = chosenAnchor;
            LogTransition(procName, cls, hasLiveCaret, true, anchorSrc, ctName, textPatEditable);

            TrackedTarget result = new TrackedTarget();
            result.Visible = true;
            result.ForegroundHwnd = fg;
            result.AnchorRect = chosenAnchor;
            result.IsOwnDraftBox = false;
            result.ProcessName = procName;
            result.HasLiveCaret = hasLiveCaret || !textCaret.IsEmpty;
            return result;
        }

        private void LogTransition(string procName, string cls, bool hasCaret, bool visible, string reason, string ctName, bool tpEdit)
        {
            string key = procName + "|" + cls + "|" + (hasCaret ? "1" : "0") + "|" + (visible ? "1" : "0") + "|" + reason + "|" + ctName + "|" + (tpEdit ? "1" : "0");
            if (!string.Equals(_lastLogKey, key, StringComparison.Ordinal))
            {
                _lastLogKey = key;
                DiagLog.Write(string.Format("track proc={0} cls={1} ct={2} tpEdit={3} caret={4} vis={5} src={6}",
                    procName, cls, ctName, tpEdit ? "1" : "0", hasCaret ? "1" : "0", visible ? "1" : "0", reason));
            }
        }

        internal static bool IsValidScreenRect(Rectangle r)
        {
            if (r.IsEmpty) return false;
            if (r.Left <= -10000 || r.Top <= -10000) return false;
            if (r.Width <= 0 || r.Height <= 0) return false;
            return true;
        }

        internal static bool IsTextPatternEditable(TextPattern tp)
        {
            if (tp == null) return false;
            try
            {
                object roVal = tp.DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute);
                if (roVal is bool)
                {
                    return !((bool)roVal);
                }
            }
            catch
            {
            }
            return false;
        }

        internal static Rectangle GetTextPatternCaretRect(TextPattern tp)
        {
            if (tp == null) return Rectangle.Empty;
            try
            {
                System.Windows.Automation.Text.TextPatternRange[] sels = tp.GetSelection();
                if (sels != null && sels.Length > 0)
                {
                    Rect[] rects = sels[0].GetBoundingRectangles();
                    if (rects != null)
                    {
                        for (int i = 0; i < rects.Length; i++)
                        {
                            Rect r = rects[i];
                            if (!r.IsEmpty && !double.IsInfinity(r.Left) && !double.IsInfinity(r.Top)
                                && r.Left > -10000 && r.Top > -10000 && r.Height >= 1)
                            {
                                int w = Math.Max(2, (int)Math.Round(r.Width));
                                int h = Math.Max(14, (int)Math.Round(r.Height));
                                return new Rectangle((int)Math.Round(r.Left), (int)Math.Round(r.Top), w, h);
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            return Rectangle.Empty;
        }

        internal static string GetFocusedEditableTextFallback(int maxLen)
        {
            try
            {
                AutomationElement focused = AutomationElement.FocusedElement;
                if (focused == null) return string.Empty;
                object isPwd = focused.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true);
                if (isPwd is bool && (bool)isPwd) return string.Empty;
                object obj;
                if (focused.TryGetCurrentPattern(TextPattern.Pattern, out obj))
                {
                    TextPattern tp = obj as TextPattern;
                    if (tp != null && IsTextPatternEditable(tp))
                    {
                        string text = tp.DocumentRange.GetText(maxLen);
                        return text ?? string.Empty;
                    }
                }
            }
            catch
            {
            }
            return string.Empty;
        }

        internal static Rectangle ComputeWeChatFallbackAnchor(Rectangle windowRect)
        {
            return ComputeChatFallbackAnchor(windowRect);
        }

        internal static Rectangle ComputeChatFallbackAnchor(Rectangle windowRect)
        {
            if (!IsValidScreenRect(windowRect)) return Rectangle.Empty;
            if (windowRect.Width < 500 || windowRect.Height < 400)
            {
                return Rectangle.Empty;
            }
            int x = windowRect.Right - 108;
            int y = windowRect.Bottom - 165;
            if (x < windowRect.Left + 24) x = windowRect.Left + 24;
            if (y < windowRect.Top + 60) y = windowRect.Top + 60;
            return new Rectangle(x, y, 2, 16);
        }

        internal static Rectangle GetCaretScreenRect(bool hasGui, NativeMethods.GUITHREADINFO gui)
        {
            if (!hasGui || gui.hwndCaret == IntPtr.Zero) return Rectangle.Empty;
            // Reject bogus origin carets like (0,0,0,0) or (0,0,2,2).
            if (gui.rcCaret.Left == 0 && gui.rcCaret.Top == 0 && gui.rcCaret.Width <= 2 && gui.rcCaret.Height <= 2)
            {
                return Rectangle.Empty;
            }
            // Qt5 / WeChat 4.x reports thin carets such as Height=2px.
            if (gui.rcCaret.Height < 1) return Rectangle.Empty;
            if (gui.rcCaret.Left < -10000 || gui.rcCaret.Top < -10000) return Rectangle.Empty;
            NativeMethods.POINT pt = new NativeMethods.POINT(gui.rcCaret.Left, gui.rcCaret.Top);
            if (!NativeMethods.ClientToScreen(gui.hwndCaret, ref pt)) return Rectangle.Empty;
            int w = Math.Max(2, gui.rcCaret.Width);
            int h = Math.Max(12, gui.rcCaret.Height);
            return new Rectangle(pt.X, pt.Y, w, h);
        }

        private static bool IsImeWindowClass(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return false;
            return cls.IndexOf("Sogou", StringComparison.OrdinalIgnoreCase) >= 0
                || cls.IndexOf("SoPY", StringComparison.OrdinalIgnoreCase) >= 0
                || cls.IndexOf("Microsoft.IME", StringComparison.OrdinalIgnoreCase) >= 0
                || cls.IndexOf("Candidate", StringComparison.OrdinalIgnoreCase) >= 0
                || string.Equals(cls, "IME", StringComparison.OrdinalIgnoreCase);
        }

        internal static Rectangle ComputeChatInputTrack(Rectangle windowRect)
        {
            if (!IsValidScreenRect(windowRect)) return Rectangle.Empty;
            if (windowRect.Width < 500 || windowRect.Height < 400) return Rectangle.Empty;
            int left = windowRect.Left + Math.Min(340, (int)Math.Round(windowRect.Width * 0.34));
            int right = windowRect.Right - 16;
            if (right - left < 120) left = Math.Max(windowRect.Left + 24, right - 120);
            int top = Math.Max(windowRect.Top + 60, windowRect.Bottom - 165);
            return new Rectangle(left, top, Math.Max(2, right - left), 16);
        }

        internal static Rectangle ComputeCompactBottomTrack(Rectangle windowRect)
        {
            if (!IsValidScreenRect(windowRect)) return Rectangle.Empty;
            if (windowRect.Width < 500 || windowRect.Height < 360) return Rectangle.Empty;
            int left = windowRect.Left + Math.Min(380, (int)Math.Round(windowRect.Width * 0.30));
            int right = windowRect.Right - 20;
            if (right - left < 120) left = Math.Max(windowRect.Left + 24, right - 120);
            int top = Math.Max(windowRect.Top + 60, windowRect.Bottom - 72);
            return new Rectangle(left, top, Math.Max(2, right - left), 16);
        }

        internal static Rectangle ComputeCustomAppTrack(Rectangle windowRect)
        {
            if (!IsValidScreenRect(windowRect)) return Rectangle.Empty;
            if (windowRect.Width < 320 || windowRect.Height < 220) return Rectangle.Empty;
            int left = windowRect.Left + 32;
            int right = windowRect.Right - 32;
            if (right - left < 100)
            {
                left = windowRect.Left + 16;
                right = Math.Max(left + 2, windowRect.Right - 16);
            }
            int top = Math.Max(windowRect.Top + 60, windowRect.Bottom - 84);
            return new Rectangle(left, top, Math.Max(2, right - left), 16);
        }

        internal static Rectangle SelectStableAnchor(Rectangle uiaRect, Rectangle winRect, Rectangle liveCaret, Rectangle textCaret, bool isMainChatWindow, string controlTypeName, out string anchorSrc)
        {
            return SelectStableAnchor(uiaRect, winRect, liveCaret, textCaret, isMainChatWindow, false, false, controlTypeName, out anchorSrc);
        }

        internal static Rectangle SelectStableAnchor(Rectangle uiaRect, Rectangle winRect, Rectangle liveCaret, Rectangle textCaret, bool isMainTallChat, bool isMainCompactChat, bool isMainCustomApp, string controlTypeName, out string anchorSrc)
        {
            bool uiaInvalidOrWhole = !IsValidScreenRect(uiaRect)
                || (IsValidScreenRect(winRect) && uiaRect.Height >= winRect.Height * 0.75)
                || string.Equals(controlTypeName, "Window", StringComparison.OrdinalIgnoreCase);

            if (isMainTallChat && uiaInvalidOrWhole)
            {
                anchorSrc = "chat-fallback";
                return ComputeChatInputTrack(winRect);
            }
            if (isMainCompactChat && uiaInvalidOrWhole)
            {
                anchorSrc = "chat-compact";
                return ComputeCompactBottomTrack(winRect);
            }
            if (IsValidScreenRect(uiaRect))
            {
                if (!IsValidScreenRect(winRect) || uiaRect.Height < winRect.Height * 0.75)
                {
                    anchorSrc = "uia";
                    return uiaRect;
                }
                if (isMainCustomApp)
                {
                    anchorSrc = "custom-app";
                    return ComputeCustomAppTrack(winRect);
                }
                anchorSrc = "uia-pane";
                return new Rectangle(uiaRect.Left + 16, uiaRect.Top + 64, Math.Max(2, uiaRect.Width - 32), 16);
            }
            if (isMainTallChat)
            {
                anchorSrc = "chat-fallback";
                return ComputeChatInputTrack(winRect);
            }
            if (isMainCompactChat)
            {
                anchorSrc = "chat-compact";
                return ComputeCompactBottomTrack(winRect);
            }
            if (IsValidScreenRect(liveCaret))
            {
                anchorSrc = "caret";
                if (IsValidScreenRect(winRect))
                {
                    int left = winRect.Left + 24;
                    int right = Math.Max(left + 2, winRect.Right - 24);
                    return new Rectangle(left, liveCaret.Top, right - left, liveCaret.Height);
                }
                return liveCaret;
            }
            if (IsValidScreenRect(textCaret))
            {
                anchorSrc = "uia-caret";
                if (IsValidScreenRect(winRect))
                {
                    int left = winRect.Left + 24;
                    int right = Math.Max(left + 2, winRect.Right - 24);
                    return new Rectangle(left, textCaret.Top, right - left, textCaret.Height);
                }
                return textCaret;
            }
            if (isMainCustomApp)
            {
                anchorSrc = "custom-app";
                return ComputeCustomAppTrack(winRect);
            }
            anchorSrc = "no-anchor";
            return Rectangle.Empty;
        }

        internal static Rectangle StabilizeAnchor(IntPtr prevHwnd, Rectangle prevWinRect, Rectangle prevAnchor, IntPtr curHwnd, Rectangle curWinRect, Rectangle candidateAnchor, string anchorSrc)
        {
            if (prevHwnd != IntPtr.Zero && prevHwnd == curHwnd && !prevAnchor.IsEmpty && prevWinRect == curWinRect)
            {
                if (string.Equals(anchorSrc, "caret", StringComparison.Ordinal) || string.Equals(anchorSrc, "uia-caret", StringComparison.Ordinal))
                {
                    return prevAnchor;
                }
                if (string.Equals(anchorSrc, "uia", StringComparison.Ordinal) || string.Equals(anchorSrc, "uia-pane", StringComparison.Ordinal))
                {
                    if (Math.Abs(candidateAnchor.Left - prevAnchor.Left) <= 40
                        && Math.Abs(candidateAnchor.Right - prevAnchor.Right) <= 40
                        && Math.Abs(candidateAnchor.Top - prevAnchor.Top) <= 48)
                    {
                        return prevAnchor;
                    }
                }
            }
            return candidateAnchor;
        }

        private static bool IsConsoleClass(string cls)
        {
            return string.Equals(cls, "ConsoleWindowClass", StringComparison.OrdinalIgnoreCase);
        }

        internal static string GetProcessNameCached(uint pid)
        {
            if (pid == 0) return string.Empty;
            long now = Environment.TickCount;
            lock (PidCacheLock)
            {
                PidCacheEntry entry;
                if (PidCache.TryGetValue(pid, out entry))
                {
                    unchecked
                    {
                        if ((uint)(now - entry.TickMs) < (uint)PidCacheTtlMs)
                        {
                            return entry.Name;
                        }
                    }
                }
            }

            string resolved = NativeMethods.GetProcessNameFast(pid);
            lock (PidCacheLock)
            {
                if (PidCache.Count >= PidCacheMaxEntries)
                {
                    PidCache.Clear();
                }
                PidCache[pid] = new PidCacheEntry { Name = resolved, TickMs = now };
            }
            return resolved;
        }
    }
}
