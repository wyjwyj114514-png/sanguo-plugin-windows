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
        public const int MaxDraftLength = 2000;

        public static async Task<string> ExecuteUniversalReplaceAsync(
            IntPtr targetHwnd,
            AppConfig cfg,
            Control staOwner,
            CancellationToken ct,
            Action<string> notify)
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

            WaitForModifiersRelease(400);
            ct.ThrowIfCancellationRequested();

            string captured = null;
            await RunOnStaAsync(staOwner, delegate
            {
                using (ClipboardSnapshot snap = CaptureClipboard())
                {
                    // Try copying selection first.
                    uint seq1 = NativeMethods.GetClipboardSequenceNumber();
                    SendCtrlChord(NativeMethods.VK_C);
                    bool selChanged = WaitClipboardChange(seq1, 150);
                    string selText = selChanged ? GetClipboardTextSafe() : string.Empty;

                    if (!string.IsNullOrEmpty(selText))
                    {
                        captured = selText;
                    }
                    else
                    {
                        // No selection: select all inside current box and copy.
                        SendCtrlChord(NativeMethods.VK_A);
                        Thread.Sleep(45);
                        uint seq2 = NativeMethods.GetClipboardSequenceNumber();
                        SendCtrlChord(NativeMethods.VK_C);
                        bool allChanged = WaitClipboardChange(seq2, 180);
                        string allText = allChanged ? GetClipboardTextSafe() : string.Empty;
                        captured = allText;
                    }

                    // Always restore user's original clipboard before network call.
                    RestoreClipboard(snap);
                }
            }).ConfigureAwait(false);

            string trimmed = (captured ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                Notify(notify, "当前输入框为空");
                return null;
            }
            if (trimmed.Length > MaxDraftLength)
            {
                Notify(notify, "文本超过 2000 字，请先选中要改写的句子");
                return null;
            }

            string rewritten = await SanguoRewriter.RewriteAsync(cfg, trimmed, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            IntPtr currentFg = NativeMethods.GetForegroundWindow();
            if (currentFg == targetHwnd)
            {
                await RunOnStaAsync(staOwner, delegate
                {
                    using (ClipboardSnapshot snap = CaptureClipboard())
                    {
                        SetClipboardTextSafe(rewritten);
                        Thread.Sleep(25);
                        // Paste rewritten text only. Never send Enter.
                        SendCtrlChord(NativeMethods.VK_V);
                        Thread.Sleep(220);
                        RestoreClipboard(snap);
                    }
                }).ConfigureAwait(false);
                Notify(notify, "已替换为老三国台词（未发送）");
            }
            else
            {
                await RunOnStaAsync(staOwner, delegate
                {
                    SetClipboardTextSafe(rewritten);
                }).ConfigureAwait(false);
                Notify(notify, "窗口已切换，台词已复制到剪贴板");
            }

            return rewritten;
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
            int waited = 0;
            while (waited < maxWaitMs)
            {
                bool anyDown = IsKeyDown(NativeMethods.VK_MENU)
                    || IsKeyDown(NativeMethods.VK_CONTROL)
                    || IsKeyDown(NativeMethods.VK_SHIFT)
                    || IsKeyDown(NativeMethods.VK_LWIN)
                    || IsKeyDown(NativeMethods.VK_RWIN);
                if (!anyDown) return;
                Thread.Sleep(20);
                waited += 20;
            }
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
                    Thread.Sleep(15);
                    return true;
                }
                Thread.Sleep(15);
                elapsed += 15;
            }
            return NativeMethods.GetClipboardSequenceNumber() != initialSeq;
        }

        private static void SendCtrlChord(ushort vk)
        {
            NativeMethods.INPUT[] inputs = new NativeMethods.INPUT[4];
            inputs[0] = CreateKeyInput(NativeMethods.VK_CONTROL, false);
            inputs[1] = CreateKeyInput(vk, false);
            inputs[2] = CreateKeyInput(vk, true);
            inputs[3] = CreateKeyInput(NativeMethods.VK_CONTROL, true);
            NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(NativeMethods.INPUT)));
        }

        private static NativeMethods.INPUT CreateKeyInput(ushort vk, bool keyUp)
        {
            NativeMethods.INPUT input = new NativeMethods.INPUT();
            input.type = NativeMethods.INPUT_KEYBOARD;
            input.U.ki.wVk = vk;
            input.U.ki.wScan = 0;
            input.U.ki.dwFlags = keyUp ? NativeMethods.KEYEVENTF_KEYUP : 0;
            input.U.ki.time = 0;
            input.U.ki.dwExtraInfo = IntPtr.Zero;
            return input;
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
