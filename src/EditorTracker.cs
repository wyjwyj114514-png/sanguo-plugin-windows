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

        private static readonly HashSet<string> KnownChatApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Weixin",
            "WeChat",
            "QQ",
            "TIM",
            "WXWork",
            "DingTalk",
            "Feishu",
            "Lark",
            "Telegram",
            "Discord"
        };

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
            "notepad",
            "Code",
            "Obsidian",
            "Typora"
        };

        private readonly int _ownProcessId;
        private readonly object _sync = new object();
        private Thread _worker;
        private volatile bool _stopRequested;
        private volatile bool _enabled = true;
        private volatile bool _paused;
        private IntPtr _floatingHwnd = IntPtr.Zero;
        private IntPtr _toastHwnd = IntPtr.Zero;
        private IntPtr _settingsHwnd = IntPtr.Zero;
        private IntPtr _ownDraftHwnd = IntPtr.Zero;
        private TrackedTarget _lastVisibleTarget;
        private DateTime _lastSeenUtc = DateTime.MinValue;
        private readonly TimeSpan _hideGrace = TimeSpan.FromMilliseconds(350);
        private string _lastLogKey = string.Empty;

        public event Action<TrackedTarget> TargetChanged;

        public EditorTracker()
        {
            _ownProcessId = Process.GetCurrentProcess().Id;
        }

        public bool Enabled
        {
            get { return _enabled; }
            set { _enabled = value; }
        }

        public bool Paused
        {
            get { return _paused; }
            set { _paused = value; }
        }

        public void SetOwnHandles(IntPtr floatingHwnd, IntPtr toastHwnd, IntPtr settingsHwnd, IntPtr ownDraftHwnd)
        {
            lock (_sync)
            {
                _floatingHwnd = floatingHwnd;
                _toastHwnd = toastHwnd;
                _settingsHwnd = settingsHwnd;
                _ownDraftHwnd = ownDraftHwnd;
            }
        }

        public void Start()
        {
            if (_worker != null) return;
            _stopRequested = false;
            _worker = new Thread(WorkerLoop);
            _worker.IsBackground = true;
            _worker.SetApartmentState(ApartmentState.MTA);
            _worker.Name = "SanguoEditorTracker";
            _worker.Start();
        }

        public void Stop()
        {
            _stopRequested = true;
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
        }

        private void WorkerLoop()
        {
            while (!_stopRequested)
            {
                try
                {
                    if (!_enabled || _paused)
                    {
                        Thread.Sleep(180);
                        continue;
                    }

                    TrackedTarget next = ProbeCurrentTarget();
                    if (next != null)
                    {
                        if (next.Visible)
                        {
                            _lastVisibleTarget = next;
                            _lastSeenUtc = DateTime.UtcNow;
                            RaiseTargetChanged(next);
                        }
                        else
                        {
                            bool withinGrace = _lastVisibleTarget != null
                                && (DateTime.UtcNow - _lastSeenUtc) < _hideGrace
                                && !next.IsOwnDraftBox;
                            if (!withinGrace)
                            {
                                _lastVisibleTarget = null;
                                RaiseTargetChanged(next);
                            }
                        }
                    }
                }
                catch
                {
                }
                Thread.Sleep(160);
            }
        }

        private void RaiseTargetChanged(TrackedTarget target)
        {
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
            lock (_sync)
            {
                floatingHwnd = _floatingHwnd;
                toastHwnd = _toastHwnd;
                settingsHwnd = _settingsHwnd;
                ownDraftHwnd = _ownDraftHwnd;
            }

            // Clicking our own non-activating overlays keeps previous target alive.
            if (fg == floatingHwnd || fg == toastHwnd)
            {
                return null;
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
                        Rectangle caretRect = GetCaretScreenRect(hasGui, gui);
                        Rectangle anchor = caretRect.IsEmpty ? r.ToRectangle() : caretRect;
                        TrackedTarget ownTarget = new TrackedTarget();
                        ownTarget.Visible = true;
                        ownTarget.ForegroundHwnd = fg;
                        ownTarget.AnchorRect = NudgeAroundImeCandidate(anchor);
                        ownTarget.IsOwnDraftBox = true;
                        ownTarget.ProcessName = "SanguoPlugin";
                        ownTarget.HasLiveCaret = !caretRect.IsEmpty;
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

            string procName = GetProcessNameSafe((int)pid);
            if (BlockedProcesses.Contains(procName))
            {
                return new TrackedTarget();
            }

            // Ignore IME candidate popups themselves if one temporarily takes foreground.
            if (IsImeWindowClass(cls))
            {
                return null;
            }

            Rectangle liveCaret = GetCaretScreenRect(hasGui, gui);
            bool hasLiveCaret = !liveCaret.IsEmpty;
            bool isChatApp = KnownChatApps.Contains(procName);
            Rectangle winRect = Rectangle.Empty;
            NativeMethods.RECT fgRect;
            if (NativeMethods.GetWindowRect(fg, out fgRect))
            {
                winRect = fgRect.ToRectangle();
            }
            if (!IsValidScreenRect(winRect))
            {
                LogTransition(procName, cls, hasLiveCaret, false, "minimized", "none", false);
                return new TrackedTarget();
            }

            bool editable = false;
            bool blockedByPassword = false;
            bool textPatEditable = false;
            Rectangle textCaret = Rectangle.Empty;
            Rectangle uiaRect = Rectangle.Empty;
            string ctName = "none";

            try
            {
                AutomationElement focused = AutomationElement.FocusedElement;
                if (focused != null)
                {
                    object isPwd = focused.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true);
                    if (isPwd is bool && (bool)isPwd)
                    {
                        blockedByPassword = true;
                        LogTransition(procName, cls, hasLiveCaret, false, "password", ctName, false);
                        return new TrackedTarget();
                    }

                    object enabledObj = focused.GetCurrentPropertyValue(AutomationElement.IsEnabledProperty, true);
                    bool isEnabled = !(enabledObj is bool) || (bool)enabledObj;
                    if (!isEnabled)
                    {
                        LogTransition(procName, cls, hasLiveCaret, false, "disabled", ctName, false);
                        return new TrackedTarget();
                    }

                    ControlType ct = focused.Current.ControlType;
                    if (ct != null) ctName = ct.ProgrammaticName.Replace("ControlType.", string.Empty);
                    bool isReadOnly = IsElementReadOnly(focused);

                    bool hasTextPat = false;
                    object textPatObj;
                    TextPattern tp = null;
                    if (focused.TryGetCurrentPattern(TextPattern.Pattern, out textPatObj))
                    {
                        tp = textPatObj as TextPattern;
                        hasTextPat = (tp != null);
                    }
                    if (tp != null)
                    {
                        textPatEditable = IsTextPatternEditable(tp);
                        if (textPatEditable)
                        {
                            textCaret = GetTextPatternCaretRect(tp);
                        }
                    }

                    Rect br = focused.Current.BoundingRectangle;
                    if (!br.IsEmpty && !double.IsInfinity(br.Width) && !double.IsInfinity(br.Height)
                        && br.Width >= 24 && br.Height >= 14)
                    {
                        Rectangle candidate = new Rectangle((int)Math.Round(br.Left), (int)Math.Round(br.Top), (int)Math.Round(br.Width), (int)Math.Round(br.Height));
                        if (IsValidScreenRect(candidate))
                        {
                            uiaRect = candidate;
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
                    else if (!isReadOnly && KnownChatOrEditorProcesses.Contains(procName)
                        && ((hasLiveCaret) || (uiaRect.Width >= 60 && uiaRect.Height >= 16 && focused.Current.HasKeyboardFocus)))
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
                if (hasLiveCaret && KnownChatOrEditorProcesses.Contains(procName))
                {
                    editable = true;
                }
            }

            if (!blockedByPassword && !editable && hasLiveCaret && !IsConsoleClass(cls))
            {
                editable = true;
            }

            bool isMainChatWindow = isChatApp && IsValidScreenRect(winRect) && winRect.Width >= 500 && winRect.Height >= 400;
            if (!blockedByPassword && !editable && isMainChatWindow)
            {
                editable = true;
            }

            if (!editable)
            {
                LogTransition(procName, cls, hasLiveCaret, false, "not-editable", ctName, textPatEditable);
                return new TrackedTarget();
            }

            Rectangle chosenAnchor = Rectangle.Empty;
            string anchorSrc = "none";
            if (hasLiveCaret && IsValidScreenRect(liveCaret))
            {
                chosenAnchor = liveCaret;
                anchorSrc = "caret";
            }
            else if (IsValidScreenRect(textCaret))
            {
                chosenAnchor = textCaret;
                anchorSrc = "uia-caret";
            }
            else if (IsValidScreenRect(uiaRect) && uiaRect.Height < winRect.Height * 0.75)
            {
                if (uiaRect.Width >= 260 && uiaRect.Height >= 60)
                {
                    // Multi-line chat input (e.g., QQNT ProseMirror 836x149): sit at top-right edge to avoid emoji toolbar.
                    chosenAnchor = new Rectangle(uiaRect.Right - 96, uiaRect.Top, 2, 16);
                }
                else
                {
                    chosenAnchor = new Rectangle(uiaRect.Left + 16, uiaRect.Top, Math.Max(4, uiaRect.Width - 16), uiaRect.Height);
                }
                anchorSrc = "uia";
            }
            else if (isMainChatWindow)
            {
                chosenAnchor = ComputeChatFallbackAnchor(winRect);
                anchorSrc = "chat-fallback";
            }
            else
            {
                LogTransition(procName, cls, hasLiveCaret, false, "no-anchor", ctName, textPatEditable);
                return new TrackedTarget();
            }

            if (chosenAnchor.IsEmpty)
            {
                LogTransition(procName, cls, hasLiveCaret, false, "empty-anchor", ctName, textPatEditable);
                return new TrackedTarget();
            }

            chosenAnchor = NudgeAroundImeCandidate(chosenAnchor);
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

        private static bool IsElementReadOnly(AutomationElement el)
        {
            try
            {
                object patObj;
                if (el.TryGetCurrentPattern(ValuePattern.Pattern, out patObj))
                {
                    ValuePattern vp = patObj as ValuePattern;
                    if (vp != null && vp.Current.IsReadOnly)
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

        private static bool IsImeWindowClass(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return false;
            return cls.IndexOf("Sogou", StringComparison.OrdinalIgnoreCase) >= 0
                || cls.IndexOf("SoPY", StringComparison.OrdinalIgnoreCase) >= 0
                || cls.IndexOf("Microsoft.IME", StringComparison.OrdinalIgnoreCase) >= 0
                || cls.IndexOf("Candidate", StringComparison.OrdinalIgnoreCase) >= 0
                || string.Equals(cls, "IME", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsConsoleClass(string cls)
        {
            return string.Equals(cls, "ConsoleWindowClass", StringComparison.OrdinalIgnoreCase);
        }

        private static Rectangle NudgeAroundImeCandidate(Rectangle anchor)
        {
            List<Rectangle> imeRects = new List<Rectangle>();
            try
            {
                NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    if (!NativeMethods.IsWindowVisible(hWnd)) return true;
                    string c = NativeMethods.GetWindowClassName(hWnd);
                    if (!IsImeWindowClass(c)) return true;
                    NativeMethods.RECT nr;
                    if (NativeMethods.GetWindowRect(hWnd, out nr))
                    {
                        if (nr.Width >= 40 && nr.Height >= 18 && nr.Width <= 1200 && nr.Height <= 300)
                        {
                            imeRects.Add(nr.ToRectangle());
                        }
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch
            {
            }

            if (imeRects.Count == 0) return anchor;

            // Default pill sits just above the anchor (around y - 42, height 30).
            Rectangle candidatePill = new Rectangle(anchor.Left + 8, anchor.Top - 44, 80, 34);
            for (int i = 0; i < imeRects.Count; i++)
            {
                Rectangle ir = imeRects[i];
                if (candidatePill.IntersectsWith(ir))
                {
                    int newTop = Math.Min(anchor.Top, ir.Top) - 4;
                    return new Rectangle(anchor.Left, newTop, anchor.Width, anchor.Height);
                }
            }
            return anchor;
        }

        private static string GetProcessNameSafe(int pid)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    return p.ProcessName ?? string.Empty;
                }
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
