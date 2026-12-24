using System;
using System.Collections.Specialized;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SanguoPlugin
{
    internal sealed class ClipboardSnapshot : IDisposable
    {
        public bool HasUnicodeText;
        public string UnicodeText;
        public bool HasText;
        public string Text;
        public bool HasRtf;
        public string Rtf;
        public bool HasHtml;
        public string Html;
        public bool HasFileDrop;
        public StringCollection FileDropList;
        public bool HasImage;
        public Image ClonedImage;
        public bool WasEmpty;

        public void Dispose()
        {
            if (ClonedImage != null)
            {
                ClonedImage.Dispose();
                ClonedImage = null;
            }
        }
    }

    internal static class TextReplacer
    {
        private static readonly Expansion Session = new Expansion();

        public static async Task<string> ExecuteUniversalReplaceAsync(
            IntPtr targetHwnd,
            AppConfig cfg,
            Control staOwner,
            CancellationToken ct,
            Action<string> notify, bool undo = false)
        {
            if (targetHwnd == IntPtr.Zero)
            {
                Notify(notify, "未找到目标输入框");
                return null;
            }

            // Double-check password safety right before sending any keystrokes.
            if (EditorTracker.IsFocusedElementPassword())
            {
                Notify(notify, "密码框已自动跳过");
                return null;
            }

            await Task.Run(delegate { WaitForModifiersRelease(900); }).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            CheckTarget(targetHwnd, ct);
            string captured = null;
            string mode = "none";
            ClipboardSnapshot snap = null;
            Exception readErr = null;
            try
            {
                // Step 1 (STA): snapshot user clipboard and clear it so Ctrl+C change detection is reliable.
                await RunOnStaAsync(staOwner, delegate
                {
                    snap = CaptureClipboard();
                    ClearClipboardSafe();
                }).ConfigureAwait(false);

                // Step 2 (Worker): try copying active selection first (never block STA UI thread).
                bool selChanged = false;
                uint seq1 = NativeMethods.GetClipboardSequenceNumber();
                await Task.Run(delegate
                {
                    SendCtrlChord(NativeMethods.VK_C);
                    selChanged = WaitClipboardChange(seq1, 240);
                }).ConfigureAwait(false);

                string selText = string.Empty;
                await RunOnStaAsync(staOwner, delegate
                {
                    selText = GetClipboardTextSafe();
                }).ConfigureAwait(false);

                if (!string.IsNullOrEmpty(selText))
                {
                    captured = selText;
                    mode = "sel";
                }
                else
                {
                    // Step 3 (Worker): no selection -> select all in current box and copy.
                    bool allChanged = false;
                    await Task.Run(delegate
                    {
                        SendCtrlChord(NativeMethods.VK_A);
                        Thread.Sleep(70);
                        uint seq2 = NativeMethods.GetClipboardSequenceNumber();
                        SendCtrlChord(NativeMethods.VK_C);
                        allChanged = WaitClipboardChange(seq2, 280);
                    }).ConfigureAwait(false);

                    string allText = string.Empty;
                    await RunOnStaAsync(staOwner, delegate
                    {
                        allText = GetClipboardTextSafe();
                    }).ConfigureAwait(false);

                    // Slow-Qt fallback: retry Ctrl+A + Ctrl+C once.
                    if (string.IsNullOrEmpty(allText))
                    {
                        await Task.Run(delegate
                        {
                            SendCtrlChord(NativeMethods.VK_A);
                            Thread.Sleep(90);
                            uint seq3 = NativeMethods.GetClipboardSequenceNumber();
                            SendCtrlChord(NativeMethods.VK_C);
                            allChanged = WaitClipboardChange(seq3, 300) || allChanged;
                        }).ConfigureAwait(false);

                        await RunOnStaAsync(staOwner, delegate
                        {
                            allText = GetClipboardTextSafe();
                        }).ConfigureAwait(false);
                    }

                    captured = allText;
                    mode = "all";
                    DiagLog.Write(string.Format("read selChanged={0} allChanged={1} len={2}",
                        selChanged ? "1" : "0", allChanged ? "1" : "0", (captured ?? string.Empty).Length));

                    // UIA TextPattern fallback for ProseMirror / contenteditable if Ctrl+C missed.
                    if (string.IsNullOrEmpty(captured))
                    {
                        string tpText = EditorTracker.GetFocusedEditableTextFallback(-1);
                        if (!string.IsNullOrEmpty(tpText))
                        {
                            captured = tpText;
                            mode = "all";
                            DiagLog.Write("read uia-textpat fallback len=" + tpText.Length);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                readErr = ex;
            }

            // Always restore user's original clipboard before network call (outside finally for C# 5).
            if (snap != null)
            {
                await RunOnStaAsync(staOwner, delegate
                {
                    RestoreClipboard(snap);
                }).ConfigureAwait(false);
                snap.Dispose();
            }
            if (readErr != null)
            {
                throw readErr;
            }

            string trimmed = (captured ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                DiagLog.Write("replace abort=empty mode=" + mode);
                Notify(notify, "未读取到输入文字，请先点击聊天输入框或选中文字");
                return null;
            }
            Expansion.Change change = await Session.PrepareAsync(cfg, targetHwnd, trimmed, undo, ct).ConfigureAwait(false);
            string rewritten = change.After.Text.Replace("\n", "\r\n");
            ct.ThrowIfCancellationRequested();

            IntPtr currentFg = NativeMethods.GetForegroundWindow();
            bool fgMatch = (currentFg == targetHwnd);
            DiagLog.Write(string.Format("replace mode={0} inLen={1} outLen={2} fgMatch={3}",
                mode, trimmed.Length, rewritten.Length, fgMatch ? "1" : "0"));

            if (fgMatch)
            {
                ClipboardSnapshot snap2 = null;
                Exception pasteErr = null;
                try
                {
                    await RunOnStaAsync(staOwner, delegate
                    {
                        snap2 = CaptureClipboard();
                        ClearClipboardSafe();
                    }).ConfigureAwait(false);

                    uint pasteSequence = 0;
                    // Re-read the actual selection after a long request. A foreground HWND
                    // alone does not distinguish two chats inside the same window.
                    await Task.Run(delegate
                    {
                        CheckTarget(targetHwnd, ct);
                        if (mode == "all")
                        {
                            SendCtrlChord(NativeMethods.VK_A);
                            Thread.Sleep(50);
                        }
                        CheckTarget(targetHwnd, ct);
                        uint seq = NativeMethods.GetClipboardSequenceNumber();
                        SendCtrlChord(NativeMethods.VK_C);
                        WaitClipboardChange(seq, 400);
                    }).ConfigureAwait(false);
                    await RunOnStaAsync(staOwner, delegate
                    {
                        string current = GetClipboardTextSafe();
                        if (string.IsNullOrEmpty(current) && mode == "all")
                            current = EditorTracker.GetFocusedEditableTextFallback(-1);
                        if (string.IsNullOrEmpty(current) || current.Replace("\r\n", "\n") != captured.Replace("\r\n", "\n"))
                            throw new InvalidOperationException("输入内容或选区已变化，未覆盖原稿");
                        SetClipboardTextSafe(rewritten);
                        pasteSequence = NativeMethods.GetClipboardSequenceNumber();
                        if (GetClipboardTextSafe() != rewritten)
                            throw new InvalidOperationException("剪贴板写入未成功，未替换");
                    }).ConfigureAwait(false);
                    await Task.Run(delegate
                    {
                        Thread.Sleep(35);
                        CheckTarget(targetHwnd, ct);
                        if (NativeMethods.GetClipboardSequenceNumber() != pasteSequence)
                            throw new InvalidOperationException("剪贴板已变化，未替换");
                        SendCtrlChord(NativeMethods.VK_V);
                        Thread.Sleep(320);
                    }).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    pasteErr = ex;
                }

                if (snap2 != null)
                {
                    await RunOnStaAsync(staOwner, delegate
                    {
                        RestoreClipboard(snap2);
                    }).ConfigureAwait(false);
                    snap2.Dispose();
                }
                if (pasteErr != null)
                {
                    throw pasteErr;
                }
                Notify(notify, undo ? "已回退上一版" : "第" + change.After.Round + "轮 · " + rewritten.Length + "字（未发送）");
            }
            else
            {
                await RunOnStaAsync(staOwner, delegate
                {
                    SetClipboardTextSafe(rewritten);
                }).ConfigureAwait(false);
                Notify(notify, "窗口已切换，台词已复制到剪贴板");
            }

            Session.Accept(change);
            return rewritten;
        }

        private static void CheckTarget(IntPtr hwnd, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (NativeMethods.GetForegroundWindow() != hwnd || EditorTracker.IsFocusedElementPassword())
                throw new InvalidOperationException("输入框已切换，未替换");
        }

        public static void CopyTextSafe(Control staOwner, string text)
        {
            if (staOwner != null && staOwner.InvokeRequired)
            {
                staOwner.BeginInvoke(new Action(delegate { SetClipboardTextSafe(text); }));
            }
            else
            {
                SetClipboardTextSafe(text);
            }
        }

        private static void Notify(Action<string> notify, string message)
        {
            if (notify != null)
            {
                notify(message);
            }
        }

        private static Task RunOnStaAsync(Control owner, Action action)
        {
            TaskCompletionSource<bool> tcs = new TaskCompletionSource<bool>();
            if (owner != null && owner.IsHandleCreated && owner.InvokeRequired)
            {
                owner.BeginInvoke(new Action(delegate
                {
                    try
                    {
                        action();
                        tcs.SetResult(true);
                    }
                    catch (Exception ex)
                    {
                        tcs.SetException(ex);
                    }
                }));
            }
            else
            {
                try
                {
                    action();
                    tcs.SetResult(true);
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            }
            return tcs.Task;
        }

        private static void WaitForModifiersRelease(int maxWaitMs)
        {
            bool altWasDown = IsKeyDown(NativeMethods.VK_MENU)
                || IsKeyDown(NativeMethods.VK_LMENU)
                || IsKeyDown(NativeMethods.VK_RMENU);

            int waited = 0;
            while (waited < maxWaitMs)
            {
                bool anyDown = IsKeyDown(NativeMethods.VK_MENU)
                    || IsKeyDown(NativeMethods.VK_LMENU)
                    || IsKeyDown(NativeMethods.VK_RMENU)
                    || IsKeyDown(NativeMethods.VK_CONTROL)
                    || IsKeyDown(NativeMethods.VK_SHIFT)
                    || IsKeyDown(NativeMethods.VK_LWIN)
                    || IsKeyDown(NativeMethods.VK_RWIN);
                if (!anyDown) break;
                Thread.Sleep(20);
                waited += 20;
            }

            if (altWasDown)
            {
                // Ensure Alt key-up is flushed so Qt5 never activates the window menu bar.
                if (IsKeyDown(NativeMethods.VK_LMENU)) SendSingleKey(NativeMethods.VK_LMENU, true);
                if (IsKeyDown(NativeMethods.VK_RMENU)) SendSingleKey(NativeMethods.VK_RMENU, true);
            }
            Thread.Sleep(35);
        }

        private static bool IsKeyDown(ushort vk)
        {
            return (NativeMethods.GetAsyncKeyState((int)vk) & 0x8000) != 0;
        }

        private static bool WaitClipboardChange(uint initialSeq, int timeoutMs)
        {
            int elapsed = 0;
            while (elapsed < timeoutMs)
            {
                if (NativeMethods.GetClipboardSequenceNumber() != initialSeq)
                {
                    Thread.Sleep(20);
                    return true;
                }
                Thread.Sleep(15);
                elapsed += 15;
            }
            return NativeMethods.GetClipboardSequenceNumber() != initialSeq;
        }

        // Send step-by-step with VK_LCONTROL and hardware scan codes so Qt 5.15 (Weixin.exe) reliably handles it.
        private static void SendCtrlChord(ushort vk)
        {
            SendSingleKey(NativeMethods.VK_LCONTROL, false);
            Thread.Sleep(25);
            SendSingleKey(vk, false);
            Thread.Sleep(35);
            SendSingleKey(vk, true);
            Thread.Sleep(25);
            SendSingleKey(NativeMethods.VK_LCONTROL, true);
            Thread.Sleep(20);
        }

        private static void SendSingleKey(ushort vk, bool keyUp)
        {
            NativeMethods.INPUT[] inputs = new NativeMethods.INPUT[1];
            inputs[0] = CreateKeyInput(vk, keyUp);
            NativeMethods.SendInput(1, inputs, Marshal.SizeOf(typeof(NativeMethods.INPUT)));
        }

        internal static NativeMethods.INPUT CreateKeyInput(ushort vk, bool keyUp)
        {
            NativeMethods.INPUT input = new NativeMethods.INPUT();
            input.type = NativeMethods.INPUT_KEYBOARD;
            input.U.ki.wVk = vk;
            input.U.ki.wScan = NativeMethods.GetScanCode(vk);
            input.U.ki.dwFlags = keyUp ? NativeMethods.KEYEVENTF_KEYUP : 0;
            input.U.ki.time = 0;
            input.U.ki.dwExtraInfo = IntPtr.Zero;
            return input;
        }

        private static void ClearClipboardSafe()
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    Clipboard.Clear();
                    return;
                }
                catch (ExternalException)
                {
                    Thread.Sleep(20);
                }
                catch
                {
                    return;
                }
            }
        }

        private static ClipboardSnapshot CaptureClipboard()
        {
            ClipboardSnapshot snap = new ClipboardSnapshot();
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    IDataObject data = Clipboard.GetDataObject();
                    if (data == null)
                    {
                        snap.WasEmpty = true;
                        return snap;
                    }

                    bool any = false;
                    if (data.GetDataPresent(DataFormats.UnicodeText))
                    {
                        string s = data.GetData(DataFormats.UnicodeText) as string;
                        if (s != null) { snap.HasUnicodeText = true; snap.UnicodeText = s; any = true; }
                    }
                    if (data.GetDataPresent(DataFormats.Text))
                    {
                        string s = data.GetData(DataFormats.Text) as string;
                        if (s != null) { snap.HasText = true; snap.Text = s; any = true; }
                    }
                    if (data.GetDataPresent(DataFormats.Rtf))
                    {
                        string s = data.GetData(DataFormats.Rtf) as string;
                        if (s != null) { snap.HasRtf = true; snap.Rtf = s; any = true; }
                    }
                    if (data.GetDataPresent(DataFormats.Html))
                    {
                        string s = data.GetData(DataFormats.Html) as string;
                        if (s != null) { snap.HasHtml = true; snap.Html = s; any = true; }
                    }
                    if (data.GetDataPresent(DataFormats.FileDrop))
                    {
                        string[] files = data.GetData(DataFormats.FileDrop) as string[];
                        if (files != null && files.Length > 0)
                        {
                            StringCollection sc = new StringCollection();
                            sc.AddRange(files);
                            snap.HasFileDrop = true;
                            snap.FileDropList = sc;
                            any = true;
                        }
                    }
                    if (data.GetDataPresent(DataFormats.Bitmap))
                    {
                        Image img = data.GetData(DataFormats.Bitmap) as Image;
                        if (img != null)
                        {
                            snap.HasImage = true;
                            snap.ClonedImage = new Bitmap(img);
                            any = true;
                        }
                    }
                    snap.WasEmpty = !any;
                    return snap;
                }
                catch (ExternalException)
                {
                    Thread.Sleep(25);
                }
                catch
                {
                    snap.WasEmpty = true;
                    return snap;
                }
            }
            snap.WasEmpty = true;
            return snap;
        }

        private static void RestoreClipboard(ClipboardSnapshot snap)
        {
            if (snap == null) return;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (snap.WasEmpty)
                    {
                        Clipboard.Clear();
                        return;
                    }
                    DataObject dobj = new DataObject();
                    if (snap.HasUnicodeText) dobj.SetData(DataFormats.UnicodeText, snap.UnicodeText);
                    if (snap.HasText) dobj.SetData(DataFormats.Text, snap.Text);
                    if (snap.HasRtf) dobj.SetData(DataFormats.Rtf, snap.Rtf);
                    if (snap.HasHtml) dobj.SetData(DataFormats.Html, snap.Html);
                    if (snap.HasFileDrop && snap.FileDropList != null)
                    {
                        string[] arr = new string[snap.FileDropList.Count];
                        snap.FileDropList.CopyTo(arr, 0);
                        dobj.SetData(DataFormats.FileDrop, arr);
                    }
                    if (snap.HasImage && snap.ClonedImage != null)
                    {
                        dobj.SetData(DataFormats.Bitmap, new Bitmap(snap.ClonedImage));
                    }
                    Clipboard.SetDataObject(dobj, true);
                    return;
                }
                catch (ExternalException)
                {
                    Thread.Sleep(25);
                }
                catch
                {
                    return;
                }
            }
        }

        private static string GetClipboardTextSafe()
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                    {
                        return Clipboard.GetText(TextDataFormat.UnicodeText) ?? string.Empty;
                    }
                    return string.Empty;
                }
                catch (ExternalException)
                {
                    Thread.Sleep(20);
                }
                catch
                {
                    return string.Empty;
                }
            }
            return string.Empty;
        }

        private static void SetClipboardTextSafe(string text)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    Clipboard.SetText(text ?? string.Empty, TextDataFormat.UnicodeText);
                    return;
                }
                catch (ExternalException)
                {
                    Thread.Sleep(20);
                }
                catch
                {
                    return;
                }
            }
        }
    }
}
