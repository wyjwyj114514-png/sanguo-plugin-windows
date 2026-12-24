using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace SanguoPlugin
{
    internal static class Program
    {
        private const string SingleInstanceMutexName = @"Local\SanguoPluginWindows_SingleInstance";
        private static readonly uint WakeMessageId = NativeMethods.RegisterWindowMessage("SanguoPluginWindows_WakeSettings");

        [STAThread]
        private static int Main(string[] args)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
            NativeMethods.TryEnablePerMonitorDpi();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool selfTest = false;
            bool probeSamples = false;
            bool forceShow = false;
            string androidRewriterPath = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "--self-test", StringComparison.OrdinalIgnoreCase))
                {
                    selfTest = true;
                }
                else if (string.Equals(a, "--probe-samples", StringComparison.OrdinalIgnoreCase))
                {
                    probeSamples = true;
                }
                else if (string.Equals(a, "--show", StringComparison.OrdinalIgnoreCase))
                {
                    forceShow = true;
                }
                else if (string.Equals(a, "--android-rewriter", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    androidRewriterPath = args[++i];
                }
            }

            if (selfTest)
            {
                return RunSelfTests(androidRewriterPath);
            }

            if (probeSamples)
            {
                return RunProbeSamples();
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, SingleInstanceMutexName, out createdNew))
            {
                if (!createdNew)
                {
                    NativeMethods.PostMessage(NativeMethods.HWND_BROADCAST, WakeMessageId, IntPtr.Zero, IntPtr.Zero);
                    return 0;
                }

                using (SanguoAppContext ctx = new SanguoAppContext(WakeMessageId, forceShow))
                {
                    Application.Run(ctx);
                }
            }
            return 0;
        }

        private static int RunSelfTests(string androidRewriterPath)
        {
            DiagLog.Enabled = false;
            List<string> failures = new List<string>();
            int passed = 0;
            StringBuilder report = new StringBuilder();

            Action<string, Action> test = delegate(string name, Action body)
            {
                try
                {
                    body();
                    passed++;
                    report.AppendLine("[PASS] " + name);
                }
                catch (Exception ex)
                {
                    failures.Add(name + ": " + ex.Message);
                    report.AppendLine("[FAIL] " + name + " -> " + ex.GetType().Name + ": " + ex.Message);
                }
            };

            test("EffectiveModel parity (Endpoint.kt)", delegate
            {
                AssertEq("deepseek-flash", AppConfig.EffectiveModel("https://api.deepseek.com/chat/completions", ""), "official empty");
                AssertEq("deepseek-flash", AppConfig.EffectiveModel("https://api.deepseek.com/chat/completions", "deepseek-chat"), "official legacy");
                AssertEq("deepseek-flash", AppConfig.EffectiveModel("https://api.deepseek.com/v1/chat/completions/", "deepseek-chat"), "official v1 legacy");
                AssertEq("deepseek-reasoner", AppConfig.EffectiveModel("https://api.deepseek.com/chat/completions", "deepseek-reasoner"), "official custom");
                AssertEq("deepseek-chat", AppConfig.EffectiveModel("https://example.com/v1/chat/completions", ""), "other empty");
                AssertEq("deepseek-chat", AppConfig.EffectiveModel("https://example.com/v1/chat/completions", "deepseek-chat"), "other keeps legacy");
                AssertEq("Qwen/Qwen2.5-72B", AppConfig.EffectiveModel("https://api.siliconflow.cn/v1/chat/completions", "Qwen/Qwen2.5-72B"), "siliconflow");
            });

            test("AppConfig SaveTo/LoadFrom round-trip", delegate
            {
                string tmpDir = Path.Combine(Path.GetTempPath(), "sanguo-cfg-test-" + Guid.NewGuid().ToString("N"));
                try
                {
                    string cfgFile = Path.Combine(tmpDir, "config.json");
                    AppConfig c = new AppConfig();
                    c.ApiUrl = "https://api.deepseek.com/chat/completions";
                    c.ApiKey = "mock-placeholder-key";
                    c.Model = "deepseek-chat";
                    c.HotkeyModifiers = NativeMethods.MOD_ALT | NativeMethods.MOD_SHIFT;
                    c.HotkeyKey = (int)Keys.S;
                    c.AnchorMode = "Pinned";
                    c.PinnedX = 320;
                    c.PinnedY = 480;
                    c.SaveTo(cfgFile);

                    AppConfig loaded = AppConfig.LoadFrom(cfgFile);
                    AssertEq("deepseek-flash", loaded.Model, "normalized model");
                    AssertEq("mock-placeholder-key", loaded.ApiKey, "key roundtrip");
                    AssertEq("Pinned", loaded.AnchorMode, "anchor mode");
                    AssertEq(320, loaded.PinnedX, "pinned x");
                    AssertEq("Alt + Shift + S", AppConfig.FormatHotkey(loaded.HotkeyModifiers, loaded.HotkeyKey), "hotkey format");
                }
                finally
                {
                    try
                    {
                        if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
                    }
                    catch
                    {
                    }
                }
            });

            test("CleanOutput edge cases (multiline, CJK spacing, prefixes, quotes, meta)", delegate
            {
                AssertEq("甚善！此事某已尽数知晓！\n第二行也保留", SanguoRewriter.CleanOutput("<改写>**改写：“甚善！  此事某已尽数知晓！”**</改写>\n第二行也保留", true), "tags + md + prefix + cjk space + multiline preserved");
                AssertEq("老兄，莫急！", SanguoRewriter.CleanOutput("老兄，\n莫急！", false), "single-line mode joins CJK newline without truncation");
                AssertEq("贤弟！今宵戌时，可愿随某围炉共涮，小酌几杯？", SanguoRewriter.CleanOutput("-> 「`贤弟！今宵戌时，可愿随某围炉共涮，小酌几杯？`」"), "arrow + corner quotes + backticks");
                AssertEq("足下何故迟迟未至？", SanguoRewriter.CleanOutput("<原文>足下何故迟迟未至？</原文>"), "orig tags");
                AssertEq("万望海涵！", SanguoRewriter.CleanOutput("第2轮：本段：正文：扩写：\"万望海涵！\"\n注：以上为改写结果"), "round/section prefixes + trailing meta dropped");
                AssertEq("\"甲\"与\"乙\"各执一词", SanguoRewriter.CleanOutput("\"甲\"与\"乙\"各执一词"), "safe quote stripping keeps inner pairs");
                bool threw = false;
                try { SanguoRewriter.CleanOutput("  **``**  "); } catch (InvalidOperationException) { threw = true; }
                AssertTrue(threw, "empty cleaned output should throw");
            });

            test("SystemPrompt style, corpus bank & accuracy regression guards", delegate
            {
                AssertTrue(SanguoRewriter.SystemPrompt.Contains("七分文言"), "prompt should include 七分文言");
                AssertTrue(SanguoRewriter.SystemPrompt.Contains("戏剧张力"), "prompt should include 戏剧张力");
                AssertTrue(SanguoRewriter.SystemPrompt.Contains("古人云"), "prompt should include 古人云");
                AssertTrue(SanguoRewriter.SystemPrompt.Contains("两刻钟"), "prompt should include 两刻钟");
                AssertTrue(SanguoRewriter.SystemPrompt.Contains("三刻钟"), "prompt should include 三刻钟");

                // Positive few-shot examples must NOT contain non-94 or awkward archaic-noun swaps.
                int exIdx = SanguoRewriter.SystemPrompt.IndexOf("对照示例", StringComparison.Ordinal);
                AssertTrue(exIdx > 0, "prompt should contain 对照示例");
                string exSection = SanguoRewriter.SystemPrompt.Substring(exIdx);
                string[] forbiddenInExamples = new string[] { "围炉沸鼎", "驿卒捎来的物件", "差人送来的饭食", "食肆", "藏书阁", "某家", "兄台", "老兄", "阁下", "劳驾", "抱歉" };
                for (int i = 0; i < forbiddenInExamples.Length; i++)
                {
                    AssertTrue(!exSection.Contains(forbiddenInExamples[i]), "example section must not use " + forbiddenInExamples[i]);
                }

                // Dynamic Style-RAG CorpusBank checks.
                string[] probeInputs = new string[]
                {
                    "你怎么还没来，我都等十分钟了",
                    "电脑蓝屏了，全没了，服了",
                    "别熬夜了，明天还有早八呢",
                    "好，就这么办",
                    "你这想法太绝了"
                };
                for (int i = 0; i < probeInputs.Length; i++)
                {
                    string[] ex = CorpusBank.SelectRewriteExemplars(probeInputs[i]);
                    AssertTrue(ex != null && ex.Length >= 6 && ex.Length <= 8, "exemplar count 6..8 for " + probeInputs[i]);
                    for (int j = 0; j < ex.Length; j++)
                    {
                        AssertTrue(!string.IsNullOrEmpty(ex[j]), "non-empty exemplar line");
                    }
                }
                AssertTrue(!string.IsNullOrEmpty(CorpusBank.SelectExpansionExemplar(2, "原意")), "round 2 excerpt");
                AssertTrue(!string.IsNullOrEmpty(CorpusBank.SelectExpansionExemplar(3, "原意")), "round 3 excerpt");
                AssertTrue(!string.IsNullOrEmpty(CorpusBank.SelectExpansionExemplar(4, "原意")), "round 4 excerpt");

                // CleanOutput strips leaked corpus tags.
                AssertEq("此事我记下了。", SanguoRewriter.CleanOutput("<94版原剧台词语感参考>此事我记下了。</94版原剧台词语感参考>"), "strips corpus ref tags");
            });

            if (!string.IsNullOrEmpty(androidRewriterPath))
            {
                test("SYSTEM_PROMPT & Expansion.SYSTEM verbatim parity with Android v2.9.1", delegate
                {
                    if (!File.Exists(androidRewriterPath))
                    {
                        throw new FileNotFoundException("Android SanguoRewriter.kt not found", androidRewriterPath);
                    }
                    Func<string, string, string> extractKtTriple = delegate(string source, string constName)
                    {
                        Match m = Regex.Match(source, constName + "\\s*=\\s*\"\"\"\\r?\\n(.*?)\\r?\\n\\s*\"\"\"\\.trimIndent\\(\\)", RegexOptions.Singleline);
                        AssertTrue(m.Success, "Could not parse " + constName + " from Kotlin file");
                        string[] ktLines = m.Groups[1].Value.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None);
                        int minIndent = int.MaxValue;
                        for (int i = 0; i < ktLines.Length; i++)
                        {
                            if (ktLines[i].Trim().Length == 0) continue;
                            int sp = 0;
                            while (sp < ktLines[i].Length && ktLines[i][sp] == ' ') sp++;
                            if (sp < minIndent) minIndent = sp;
                        }
                        if (minIndent == int.MaxValue) minIndent = 0;
                        for (int i = 0; i < ktLines.Length; i++)
                        {
                            if (ktLines[i].Length >= minIndent) ktLines[i] = ktLines[i].Substring(minIndent);
                            else ktLines[i] = string.Empty;
                        }
                        return string.Join("\n", ktLines);
                    };

                    string kt = File.ReadAllText(androidRewriterPath, Encoding.UTF8);
                    string expectedSys = extractKtTriple(kt, "SYSTEM_PROMPT");
                    AssertEq(expectedSys, SanguoRewriter.SystemPrompt, "SYSTEM_PROMPT differs from Android v2.9.1");

                    string expansionPath = Path.Combine(Path.GetDirectoryName(androidRewriterPath), "Expansion.kt");
                    string expansionKt = File.ReadAllText(expansionPath, Encoding.UTF8);
                    string expectedExp = extractKtTriple(expansionKt, "SYSTEM");
                    AssertEq(expectedExp, Expansion.SystemPrompt, "Expansion.SYSTEM differs from Android v2.9.1");
                });
            }

            test("Expansion: round-1 long input, 8 rounds, continuity, undo and new input", delegate
            {
                Expansion session = new Expansion();
                IntPtr target = new IntPtr(1);
                int r1LongCalls = 0;
                string longOrig = new string('文', 260);
                var r1Long = session.PrepareAsync(target, longOrig, false, CancellationToken.None, delegate(string sys, string prompt)
                {
                    r1LongCalls++;
                    AssertTrue(sys == null, "Round 1 over 160 chars must still use rewrite system prompt");
                    return Task.FromResult("此乃改写后的长句也。");
                }).GetAwaiter().GetResult();
                AssertEq(1, r1LongCalls, "Round 1 <= 1200 chars uses single rewrite call");
                AssertEq(1, r1Long.After.Round, "Round 1 long input stays Round 1");

                Func<string, string, Task<string>> generate = delegate(string sys, string prompt)
                {
                    if (sys == null) return Task.FromResult("足下何故未至？某在此久候矣。");
                    AssertEq(Expansion.SystemPrompt, sys, "expansion system");
                    AssertTrue(prompt.Contains("<初稿原意>\n你怎么还没来\n</初稿原意>"), "lost original");
                    AssertTrue(prompt.Contains("<待扩写正文>\n"), "missing body tag");
                    int marker = prompt.LastIndexOf("<待扩写正文>\n", StringComparison.Ordinal) + "<待扩写正文>\n".Length;
                    int endMarker = prompt.LastIndexOf("\n</待扩写正文>", StringComparison.Ordinal);
                    string part = prompt.Substring(marker, endMarker - marker);
                    return Task.FromResult(part + "\n\n" + part);
                };
                string draft = "你怎么还没来";
                Expansion.Change change = null;
                for (int i = 1; i <= 8; i++)
                {
                    change = session.PrepareAsync(target, draft.Replace("\n", "\r\n"), false, CancellationToken.None, generate).GetAwaiter().GetResult();
                    AssertTrue(change.After.Round == i, "wrong round");
                    if (i > 1) AssertTrue(change.After.Text.Length >= 1.5 * draft.Length && change.After.Text.Contains("\n"), "elastic growth");
                    session.Accept(change);
                    draft = change.After.Text;
                }
                string collapsed = draft.Replace("\n\n", "\n");
                var undo = session.PrepareAsync(target, collapsed, true, CancellationToken.None, null).GetAwaiter().GetResult();
                AssertEq(change.Before.Text, undo.After.Text, "undo with collapsed newlines");
                session.Accept(undo);
                AssertTrue(session.PrepareAsync(target, "新一句", false, CancellationToken.None, generate).Result.After.Round == 1, "new input");
                AssertTrue(session.PrepareAsync(IntPtr.Zero, "足下何故未至？某在此久候矣。", false, CancellationToken.None, generate).Result.After.Round == 1, "owner");
            });

            test("Expansion: chunk boundaries, empty context omission, cancel, retry, failure", delegate
            {
                string multiPara = new string('甲', 420) + "。\n\n" + new string('乙', 520) + "。";
                List<string> chunks = Expansion.SplitChunks(multiPara, 900);
                AssertEq(2, chunks.Count, "splits cleanly on paragraph boundary");
                AssertTrue(chunks[0].EndsWith("。"), "first chunk ends at paragraph sentence");

                string singlePrompt = Expansion.BuildChunkPrompt(2, true, "原句", "", "", "测试本段", 22, 49);
                AssertTrue(!singlePrompt.Contains("<前文衔接>"), "empty prev context omitted");
                AssertTrue(!singlePrompt.Contains("<下文预告>"), "empty next context omitted");

                Expansion session = new Expansion();
                IntPtr target = IntPtr.Zero;
                // Pre-seed round 1 so expansion path runs.
                var seed = session.PrepareAsync(target, "起头", false, CancellationToken.None, (sys, prompt) =>
                    Task.FromResult(new string('甲', 2100))).GetAwaiter().GetResult();
                session.Accept(seed);
                string input = seed.After.Text;

                int calls = 0;
                bool failed = false;
                try
                {
                    session.PrepareAsync(target, input, false, CancellationToken.None, (sys, prompt) =>
                    {
                        if (++calls == 2) throw new IOException("part two");
                        return Task.FromResult(new string('乙', 1350) + "如此便好。");
                    }).GetAwaiter().GetResult();
                }
                catch (IOException) { failed = true; }
                AssertTrue(failed && calls == 2, "discard partial result");

                failed = false;
                calls = 0;
                try
                {
                    session.PrepareAsync(target, input, false, CancellationToken.None, (sys, prompt) =>
                    {
                        calls++;
                        return Task.FromResult("短");
                    }).GetAwaiter().GetResult();
                }
                catch (InvalidOperationException) { failed = true; }
                AssertTrue(failed && calls == 2, "retry budget");
                AssertTrue(session.PrepareAsync(target, input, false, new CancellationToken(true), null).IsCanceled, "cancel");
            });

            test("Expansion: corrupt tails retry once; late chunk failure keeps undo", delegate
            {
                var session = new Expansion();
                IntPtr target = new IntPtr(17);
                string seed = "此事当如何？";
                string good = "事已至此，岂能坐视？\n\n我且问你：“此事当如何处置？”";
                var first = session.PrepareAsync(target, "怎么办", false, CancellationToken.None,
                    (s, p) => Task.FromResult(seed)).Result;
                session.Accept(first);
                foreach (string tail in new[] { "夤叀", "xYz。", "a9z1。", "##￥。", "？？？？？？？", "\uFFFD。", "\uD83D。", "\u200B", "兮兮兮兮兮。", "来也来也来也来也！",
                    "<下文预告>邻段。</下文预告>", "</待扩写", "<|im_end|>", "\n末段：是。", "是。", "\n是。", "\r\n否。", "是。是。", "有劳了。是。" })
                {
                    int calls = 0;
                    var fixedChange = session.PrepareAsync(target, seed, false, CancellationToken.None,
                        (s, p) => Task.FromResult(++calls == 1 ? good + tail : good)).Result;
                    AssertEq(2, calls, "bad tail accepted: " + tail);
                    AssertEq(good, fixedChange.After.Text, "clean retry");
                }
                foreach (bool last in new[] { true, false })
                {
                    string prompt = Expansion.BuildChunkPrompt(3, last, seed, "", "", seed, 24, 50);
                    AssertTrue(!prompt.Contains("末段："), "boolean flag leaked into prompt");
                }
                foreach (string ending in new[] { "所言甚是。", "正是。", "众人齐声应道：“是。”", "此事究竟可行与否？" })
                {
                    string valid = "说来此事非同小可，尚须细细斟酌。" + ending;
                    int calls = 0;
                    var accepted = session.PrepareAsync(target, seed, false, CancellationToken.None,
                        (s, p) => { calls++; return Task.FromResult(valid); }).Result;
                    AssertEq(1, calls, "legitimate ending retried");
                    AssertEq(valid, accepted.After.Text, "legitimate ending lost");
                }
                string longText = new string('甲', 460) + "。\n\n" + new string('乙', 520) + "。";
                var later = new Expansion.Change {
                    Before = first.After, After = new Expansion.Draft { Owner = target, Text = longText, Root = seed, Round = 7 }
                };
                session.Accept(later);
                int count = 0;
                bool failed = false;
                try
                {
                    session.PrepareAsync(target, longText, false, CancellationToken.None,
                        (s, p) => Task.FromResult(new string('文', 800) + "如此便好" + (++count == 1 ? "。" : "。齉乂")))
                        .GetAwaiter().GetResult();
                }
                catch (InvalidOperationException) { failed = true; }
                AssertTrue(failed && count == 3, "late chunk should abort after retry");
                AssertEq(seed, session.PrepareAsync(target, longText, true, CancellationToken.None, null).Result.After.Text, "undo lost");
            });

            test("Expansion: UTF-16 context cuts and valid multilingual endings", delegate
            {
                string pair = "\uD83D\uDE00";
                string left = new string('甲', 139), right = new string('乙', 139);
                AssertEq(left, Expansion.ExtractLeadingContext(left + pair + right, 140), "split leading emoji");
                AssertEq(right, Expansion.ExtractTrailingContext(left + pair + right, 140), "split trailing emoji");
                string seed = "诸位，CAD可曾绘就？";
                var session = new Expansion();
                session.Accept(new Expansion.Change { After = new Expansion.Draft { Owner = IntPtr.Zero, Text = seed,
                    Root = new string('甲', 299) + pair + "中" + pair + new string('乙', 299), Round = 4 } });
                string clean = "诸位，我且再问一句：你们手中那幅图，可是用CAD？" + pair;
                var result = session.PrepareAsync(IntPtr.Zero, seed, false, CancellationToken.None, (s, p) => {
                    new UTF8Encoding(false, true).GetBytes(p);
                    return Task.FromResult(clean);
                }).GetAwaiter().GetResult();
                AssertEq(clean, result.After.Text, "valid ending lost");
            });

            test("Local HTTP loopback end-to-end rewrite + HTTP error parsing", delegate
            {
                System.Net.Sockets.TcpListener listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                string prefix = "http://127.0.0.1:" + port + "/";

                string capturedAuth = string.Empty;
                string capturedBody = string.Empty;
                int nextStatus = 200;
                string nextReason = "OK";
                string nextResp = "{\"choices\":[{\"message\":{\"content\":\"改写：“贤弟！今宵戌时，可愿随某围炉沸鼎，痛饮一番？”\"}}]}";

                CancellationTokenSource serverCts = new CancellationTokenSource();
                Task serverTask = Task.Run(async delegate
                {
                    while (!serverCts.IsCancellationRequested)
                    {
                        System.Net.Sockets.TcpClient client;
                        try
                        {
                            client = await listener.AcceptTcpClientAsync();
                        }
                        catch
                        {
                            break;
                        }
                        using (client)
                        using (System.Net.Sockets.NetworkStream ns = client.GetStream())
                        {
                            MemoryStream headerBuf = new MemoryStream();
                            byte[] one = new byte[1];
                            int matched = 0;
                            while (await ns.ReadAsync(one, 0, 1) == 1)
                            {
                                headerBuf.WriteByte(one[0]);
                                byte b = one[0];
                                if ((matched == 0 || matched == 2) && b == '\r') matched++;
                                else if ((matched == 1 || matched == 3) && b == '\n') matched++;
                                else matched = (b == '\r') ? 1 : 0;
                                if (matched == 4) break;
                            }
                            string headersText = Encoding.ASCII.GetString(headerBuf.ToArray());
                            int contentLength = 0;
                            capturedAuth = string.Empty;
                            string[] headerLines = headersText.Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                            for (int i = 1; i < headerLines.Length; i++)
                            {
                                string line = headerLines[i];
                                int colon = line.IndexOf(':');
                                if (colon <= 0) continue;
                                string hname = line.Substring(0, colon).Trim();
                                string hval = line.Substring(colon + 1).Trim();
                                if (string.Equals(hname, "Authorization", StringComparison.OrdinalIgnoreCase))
                                {
                                    capturedAuth = hval;
                                }
                                else if (string.Equals(hname, "Content-Length", StringComparison.OrdinalIgnoreCase))
                                {
                                    int.TryParse(hval, out contentLength);
                                }
                            }
                            byte[] reqBytes = new byte[contentLength];
                            int totalRead = 0;
                            while (totalRead < contentLength)
                            {
                                int n = await ns.ReadAsync(reqBytes, totalRead, contentLength - totalRead);
                                if (n <= 0) break;
                                totalRead += n;
                            }
                            capturedBody = Encoding.UTF8.GetString(reqBytes, 0, totalRead);

                            byte[] outBytes = Encoding.UTF8.GetBytes(nextResp);
                            string respHeader = string.Format(
                                "HTTP/1.1 {0} {1}\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {2}\r\nConnection: close\r\n\r\n",
                                nextStatus, nextReason, outBytes.Length);
                            byte[] respHeaderBytes = Encoding.ASCII.GetBytes(respHeader);
                            await ns.WriteAsync(respHeaderBytes, 0, respHeaderBytes.Length);
                            await ns.WriteAsync(outBytes, 0, outBytes.Length);
                            await ns.FlushAsync();
                        }
                    }
                });

                try
                {
                    AppConfig cfg = new AppConfig();
                    cfg.ApiUrl = prefix + "chat/completions";
                    cfg.ApiKey = "mock-unit-test-key";
                    cfg.Model = "mock-model";

                    string okResult = SanguoRewriter.RewriteAsync(cfg, "哥们，晚上7点一起吃火锅吗", CancellationToken.None).GetAwaiter().GetResult();
                    AssertEq("贤弟！今宵戌时，可愿随某围炉沸鼎，痛饮一番？", okResult, "rewritten output");
                    AssertEq("Bearer mock-unit-test-key", capturedAuth, "auth header");
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, object> reqJson = ser.Deserialize<Dictionary<string, object>>(capturedBody);
                    AssertEq("mock-model", reqJson["model"].ToString(), "model field");
                    AssertTrue(!reqJson.ContainsKey("thinking"), "non-deepseek host should not send thinking param");
                    System.Collections.ArrayList msgs = reqJson["messages"] as System.Collections.ArrayList;
                    Dictionary<string, object> userMsg = msgs != null && msgs.Count >= 2 ? msgs[1] as Dictionary<string, object> : null;
                    string userContent = userMsg != null && userMsg.ContainsKey("content") ? userMsg["content"].ToString() : string.Empty;
                    AssertTrue(userContent.Contains("<原文>\n哥们，晚上7点一起吃火锅吗\n</原文>"), "user prompt wrapping");

                    var session = new Expansion();
                    var first = session.PrepareAsync(cfg, IntPtr.Zero, "赴宴否", false, CancellationToken.None).GetAwaiter().GetResult();
                    session.Accept(first);
                    nextResp = "{\"choices\":[{\"finish_reason\":\"stop\",\"message\":{\"content\":\"贤弟！今宵戌时，可愿随某围炉共涮？\\n炉火正旺，能与贤弟同席畅叙，岂不快哉！\"}}]}";
                    var second = session.PrepareAsync(cfg, IntPtr.Zero, first.After.Text, false, CancellationToken.None).GetAwaiter().GetResult();
                    Dictionary<string, object> reqJson2 = ser.Deserialize<Dictionary<string, object>>(capturedBody);
                    System.Collections.ArrayList msgs2 = reqJson2["messages"] as System.Collections.ArrayList;
                    Dictionary<string, object> userMsg2 = msgs2 != null && msgs2.Count >= 2 ? msgs2[1] as Dictionary<string, object> : null;
                    string userContent2 = userMsg2 != null && userMsg2.ContainsKey("content") ? userMsg2["content"].ToString() : string.Empty;
                    AssertTrue(second.After.Text.Contains("\n炉火") && userContent2.Contains("<初稿原意>\n赴宴否\n</初稿原意>"), "article paragraphs");
                    nextResp = nextResp.Replace("\"stop\"", "\"length\"");
                    bool truncated = false;
                    try { session.PrepareAsync(cfg, IntPtr.Zero, first.After.Text, false, CancellationToken.None).GetAwaiter().GetResult(); }
                    catch (InvalidOperationException ex) { truncated = ex.Message.Contains("截断"); }
                    AssertTrue(truncated, "truncated output accepted");

                    nextStatus = 401;
                    nextReason = "Unauthorized";
                    nextResp = "{\"error\":{\"message\":\"Invalid API key\"}}";
                    string err401 = string.Empty;
                    try { SanguoRewriter.RewriteAsync(cfg, "测试", CancellationToken.None).GetAwaiter().GetResult(); }
                    catch (Exception ex) { err401 = ex.Message; }
                    AssertEq("HTTP 401：Invalid API key", err401, "401 error parsing");

                    nextStatus = 500;
                    nextReason = "Internal Server Error";
                    nextResp = "upstream   gateway   exploded";
                    string err500 = string.Empty;
                    try { SanguoRewriter.RewriteAsync(cfg, "测试", CancellationToken.None).GetAwaiter().GetResult(); }
                    catch (Exception ex) { err500 = ex.Message; }
                    AssertEq("HTTP 500：upstream gateway exploded", err500, "500 plain text parsing");
                }
                finally
                {
                    serverCts.Cancel();
                    listener.Stop();
                    try { serverTask.Wait(300); } catch { }
                    serverCts.Dispose();
                }
            });

            test("NativeMethods.INPUT union size check", delegate
            {
                int sz = Marshal.SizeOf(typeof(NativeMethods.INPUT));
                int expected = IntPtr.Size == 8 ? 40 : 28;
                AssertEq(expected, sz, "INPUT struct size must match Win32 ABI");
            });

            test("TextReplacer.CreateKeyInput hardware scan codes", delegate
            {
                ushort[] keys = new ushort[] { NativeMethods.VK_LCONTROL, NativeMethods.VK_A, NativeMethods.VK_C, NativeMethods.VK_V };
                for (int i = 0; i < keys.Length; i++)
                {
                    NativeMethods.INPUT inp = TextReplacer.CreateKeyInput(keys[i], false);
                    AssertTrue(inp.U.ki.wScan != 0, "Expected non-zero wScan for vk=0x" + keys[i].ToString("X"));
                    AssertEq(keys[i], inp.U.ki.wVk, "wVk mismatch");
                }
            });

            test("EditorTracker WeChat 4.x fallback anchor", delegate
            {
                Rectangle wxWin = new Rectangle(1367, 323, 1051, 947);
                Rectangle anchor = EditorTracker.ComputeWeChatFallbackAnchor(wxWin);
                AssertTrue(!anchor.IsEmpty, "anchor should not be empty for main WeChat window");
                AssertTrue(anchor.Left > wxWin.Left + wxWin.Width / 2, "anchor should sit in right chat panel");
                AssertTrue(anchor.Top > wxWin.Top + wxWin.Height / 2, "anchor should sit near bottom input box");
                AssertTrue(anchor.Right <= wxWin.Right && anchor.Bottom <= wxWin.Bottom, "anchor must stay inside window");
                Rectangle smallDlg = new Rectangle(100, 100, 300, 260);
                AssertTrue(EditorTracker.ComputeWeChatFallbackAnchor(smallDlg).IsEmpty, "small dialog should return empty anchor");
            });

            test("EditorTracker GetCaretScreenRect origin & Qt5 thin caret filtering", delegate
            {
                NativeMethods.GUITHREADINFO bogusZero = new NativeMethods.GUITHREADINFO();
                bogusZero.hwndCaret = new IntPtr(1);
                bogusZero.rcCaret = new NativeMethods.RECT();
                AssertTrue(EditorTracker.GetCaretScreenRect(true, bogusZero).IsEmpty, "zero caret must be rejected");

                NativeMethods.GUITHREADINFO bogusTiny = new NativeMethods.GUITHREADINFO();
                bogusTiny.hwndCaret = new IntPtr(1);
                bogusTiny.rcCaret = new NativeMethods.RECT();
                bogusTiny.rcCaret.Left = 0;
                bogusTiny.rcCaret.Top = 0;
                bogusTiny.rcCaret.Right = 2;
                bogusTiny.rcCaret.Bottom = 2;
                AssertTrue(EditorTracker.GetCaretScreenRect(true, bogusTiny).IsEmpty, "origin (0,0,2,2) caret must be rejected");

                // Real Qt5 / WeChat 4.x thin caret (Height=2px) relative to an actual window.
                using (Form dummy = new Form())
                {
                    dummy.StartPosition = FormStartPosition.Manual;
                    dummy.Location = new Point(200, 200);
                    dummy.Size = new Size(400, 400);
                    IntPtr h = dummy.Handle;
                    NativeMethods.GUITHREADINFO qtCaret = new NativeMethods.GUITHREADINFO();
                    qtCaret.hwndCaret = h;
                    qtCaret.rcCaret = new NativeMethods.RECT();
                    qtCaret.rcCaret.Left = 364;
                    qtCaret.rcCaret.Top = 793;
                    qtCaret.rcCaret.Right = 366;
                    qtCaret.rcCaret.Bottom = 795;
                    Rectangle res = EditorTracker.GetCaretScreenRect(true, qtCaret);
                    AssertTrue(!res.IsEmpty, "WeChat 4.x thin caret must be accepted");
                    AssertTrue(res.Height >= 12, "normalized caret height should be >= 12");
                }
            });

            test("EditorTracker IsValidScreenRect filters minimized/off-screen rects", delegate
            {
                AssertTrue(!EditorTracker.IsValidScreenRect(Rectangle.Empty), "empty rect rejected");
                AssertTrue(!EditorTracker.IsValidScreenRect(new Rectangle(-32000, -32000, 160, 28)), "minimized rect rejected");
                AssertTrue(!EditorTracker.IsValidScreenRect(new Rectangle(100, 100, 0, 20)), "zero-width rect rejected");
                AssertTrue(EditorTracker.IsValidScreenRect(new Rectangle(406, 819, 836, 149)), "QQNT ProseMirror rect accepted");
            });

            test("EditorTracker ComputeChatFallbackAnchor handles QQNT & WeChat", delegate
            {
                Rectangle qqWin = new Rectangle(0, 0, 1247, 1047);
                Rectangle qqAnchor = EditorTracker.ComputeChatFallbackAnchor(qqWin);
                AssertTrue(!qqAnchor.IsEmpty, "QQNT fallback non-empty");
                AssertTrue(qqAnchor.Left > 600 && qqAnchor.Top > 700, "QQNT anchor inside bottom-right input region");

                Rectangle wxWin = new Rectangle(1367, 323, 1051, 947);
                Rectangle wxAnchor = EditorTracker.ComputeChatFallbackAnchor(wxWin);
                AssertTrue(!wxAnchor.IsEmpty && wxAnchor.Left > wxWin.Left + 500, "WeChat fallback valid");

                AssertTrue(EditorTracker.ComputeChatFallbackAnchor(new Rectangle(-32000, -32000, 160, 28)).IsEmpty, "minimized chat window empty");
                AssertTrue(EditorTracker.ComputeChatFallbackAnchor(new Rectangle(0, 0, 400, 300)).IsEmpty, "small dialog empty");
            });

            test("EditorTracker IsTextPatternEditable null-safety", delegate
            {
                AssertTrue(!EditorTracker.IsTextPatternEditable(null), "null TextPattern returns false");
                AssertTrue(EditorTracker.GetTextPatternCaretRect(null).IsEmpty, "null TextPattern caret empty");
            });

            test("FloatingButtonForm non-activating styles & WM_MOUSEACTIVATE", delegate
            {
                using (FloatingButtonForm btn = new FloatingButtonForm())
                {
                    System.Reflection.PropertyInfo pi = typeof(FloatingButtonForm).GetProperty("CreateParams", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    CreateParams cp = (CreateParams)pi.GetValue(btn, null);
                    int exStyle = cp.ExStyle;
                    AssertTrue((exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0, "WS_EX_NOACTIVATE missing");
                    AssertTrue((exStyle & NativeMethods.WS_EX_TOPMOST) != 0, "WS_EX_TOPMOST missing");
                    AssertTrue((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0, "WS_EX_TOOLWINDOW missing");

                    System.Reflection.MethodInfo mi = typeof(FloatingButtonForm).GetMethod("WndProc", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    Message m = Message.Create(IntPtr.Zero, NativeMethods.WM_MOUSEACTIVATE, IntPtr.Zero, IntPtr.Zero);
                    object[] argsArr = new object[] { m };
                    mi.Invoke(btn, argsArr);
                    Message resMsg = (Message)argsArr[0];
                    AssertEq(NativeMethods.MA_NOACTIVATE, resMsg.Result.ToInt32(), "WM_MOUSEACTIVATE must return MA_NOACTIVATE");
                }
            });

            test("SettingsForm headless construction", delegate
            {
                AppConfig cfg = new AppConfig();
                using (SettingsForm form = new SettingsForm(cfg, null, null))
                {
                    AssertTrue(form.DraftTextBox != null, "draft textbox missing");
                    AssertTrue(form.Text.Contains("v" + AppConfig.AppVersion), "version in title");
                }
            });

            report.AppendLine(string.Format("Summary: {0} passed, {1} failed", passed, failures.Count));
            try
            {
                using (Stream stdout = Console.OpenStandardOutput())
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(report.ToString());
                    stdout.Write(bytes, 0, bytes.Length);
                    stdout.Flush();
                }
            }
            catch
            {
                Console.Write(report.ToString());
            }
            return failures.Count == 0 ? 0 : 1;
        }

        private static int RunProbeSamples()
        {
            DiagLog.Enabled = false;
            StringBuilder sb = new StringBuilder();
            int failures = 0;
            AppConfig cfg = AppConfig.Load();
            if (string.IsNullOrEmpty(cfg.ApiKey))
            {
                WriteUtf8Stdout("PROBE ERROR: API Key is empty in config.\n");
                return 2;
            }

            string[] samples = new string[]
            {
                "帮我下楼拿个快递，顺便带份外卖",
                "别熬夜了，明天还有早八呢",
                "第一件事，明天记得带伞。\n第二件事，下午两点咱们图书馆见。",
                "刚才食堂排队排了四十分钟，差点没吃上",
                "老板临时改需求了，今晚怕是要加班到十点半",
                "你发我的链接打不开，是不是权限没开啊",
                "周末要不要去爬山？听说天气不错",
                "电脑蓝屏了，我没保存的东西全没了，服了",
                "行吧，这次就听你的，不过下次可不许这样了",
                "你这想法太绝了，我怎么就没想到呢"
            };

            sb.AppendLine("=== Single-Round Rewrites (" + samples.Length + " samples) ===");
            for (int i = 0; i < samples.Length; i++)
            {
                string input = samples[i];
                System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    string outText = SanguoRewriter.RewriteAsync(cfg, input, CancellationToken.None).GetAwaiter().GetResult();
                    sw.Stop();
                    sb.AppendLine(string.Format("[{0}] ({1}ms, {2} -> {3} chars)", i + 1, sw.ElapsedMilliseconds, input.Length, outText.Length));
                    sb.AppendLine("  IN : " + input.Replace("\n", "\\n"));
                    sb.AppendLine("  OUT: " + outText.Replace("\n", "\\n"));
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    failures++;
                    sb.AppendLine(string.Format("[{0}] ERROR ({1}ms): {2}", i + 1, sw.ElapsedMilliseconds, ex.Message));
                }
            }

            sb.AppendLine();
            sb.AppendLine("=== 3-Round Progressive Expansion ===");
            Expansion session = new Expansion();
            string cur = "你怎么还没来，我都等十分钟了";
            IntPtr dummyOwner = new IntPtr(999);
            sb.AppendLine("ROOT (" + cur.Length + " chars): " + cur);
            for (int round = 1; round <= 3; round++)
            {
                System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    Expansion.Change change = session.PrepareAsync(cfg, dummyOwner, cur, false, CancellationToken.None).GetAwaiter().GetResult();
                    sw.Stop();
                    session.Accept(change);
                    cur = change.After.Text;
                    sb.AppendLine(string.Format("[Round {0}] ({1}ms, {2} -> {3} chars)", change.After.Round, sw.ElapsedMilliseconds, change.Before.Text.Length, cur.Length));
                    sb.AppendLine(cur);
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    failures++;
                    sb.AppendLine(string.Format("[Round {0}] ERROR ({1}ms): {2}", round, sw.ElapsedMilliseconds, ex.Message));
                    break;
                }
            }

            sb.AppendLine();
            sb.AppendLine(string.Format("Probe summary: {0} errors", failures));
            WriteUtf8Stdout(sb.ToString());
            return failures == 0 ? 0 : 1;
        }

        private static void WriteUtf8Stdout(string text)
        {
            try
            {
                using (Stream stdout = Console.OpenStandardOutput())
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(text);
                    stdout.Write(bytes, 0, bytes.Length);
                    stdout.Flush();
                }
            }
            catch
            {
                Console.Write(text);
            }
        }

        private static void AssertEq<T>(T expected, T actual, string label)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new Exception(label + " (expected: <" + expected + ">, actual: <" + actual + ">)");
            }
        }

        private static void AssertTrue(bool cond, string label)
        {
            if (!cond) throw new Exception(label);
        }
    }

    internal sealed class MessageHostWindow : NativeWindow, IDisposable
    {
        private readonly uint _wakeMsg;
        public event EventHandler HotkeyPressed;
        public event EventHandler WakeRequested;

        public MessageHostWindow(uint wakeMsg)
        {
            _wakeMsg = wakeMsg;
            CreateParams cp = new CreateParams();
            CreateHandle(cp);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY)
            {
                EventHandler hdl = HotkeyPressed;
                if (hdl != null) hdl(this, EventArgs.Empty);
                return;
            }
            if (_wakeMsg != 0 && (uint)m.Msg == _wakeMsg)
            {
                EventHandler hdl = WakeRequested;
                if (hdl != null) hdl(this, EventArgs.Empty);
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            DestroyHandle();
        }
    }

    internal sealed class SanguoAppContext : ApplicationContext
    {
        private const int HotkeyId = 1001;

        private readonly AppConfig _config;
        private readonly Icon _appIcon;
        private readonly Control _uiInvoker;
        private readonly MessageHostWindow _msgWindow;
        private readonly NotifyIcon _tray;
        private readonly ToolStripMenuItem _floatToggleItem;
        private readonly FloatingButtonForm _floatingBtn;
        private readonly ToastForm _toast;
        private readonly EditorTracker _tracker;
        private readonly SettingsForm _settingsForm;

        private TrackedTarget _currentTarget;
        private CancellationTokenSource _activeCts;
        private bool _hotkeyRegistered;
        private bool _disposed;

        public SanguoAppContext(uint wakeMsg, bool forceShow)
        {
            _config = AppConfig.Load();
            if (_config.AutoStart)
            {
                AppConfig.ApplyAutoStart(true);
            }
            _appIcon = LoadAppIcon();

            // Dedicated hidden STA control created on the main UI thread so BeginInvoke always works.
            _uiInvoker = new Control();
            _uiInvoker.CreateControl();
            GC.KeepAlive(_uiInvoker.Handle);

            _msgWindow = new MessageHostWindow(wakeMsg);
            _msgWindow.HotkeyPressed += delegate { TriggerRewriteOrCancel("hotkey"); };
            _msgWindow.WakeRequested += delegate { ShowSettingsWindow(); };

            _floatingBtn = new FloatingButtonForm();
            GC.KeepAlive(_floatingBtn.Handle);
            _floatingBtn.SetAnchorModeLabel(string.Equals(_config.AnchorMode, "Pinned", StringComparison.OrdinalIgnoreCase));
            _floatingBtn.RewriteOrCancelRequested += delegate { TriggerRewriteOrCancel("float"); };
            _floatingBtn.UndoRequested += delegate { TriggerRewriteOrCancel("undo"); };
            _floatingBtn.OpenSettingsRequested += delegate { ShowSettingsWindow(); };
            _floatingBtn.ToggleAnchorModeRequested += delegate { ToggleAnchorMode(); };
            _floatingBtn.HideFloatingRequested += delegate
            {
                _config.ShowFloatingButton = false;
                _config.Save();
                SyncRuntimeState();
                ShowToast("已隐藏悬浮钮（可从托盘或热键继续使用）");
            };
            _floatingBtn.ExitRequested += delegate { ExitApp(); };
            _floatingBtn.PositionDragged += OnFloatingPositionDragged;

            _toast = new ToastForm();
            GC.KeepAlive(_toast.Handle);

            _settingsForm = new SettingsForm(_config, _appIcon, delegate
            {
                SyncRuntimeState();
            });

            _floatToggleItem = new ToolStripMenuItem("显示悬浮钮");
            _floatToggleItem.Click += delegate
            {
                _config.ShowFloatingButton = !_config.ShowFloatingButton;
                _config.Save();
                SyncRuntimeState();
            };

            ContextMenuStrip trayMenu = new ContextMenuStrip();
            ToolStripMenuItem openItem = new ToolStripMenuItem("打开配置与测试");
            openItem.Font = new Font(openItem.Font, FontStyle.Bold);
            openItem.Click += delegate { ShowSettingsWindow(); };

            ToolStripMenuItem triggerItem = new ToolStripMenuItem("立即改写当前输入框");
            triggerItem.Click += delegate { TriggerRewriteOrCancel("tray"); };

            ToolStripMenuItem modeItem = new ToolStripMenuItem("切换跟随 / 固定位置");
            modeItem.Click += delegate { ToggleAnchorMode(); };

            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出");
            exitItem.Click += delegate { ExitApp(); };

            trayMenu.Items.Add(openItem);
            trayMenu.Items.Add(triggerItem);
            trayMenu.Items.Add(_floatToggleItem);
            trayMenu.Items.Add(modeItem);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(exitItem);

            _tray = new NotifyIcon();
            _tray.Icon = _appIcon ?? SystemIcons.Application;
            _tray.Text = "三国台词插件 v" + AppConfig.AppVersion;
            _tray.ContextMenuStrip = trayMenu;
            _tray.Visible = true;
            _tray.DoubleClick += delegate { ShowSettingsWindow(); };

            _tracker = new EditorTracker();
            _tracker.TargetChanged += OnTargetChanged;

            SyncRuntimeState();
            _tracker.Start();
            DiagLog.Write("app start v" + AppConfig.AppVersion + " hotkeyReg=" + (_hotkeyRegistered ? "1" : "0") + " float=" + (_config.ShowFloatingButton ? "1" : "0"));

            if (forceShow || string.IsNullOrEmpty(_config.ApiKey))
            {
                ShowSettingsWindow();
            }
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                return null;
            }
        }

        private void UpdateOwnHandles()
        {
            IntPtr floatH = _floatingBtn.IsHandleCreated ? _floatingBtn.Handle : IntPtr.Zero;
            IntPtr toastH = _toast.IsHandleCreated ? _toast.Handle : IntPtr.Zero;
            IntPtr settingsH = _settingsForm.IsHandleCreated ? _settingsForm.Handle : IntPtr.Zero;
            IntPtr draftH = (_settingsForm.DraftTextBox != null && _settingsForm.DraftTextBox.IsHandleCreated)
                ? _settingsForm.DraftTextBox.Handle
                : IntPtr.Zero;
            _tracker.SetOwnHandles(floatH, toastH, settingsH, draftH);
        }

        private void SyncRuntimeState()
        {
            _floatToggleItem.Checked = _config.ShowFloatingButton;
            bool isPinned = string.Equals(_config.AnchorMode, "Pinned", StringComparison.OrdinalIgnoreCase);
            _floatingBtn.SetAnchorModeLabel(isPinned);
            _tracker.Enabled = _config.ShowFloatingButton;

            if (!_config.ShowFloatingButton)
            {
                _floatingBtn.HideQuietly();
            }
            else if (isPinned && _config.PinnedX >= 0 && _config.PinnedY >= 0)
            {
                _floatingBtn.ShowAtClamped(_config.PinnedX, _config.PinnedY, Rectangle.Empty);
            }

            RegisterOrUnregisterHotkey();
            UpdateOwnHandles();
        }

        private void RegisterOrUnregisterHotkey()
        {
            if (_hotkeyRegistered)
            {
                NativeMethods.UnregisterHotKey(_msgWindow.Handle, HotkeyId);
                _hotkeyRegistered = false;
            }
            if (_config.HotkeyEnabled && _config.HotkeyKey > 0)
            {
                int mods = _config.HotkeyModifiers | NativeMethods.MOD_NOREPEAT;
                bool ok = NativeMethods.RegisterHotKey(_msgWindow.Handle, HotkeyId, mods, (uint)_config.HotkeyKey);
                _hotkeyRegistered = ok;
                if (!ok)
                {
                    ShowToast("热键 " + AppConfig.FormatHotkey(_config.HotkeyModifiers, _config.HotkeyKey) + " 已被占用，请在设置中更换");
                }
            }
        }

        private void ToggleAnchorMode()
        {
            bool nowPinned = !string.Equals(_config.AnchorMode, "Pinned", StringComparison.OrdinalIgnoreCase);
            _config.AnchorMode = nowPinned ? "Pinned" : "FollowInput";
            if (nowPinned && _floatingBtn.Visible)
            {
                _config.PinnedX = _floatingBtn.Left;
                _config.PinnedY = _floatingBtn.Top;
            }
            _config.Save();
            SyncRuntimeState();
            ShowToast(nowPinned ? "已切换为固定位置" : "已切换为智能跟随输入框");
        }

        private void OnFloatingPositionDragged(int xOrDx, int yOrDy, bool relativeToAnchor)
        {
            if (string.Equals(_config.AnchorMode, "Pinned", StringComparison.OrdinalIgnoreCase))
            {
                _config.PinnedX = _floatingBtn.Left;
                _config.PinnedY = _floatingBtn.Top;
            }
            else if (relativeToAnchor)
            {
                _config.FollowOffsetX = xOrDx;
                _config.FollowOffsetY = yOrDy;
            }
            _config.Save();
        }

        private void OnTargetChanged(TrackedTarget target)
        {
            if (_disposed || _settingsForm.IsDisposed) return;
            try
            {
                _msgWindowHandleInvoke(delegate
                {
                    if (_disposed) return;
                    _currentTarget = target;
                    UpdateOwnHandles();

                    if (!_config.ShowFloatingButton)
                    {
                        _floatingBtn.HideQuietly();
                        return;
                    }

                    bool isPinned = string.Equals(_config.AnchorMode, "Pinned", StringComparison.OrdinalIgnoreCase);
                    if (isPinned)
                    {
                        Rectangle work = Screen.PrimaryScreen.WorkingArea;
                        int px = _config.PinnedX >= 0 ? _config.PinnedX : (work.Right - _floatingBtn.Width - 28);
                        int py = _config.PinnedY >= 0 ? _config.PinnedY : (work.Bottom - _floatingBtn.Height - 96);
                        _floatingBtn.ShowAtClamped(px, py, Rectangle.Empty);
                        return;
                    }

                    if (target != null && target.Visible && !target.AnchorRect.IsEmpty)
                    {
                        int x = target.AnchorRect.Left + _config.FollowOffsetX;
                        int y = target.AnchorRect.Top + _config.FollowOffsetY;
                        _floatingBtn.ShowAtClamped(x, y, target.AnchorRect);
                    }
                    else if (!_floatingBtn.IsBusy)
                    {
                        _floatingBtn.HideQuietly();
                    }
                });
            }
            catch
            {
            }
        }

        private void _msgWindowHandleInvoke(Action action)
        {
            if (_disposed) return;
            if (_uiInvoker != null && !_uiInvoker.IsDisposed && _uiInvoker.IsHandleCreated)
            {
                if (_uiInvoker.InvokeRequired)
                {
                    _uiInvoker.BeginInvoke(action);
                }
                else
                {
                    action();
                }
                return;
            }
            if (_settingsForm != null && !_settingsForm.IsDisposed && _settingsForm.IsHandleCreated && _settingsForm.InvokeRequired)
            {
                _settingsForm.BeginInvoke(action);
            }
            else if (_floatingBtn != null && !_floatingBtn.IsDisposed && _floatingBtn.IsHandleCreated && _floatingBtn.InvokeRequired)
            {
                _floatingBtn.BeginInvoke(action);
            }
        }

        private void ShowSettingsWindow()
        {
            if (_settingsForm.IsDisposed) return;
            _settingsForm.LoadConfigIntoUi();
            if (!_settingsForm.Visible)
            {
                _settingsForm.Show();
            }
            if (_settingsForm.WindowState == FormWindowState.Minimized)
            {
                _settingsForm.WindowState = FormWindowState.Normal;
            }
            _settingsForm.Activate();
            UpdateOwnHandles();
        }

        private void ShowToast(string message)
        {
            Action showAction = delegate
            {
                if (_disposed) return;
                Point pt = _floatingBtn.Visible
                    ? new Point(_floatingBtn.Left, _floatingBtn.Top)
                    : new Point(0, 0);
                _toast.ShowMessage(message, pt);
            };
            _msgWindowHandleInvoke(showAction);
        }

        private async void TriggerRewriteOrCancel(string source)
        {
            if (_activeCts != null)
            {
                _activeCts.Cancel();
                ShowToast("已取消本次改写");
                return;
            }

            if (string.IsNullOrEmpty(_config.ApiKey))
            {
                ShowToast("请先填写并保存 API Key");
                ShowSettingsWindow();
                return;
            }

            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg == IntPtr.Zero)
            {
                DiagLog.Write("trigger src=" + source + " abort=no-fg");
                return;
            }

            string fgCls = NativeMethods.GetWindowClassName(fg);
            DiagLog.Write("trigger src=" + source + " fgCls=" + fgCls);

            // Fast path: inside our own SettingsForm draft box.
            if (_settingsForm.Visible && _settingsForm.IsHandleCreated && fg == _settingsForm.Handle
                && _settingsForm.DraftTextBox.Focused)
            {
                await RewriteOwnDraftBoxAsync(source == "undo");
                return;
            }

            if (_currentTarget != null && _currentTarget.IsOwnDraftBox && _settingsForm.DraftTextBox.Focused)
            {
                await RewriteOwnDraftBoxAsync(source == "undo");
                return;
            }

            _activeCts = new CancellationTokenSource();
            _tracker.Paused = true;
            _floatingBtn.IsBusy = true;

            try
            {
                if (string.Equals(source, "float", StringComparison.Ordinal))
                {
                    await Task.Delay(30);
                }
                await TextReplacer.ExecuteUniversalReplaceAsync(
                    fg,
                    _config,
                    _uiInvoker,
                    _activeCts.Token,
                    delegate(string msg) { ShowToast(msg); }, source == "undo");
            }
            catch (OperationCanceledException)
            {
                ShowToast("已取消本次改写");
            }
            catch (Exception ex)
            {
                ShowToast("改写失败：" + ex.Message);
            }
            finally
            {
                if (_activeCts != null)
                {
                    _activeCts.Dispose();
                    _activeCts = null;
                }
                _floatingBtn.IsBusy = false;
                _tracker.Paused = false;
            }
        }

        private readonly Expansion _draftSession = new Expansion();

        private async Task RewriteOwnDraftBoxAsync(bool undo)
        {
            TextBox tb = _settingsForm.DraftTextBox;
            bool hasSel = tb.SelectionLength > 0;
            string draft = hasSel ? tb.SelectedText : tb.Text;
            string trimmed = (draft ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                ShowToast("当前输入框为空");
                return;
            }

            _activeCts = new CancellationTokenSource();
            _tracker.Paused = true;
            _floatingBtn.IsBusy = true;
            try
            {
                string snapshot = tb.Text;
                int from = tb.SelectionStart, count = tb.SelectionLength;
                Expansion.Change change = await _draftSession.PrepareAsync(_config, tb.Handle, trimmed, undo, _activeCts.Token);
                _activeCts.Token.ThrowIfCancellationRequested();
                if (tb.Text != snapshot || (hasSel && (from != tb.SelectionStart || count != tb.SelectionLength)))
                {
                    ShowToast("原稿或选区已变，未替换");
                    return;
                }
                string rewritten = change.After.Text.Replace("\n", "\r\n");
                if (hasSel)
                {
                    tb.SelectedText = rewritten;
                }
                else
                {
                    tb.Text = rewritten;
                    tb.SelectionStart = tb.Text.Length;
                }
                _draftSession.Accept(change);
                ShowToast(undo ? "已回退上一版" : "第" + change.After.Round + "轮 · " + rewritten.Length + "字");
            }
            catch (OperationCanceledException)
            {
                ShowToast("已取消本次改写");
            }
            catch (Exception ex)
            {
                ShowToast("改写失败：" + ex.Message);
            }
            finally
            {
                if (_activeCts != null)
                {
                    _activeCts.Dispose();
                    _activeCts = null;
                }
                _floatingBtn.IsBusy = false;
                _tracker.Paused = false;
            }
        }

        private void ExitApp()
        {
            _disposed = true;
            if (_activeCts != null)
            {
                _activeCts.Cancel();
                _activeCts.Dispose();
                _activeCts = null;
            }
            if (_hotkeyRegistered)
            {
                NativeMethods.UnregisterHotKey(_msgWindow.Handle, HotkeyId);
                _hotkeyRegistered = false;
            }
            _tracker.Stop();
            _tracker.Dispose();
            _tray.Visible = false;
            _tray.Dispose();
            _floatingBtn.Dispose();
            _toast.Dispose();
            _settingsForm.AllowClose = true;
            _settingsForm.Close();
            _settingsForm.Dispose();
            _msgWindow.Dispose();
            _uiInvoker.Dispose();
            ExitThread();
        }
    }
}
