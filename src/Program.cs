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
            string floatingPreviewPath = null;
            float floatingPreviewScale = 2f;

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
                else if (string.Equals(a, "--render-floating", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    floatingPreviewPath = args[++i];
                    float sc;
                    if (i + 1 < args.Length && float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out sc) && sc >= 1f && sc <= 4f)
                    {
                        floatingPreviewScale = sc;
                        i++;
                    }
                }
            }

            if (floatingPreviewPath != null)
            {
                using (Bitmap sheet = FloatingButtonForm.RenderPreviewSheet(floatingPreviewScale))
                {
                    sheet.Save(floatingPreviewPath, System.Drawing.Imaging.ImageFormat.Png);
                }
                return 0;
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
                    c.BarX = 0.25;
                    c.SaveTo(cfgFile);

                    AppConfig loaded = AppConfig.LoadFrom(cfgFile);
                    AssertEq("deepseek-flash", loaded.Model, "normalized model");
                    AssertEq("mock-placeholder-key", loaded.ApiKey, "key roundtrip");
                    AssertEq("Pinned", loaded.AnchorMode, "anchor mode");
                    AssertEq(320, loaded.PinnedX, "pinned x");
                    AssertEq(0.25, loaded.BarX, "barX roundtrip");
                    AssertEq("Alt + Shift + S", AppConfig.FormatHotkey(loaded.HotkeyModifiers, loaded.HotkeyKey), "hotkey format");

                    // Legacy JSON without BarX keeps default 0.85
                    string legacyFile = Path.Combine(tmpDir, "legacy.json");
                    File.WriteAllText(legacyFile, "{\"ApiUrl\":\"https://api.deepseek.com/chat/completions\",\"ApiKey\":\"mock\"}", Encoding.UTF8);
                    AppConfig legacy = AppConfig.LoadFrom(legacyFile);
                    AssertEq(AppConfig.DefaultBarX, legacy.BarX, "legacy config defaults BarX to 0.85");

                    string zeroFile = Path.Combine(tmpDir, "zero.json");
                    File.WriteAllText(zeroFile, "{\"BarX\":0}", Encoding.UTF8);
                    AppConfig zero = AppConfig.LoadFrom(zeroFile);
                    AssertEq(0.0, zero.BarX, "explicit BarX=0 preserved");

                    AppConfig clamped = new AppConfig();
                    clamped.BarX = 1.5;
                    clamped.Normalize();
                    AssertEq(1.0, clamped.BarX, "BarX > 1 clamped to 1.0");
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
                test("SYSTEM_PROMPT & Expansion.SYSTEM verbatim parity with Android v3.2", delegate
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
                    AssertEq(extractKtTriple(kt, "DIRECTIVE_RULE"), SanguoRewriter.DirectiveRule, "directive rule parity");
                    AssertEq(extractKtTriple(kt, "COMPOSE_PROMPT"), SanguoRewriter.ComposePrompt, "composition prompt parity");
                    AssertEq(extractKtTriple(kt, "REVISE_PROMPT"), SanguoRewriter.RevisePrompt, "revision prompt parity");
                    AssertEq(expectedSys, SanguoRewriter.SystemPrompt, "SYSTEM_PROMPT differs from Android v3.2");

                    string expansionPath = Path.Combine(Path.GetDirectoryName(androidRewriterPath), "Expansion.kt");
                    string expansionKt = File.ReadAllText(expansionPath, Encoding.UTF8);
                    string expectedExp = extractKtTriple(expansionKt, "SYSTEM");
                    AssertEq(expectedExp, Expansion.SystemPrompt, "Expansion.SYSTEM differs from Android v3.2");
                });
            }

            test("Instructions: separate body, preserve intent on expansion and original on undo", delegate
            {
                var session = new Expansion();
                var ct = CancellationToken.None;
                var owner = new IntPtr(42);
                string input = "# 委婉些 #快#十字以内#来";
                var first = session.PrepareAsync(owner, input, false, ct, (sys, prompt) =>
                {
                    AssertTrue(sys == SanguoRewriter.RevisePrompt + "\n" + SanguoRewriter.DirectiveRule, "style");
                    AssertTrue(prompt.StartsWith("<本次要求>\n委婉些\n十字以内\n</本次要求>") && prompt.EndsWith("<原文>\n快来\n</原文>"), "body only");
                    return Task.FromResult("<本次要求>委婉些</本次要求>\n望君速来！#十字以内#");
                }).GetAwaiter().GetResult();
                AssertEq("望君速来！", first.After.Text, "echo removed");
                AssertEq("快来", first.After.Root, "clean root");
                session.Accept(first);
                AssertEq(input, session.PrepareAsync(owner, first.After.Text, true, ct, null).Result.After.Text, "undo");
                session.PrepareAsync(owner, first.After.Text, false, ct, (sys, prompt) =>
                {
                    AssertTrue(sys == Expansion.SystemPrompt && prompt.Contains("委婉些") && !prompt.Contains("十字以内"), "expired");
                    return Task.FromResult("事已至此，实乃刻不容缓，望君速来相助，莫误大事！");
                }).GetAwaiter().GetResult();
            });

            test("Pure instructions compose, then use generated text as root", delegate
            {
                var session = new Expansion();
                var first = session.PrepareAsync(IntPtr.Zero, "#鼓舞队友##简短#", false, CancellationToken.None, (sys, prompt) =>
                {
                    AssertTrue(sys == SanguoRewriter.ComposePrompt + "\n" + SanguoRewriter.DirectiveRule && sys.Contains("94版"), "compose style");
                    AssertTrue(prompt.StartsWith("<本次要求>\n鼓舞队友\n简短\n</本次要求>") && !prompt.Contains("<原文>") && prompt.Contains("<94版原剧台词语感参考>"), "compose references");
                    return Task.FromResult("诸位齐心！\n此战必胜！");
                }).GetAwaiter().GetResult();
                AssertEq("诸位齐心！\n此战必胜！", first.After.Root, "generated root");
                session.Accept(first);
                session.PrepareAsync(IntPtr.Zero, first.After.Text, false, CancellationToken.None, (sys, prompt) =>
                {
                    AssertTrue(sys == Expansion.SystemPrompt && prompt.Contains("鼓舞队友") && prompt.Contains(first.After.Text), "compose intent");
                    return Task.FromResult("诸位同心协力，并肩而战，纵有千难万险，又何足惧哉！此战必胜！");
                }).GetAwaiter().GetResult();
            });

            test("Gear reply, targeted edit, retained intent, size expiry, isolation, undo, article", delegate
            {
                var session = new Expansion();
                var ct = CancellationToken.None;
                var owner = new IntPtr(42);
                string gear = "#同学说“做了一个直观显示齿轮的软件，有需要的同学可自取（顺便排排错，本人的机设实在学的一塌糊涂）”并且发出来了；委婉地捧杀他，五十字以内#";
                var first = session.PrepareAsync(owner, gear, false, ct, (sys, prompt) =>
                {
                    AssertTrue(sys.Contains("引语") && sys.Contains("捧杀") && prompt.Contains("五十字以内"), "intent");
                    return Task.FromResult("足下把可为人师，误写成了一塌糊涂。");
                }).GetAwaiter().GetResult();
                session.Accept(first);
                var edit = session.PrepareAsync(owner, first.After.Text + "#更含蓄，30字以内#", false, ct, (sys, prompt) =>
                {
                    AssertTrue(sys.Contains("定向修改") && prompt.Contains("齿轮") && !prompt.Contains("五十字"), "revision");
                    AssertTrue(prompt.Contains("更含蓄，30字以内") && prompt.Contains(first.After.Text) && !prompt.Contains("<待扩写正文>"), "no expansion");
                    return Task.FromResult("<写作意图>不应回显</写作意图>才读自谦之语，便知错在何处。");
                }).GetAwaiter().GetResult();
                AssertTrue(edit.Before == first.After && edit.After.Round == 2 && !edit.After.Text.Contains("回显"), "continuity");
                session.Accept(edit);
                session.PrepareAsync(owner, edit.After.Text, false, ct, (sys, prompt) =>
                {
                    AssertTrue(prompt.Contains("齿轮") && prompt.Contains("捧杀") && prompt.Contains("更含蓄") &&
                        !prompt.Contains("30字") && !prompt.Contains("五十字"), "expansion context");
                    return Task.FromResult("软件尚未打开，在下已寻得一错：足下将可为人师，误写作一塌糊涂。");
                }).GetAwaiter().GetResult();
                session.PrepareAsync(IntPtr.Zero, edit.After.Text + "#写成信#", false, ct, (sys, prompt) =>
                {
                    AssertTrue(!prompt.Contains("<写作意图>"), "different editor");
                    return Task.FromResult("见字如晤。");
                }).GetAwaiter().GetResult();
                var reverted = session.PrepareAsync(owner, edit.After.Text, true, ct, null).Result;
                AssertTrue(reverted.After == first.After && !reverted.After.Intent.Contains("更含蓄"), "undo intent");
                session.Accept(reverted);
                var essay = session.PrepareAsync(owner, "#写一篇八百字的檄文，声讨拖延#", false, ct, (sys, prompt) =>
                {
                    AssertTrue(sys.Contains("文体") && sys.Contains("完整成篇") && prompt.Contains("八百字"), "article");
                    return Task.FromResult("诸君听之。\n\n今日事，今日毕！");
                }).GetAwaiter().GetResult();
                AssertTrue(essay.After.Text.Contains("\n\n") && !essay.After.Intent.Contains("八百字") && essay.After.Intent.Contains("檄文"), "paragraphs");
            });

            test("Instructions apply to every chunk; empty and unpaired markers are literal", delegate
            {
                var session = new Expansion();
                int calls = 0;
                var longText = new string('甲', 899) + "#悲壮#" + new string('乙', 302);
                session.PrepareAsync(IntPtr.Zero, longText, false, CancellationToken.None, (sys, prompt) =>
                {
                    calls++;
                    AssertTrue(prompt.Contains(calls == 1 ? "<下文预告>" : "<前文衔接>"), "adjacent context");
                    AssertTrue(prompt.StartsWith("<本次要求>\n悲壮\n</本次要求>") && !prompt.Contains("#悲壮#"), "chunk rule");
                    return Task.FromResult("壮哉！");
                }).GetAwaiter().GetResult();
                AssertEq(2, calls, "chunks");
                foreach (string input in new[] { "C#", "##", "甲#  #乙", "【不要改】[普通]", "#甲\n乙#" })
                {
                    session.PrepareAsync(IntPtr.Zero, input, false, CancellationToken.None, (sys, prompt) =>
                    {
                        AssertTrue(sys == null && prompt == input, "ordinary text");
                        return Task.FromResult("善！");
                    }).GetAwaiter().GetResult();
                }
            });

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

            test("Floating seal button renders per-pixel alpha in all states", delegate
            {
                bool[][] states = new bool[][]
                {
                    new bool[] { false, false, false },
                    new bool[] { true, false, false },
                    new bool[] { false, false, true },
                    new bool[] { false, true, false }
                };
                foreach (bool[] s in states)
                {
                    using (Bitmap bmp = FloatingButtonForm.RenderSingleForTest(1.5f, s[0], s[1], s[2]))
                    {
                        AssertTrue(bmp.Width > 100 && bmp.Height > 40, "scaled size");
                        AssertTrue(bmp.GetPixel(0, 0).A == 0, "corner transparent");
                        AssertTrue(bmp.GetPixel(bmp.Width - 1, 0).A == 0, "top-right transparent");
                        Color mid = bmp.GetPixel(bmp.Width / 2, bmp.Height / 2 - 2);
                        AssertTrue(mid.A == 255, "plate opaque");
                        int edgeSoft = 0;
                        for (int x = 0; x < bmp.Width; x++)
                        {
                            byte a = bmp.GetPixel(x, bmp.Height - 2).A;
                            if (a > 0 && a < 255) edgeSoft++;
                        }
                        AssertTrue(edgeSoft > 0, "soft shadow alpha present");
                    }
                }
                using (Bitmap sheet = FloatingButtonForm.RenderPreviewSheet(1f))
                {
                    AssertTrue(sheet.Width > 400, "preview sheet");
                }
            });

            test("EditorTracker SelectStableAnchor returns full horizontal track", delegate
            {
                Rectangle win = new Rectangle(100, 100, 1000, 800);
                Rectangle uia = new Rectangle(200, 650, 500, 80);
                Rectangle caret = new Rectangle(240, 670, 2, 16);
                string src;

                Rectangle r1 = EditorTracker.SelectStableAnchor(uia, win, caret, caret, false, "Edit", out src);
                AssertEq("uia", src, "uia preferred over caret");
                AssertEq(uia, r1, "full uia rect returned as horizontal track");

                Rectangle rChat = EditorTracker.SelectStableAnchor(win, win, caret, Rectangle.Empty, true, "Window", out src);
                AssertEq("chat-fallback", src, "chat window ignores live caret");
                AssertEq(EditorTracker.ComputeChatInputTrack(win), rChat, "chat input track matches");

                Rectangle rPane = EditorTracker.SelectStableAnchor(new Rectangle(100, 120, 980, 760), win, caret, Rectangle.Empty, false, "Document", out src);
                AssertEq("uia-pane", src, "full-window editor uses uia-pane");
                AssertEq(new Rectangle(116, 184, 948, 16), rPane, "pane track spans top inner width");

                Rectangle rCaret = EditorTracker.SelectStableAnchor(Rectangle.Empty, win, caret, Rectangle.Empty, false, "none", out src);
                AssertEq("caret", src, "caret fallback when no uia rect");
                AssertEq(new Rectangle(124, 670, 952, 16), rCaret, "caret fallback uses window horizontal track");
            });

            test("EditorTracker StabilizeAnchor freezes jitter within same window", delegate
            {
                IntPtr h1 = new IntPtr(101);
                IntPtr h2 = new IntPtr(202);
                Rectangle w1 = new Rectangle(0, 0, 1000, 800);
                Rectangle w1Moved = new Rectangle(50, 20, 1000, 800);
                Rectangle prev = new Rectangle(200, 650, 500, 80);

                AssertEq(prev, EditorTracker.StabilizeAnchor(h1, w1, prev, h1, w1, new Rectangle(24, 680, 952, 16), "caret"), "caret jump frozen");
                AssertEq(prev, EditorTracker.StabilizeAnchor(h1, w1, prev, h1, w1, new Rectangle(210, 620, 490, 110), "uia"), "small uia growth frozen");

                Rectangle farEdit = new Rectangle(200, 300, 500, 40);
                AssertEq(farEdit, EditorTracker.StabilizeAnchor(h1, w1, prev, h1, w1, farEdit, "uia"), "switching to distant input follows");

                Rectangle wideShift = new Rectangle(200, 650, 600, 80);
                AssertEq(wideShift, EditorTracker.StabilizeAnchor(h1, w1, prev, h1, w1, wideShift, "uia"), "large width change updates rail");

                Rectangle movedCand = new Rectangle(250, 670, 500, 80);
                AssertEq(movedCand, EditorTracker.StabilizeAnchor(h1, w1, prev, h1, w1Moved, movedCand, "uia"), "window move updates anchor");
                AssertEq(movedCand, EditorTracker.StabilizeAnchor(h1, w1, prev, h2, w1, movedCand, "caret"), "window switch updates anchor");
            });

            test("FloatingButtonForm ComputeTrackPosition locks Y and slides X", delegate
            {
                Rectangle work = new Rectangle(0, 0, 1920, 1040);
                Rectangle track = new Rectangle(400, 600, 600, 120);
                int minX, maxX;
                Point p0 = FloatingButtonForm.ComputeTrackPosition(track, work, 0.0, 96, 42, 5, 3, 5, 7, 4, out minX, out maxX);
                Point p85 = FloatingButtonForm.ComputeTrackPosition(track, work, 0.85, 96, 42, 5, 3, 5, 7, 4, out minX, out maxX);
                Point p1 = FloatingButtonForm.ComputeTrackPosition(track, work, 1.0, 96, 42, 5, 3, 5, 7, 4, out minX, out maxX);

                AssertEq(395, p0.X, "barX=0 aligns plate left to track.Left");
                AssertEq(909, p1.X, "barX=1 aligns plate right to track.Right");
                AssertTrue(p85.X > p0.X && p85.X < p1.X, "barX=0.85 sits between left and right");
                AssertEq(p0.Y, p85.Y, "Y stays locked across barX");
                AssertEq(p0.Y, p1.Y, "Y stays locked at right edge");
                AssertEq(600 - 3 - 32 - 4, p0.Y, "plate bottom sits 4px above track.Top");

                // High DPI scaled dimensions (1.5x)
                Point pDpi = FloatingButtonForm.ComputeTrackPosition(track, work, 1.0, 144, 63, 8, 5, 8, 11, 6, out minX, out maxX);
                AssertEq(600 - 5 - 47 - 6, pDpi.Y, "high DPI Y sits gap above track.Top");

                // Narrow input box: minX == maxX
                Rectangle narrow = new Rectangle(500, 600, 40, 28);
                int nMin, nMax;
                Point pNarrow = FloatingButtonForm.ComputeTrackPosition(narrow, work, 0.5, 96, 42, 5, 3, 5, 7, 4, out nMin, out nMax);
                AssertEq(nMin, nMax, "narrow track collapses rail range");
                AssertEq(nMin, pNarrow.X, "narrow track pins to collapsed X");

                // Top screen edge clamping
                Rectangle topTrack = new Rectangle(100, 10, 400, 30);
                int tMin, tMax;
                Point pTop = FloatingButtonForm.ComputeTrackPosition(topTrack, work, 0.5, 96, 42, 5, 3, 5, 7, 4, out tMin, out tMax);
                AssertEq(4 - 3, pTop.Y, "Y clamps inside top working area");

                // Right screen edge clamping
                Rectangle edgeTrack = new Rectangle(1800, 600, 200, 40);
                int eMin, eMax;
                Point pEdge = FloatingButtonForm.ComputeTrackPosition(edgeTrack, work, 1.0, 96, 42, 5, 3, 5, 7, 4, out eMin, out eMax);
                AssertEq(1920 - 96 - 4 + 5, pEdge.X, "X clamps inside right working area");
            });

            test("AppConfig Normalize heals abnormal follow offsets", delegate
            {
                AppConfig bad = new AppConfig();
                bad.FollowOffsetX = 650;
                bad.FollowOffsetY = -400;
                bad.Normalize();
                AssertEq(12, bad.FollowOffsetX, "extreme x healed");
                AssertEq(-42, bad.FollowOffsetY, "extreme y healed");

                AppConfig good = new AppConfig();
                good.FollowOffsetX = 10;
                good.FollowOffsetY = -40;
                good.Normalize();
                AssertEq(10, good.FollowOffsetX, "normal x preserved");
                AssertEq(-40, good.FollowOffsetY, "normal y preserved");
            });

            test("AppConfig custom apps, quick compose & game silence defaults", delegate
            {
                AppConfig cfg = new AppConfig();
                AssertTrue(cfg.PauseInFullscreenGame, "pause in fullscreen game default true");
                AssertTrue(cfg.QuickComposeEnabled, "quick compose default true");
                AssertEq(NativeMethods.MOD_ALT | NativeMethods.MOD_SHIFT, cfg.QuickComposeModifiers, "quick compose default mods");
                AssertEq((int)Keys.Q, cfg.QuickComposeKey, "quick compose default key");

                cfg.CustomSupportedApps.Add("wps.exe");
                cfg.CustomSupportedApps.Add(" WPS ");
                cfg.CustomSupportedApps.Add("");
                cfg.CustomSupportedApps.Add("Notion.EXE");
                cfg.Normalize();
                AssertEq(2, cfg.CustomSupportedApps.Count, "dedup & trim custom apps");
                AssertTrue(cfg.IsCustomAppSupported("wps"), "wps supported");
                AssertTrue(cfg.IsCustomAppSupported("notion.exe"), "notion.exe supported");
                AssertTrue(!cfg.ToggleCustomSupportedApp("WPS"), "toggle removes wps");
                AssertTrue(!cfg.IsCustomAppSupported("wps"), "wps removed");
                AssertTrue(cfg.ToggleCustomSupportedApp("Typora.exe"), "toggle adds Typora");
                AssertTrue(cfg.IsCustomAppSupported("typora"), "typora added");

                string tmpDir = Path.Combine(Path.GetTempPath(), "sanguo-cfg-custom-" + Guid.NewGuid().ToString("N"));
                try
                {
                    string file = Path.Combine(tmpDir, "config.json");
                    cfg.SaveTo(file);
                    AppConfig reloaded = AppConfig.LoadFrom(file);
                    AssertTrue(reloaded.IsCustomAppSupported("notion"), "notion persisted");
                    AssertTrue(reloaded.IsCustomAppSupported("typora"), "typora persisted");
                    AssertTrue(reloaded.PauseInFullscreenGame, "game pause persisted");
                }
                finally
                {
                    try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
                }
            });

            test("EditorTracker compact bottom (KOOK/OOPZ/YY/Slack) & custom app tracks", delegate
            {
                Rectangle kookWin = new Rectangle(100, 80, 1200, 860);
                Rectangle compact = EditorTracker.ComputeCompactBottomTrack(kookWin);
                AssertTrue(!compact.IsEmpty, "compact bottom track valid");
                AssertEq(kookWin.Bottom - 72, compact.Top, "compact bottom sits near bottom bar");
                AssertTrue(compact.Left > kookWin.Left + 200, "compact bottom skips left sidebars");
                AssertTrue(compact.Right < kookWin.Right, "compact bottom stays inside window");

                AssertTrue(EditorTracker.IsKnownChatApp("KOOK"), "KOOK built-in");
                AssertTrue(EditorTracker.IsKnownChatApp("oopz.exe"), "OOPZ built-in");
                AssertTrue(EditorTracker.IsKnownChatApp("YY"), "YY built-in");
                AssertTrue(EditorTracker.IsKnownChatApp("Slack"), "Slack built-in");

                string src;
                Rectangle routedCompact = EditorTracker.SelectStableAnchor(Rectangle.Empty, kookWin, Rectangle.Empty, Rectangle.Empty, false, true, false, "Document", out src);
                AssertEq("chat-compact", src, "compact chat routes to chat-compact");
                AssertEq(compact, routedCompact, "compact track returned");

                Rectangle customTrack = EditorTracker.ComputeCustomAppTrack(new Rectangle(50, 50, 800, 600));
                AssertTrue(!customTrack.IsEmpty, "custom app track valid");
                Rectangle routedCustom = EditorTracker.SelectStableAnchor(Rectangle.Empty, new Rectangle(50, 50, 800, 600), Rectangle.Empty, Rectangle.Empty, false, false, true, "Pane", out src);
                AssertEq("custom-app", src, "custom app routes to custom-app");
                AssertEq(customTrack, routedCustom, "custom app track returned");
            });

            test("EditorTracker game & borderless fullscreen detection", delegate
            {
                AssertTrue(EditorTracker.IsKnownGameProcess("cs2"), "cs2 blocked");
                AssertTrue(EditorTracker.IsKnownGameProcess("VALORANT-Win64-Shipping.exe"), "valorant blocked");
                AssertTrue(EditorTracker.IsKnownGameProcess("YuanShen"), "yuanshen blocked");
                AssertTrue(!EditorTracker.IsKnownGameProcess("KOOK"), "KOOK not game");
                AssertTrue(!EditorTracker.IsKnownGameProcess("Weixin"), "Weixin not game");

                Rectangle mon = new Rectangle(0, 0, 1920, 1080);
                AssertTrue(EditorTracker.IsBorderlessFullscreenWindow(mon, mon, false, "SomeGame"), "borderless fullscreen game detected");
                AssertTrue(!EditorTracker.IsBorderlessFullscreenWindow(mon, mon, true, "SomeGame"), "window with caption not borderless fullscreen");
                AssertTrue(!EditorTracker.IsBorderlessFullscreenWindow(mon, mon, false, "chrome"), "fullscreen chrome exempted");
                AssertTrue(!EditorTracker.IsBorderlessFullscreenWindow(mon, mon, false, "KOOK"), "fullscreen KOOK exempted");
                AssertTrue(!EditorTracker.IsBorderlessFullscreenWindow(mon, mon, false, "Weixin"), "fullscreen Weixin exempted");
            });

            test("TextReplacer.MaxAutoReplaceChars guard & QuickComposeForm headless lifecycle", delegate
            {
                AssertTrue(TextReplacer.MaxAutoReplaceChars >= 2000 && TextReplacer.MaxAutoReplaceChars <= 8000, "reasonable auto replace char limit");
                AppConfig cfg = new AppConfig();
                using (QuickComposeForm qc = new QuickComposeForm(cfg, null, null))
                {
                    AssertTrue(qc.InputTextBox != null, "quick compose textbox exists");
                    AssertTrue(qc.TopMost, "quick compose is topmost");
                }
            });

            test("FloatingButtonForm cached busy animation & ToastForm region disposal", delegate
            {
                using (FloatingButtonForm btn = new FloatingButtonForm())
                {
                    btn.IsBusy = true;
                    btn.IsBusy = false;
                }
                using (Bitmap a = FloatingButtonForm.RenderSingleForTest(1.25f, false, true, false))
                using (Bitmap b = FloatingButtonForm.RenderSingleForTest(1.25f, false, false, false))
                {
                    AssertEq(a.Width, b.Width, "cached dimensions match");
                    AssertTrue(a.GetPixel(0, 0).A == 0 && b.GetPixel(0, 0).A == 0, "corners remain transparent");
                }
                using (ToastForm toast = new ToastForm())
                {
                    toast.Size = new Size(180, 34);
                    toast.UpdateRoundRegion();
                    toast.Size = new Size(260, 38);
                    toast.UpdateRoundRegion();
                    AssertTrue(toast.Region != null, "toast region active after resize");
                }
            });

            test("ConfigTransfer presets and SANGUO1 / JSON import-export", delegate
            {
                AssertEq(7, ConfigTransfer.ApiPresets.Length, "7 shared presets");
                for (int i = 0; i < ConfigTransfer.ApiPresets.Length; i++)
                {
                    ApiPreset p = ConfigTransfer.ApiPresets[i];
                    AssertTrue(p.ApiUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase), "https preset " + p.Name);
                    AssertTrue(!string.IsNullOrEmpty(p.Model), "non-empty model " + p.Name);
                }

                string withKey = ConfigTransfer.ExportConfig("https://api.deepseek.com/chat/completions", "deepseek-chat", "sk-test-123", true);
                AssertTrue(withKey.StartsWith(ConfigTransfer.Prefix, StringComparison.Ordinal), "SANGUO1 prefix");
                ImportedConfig parsedWithKey = ConfigTransfer.ImportConfig("```\n" + withKey + "\n```");
                AssertEq("https://api.deepseek.com/chat/completions", parsedWithKey.ApiUrl, "url roundtrip");
                AssertEq("deepseek-flash", parsedWithKey.Model, "effectiveModel migrated");
                AssertTrue(parsedWithKey.HasApiKey, "has key");
                AssertEq("sk-test-123", parsedWithKey.ApiKey, "key roundtrip");

                string noKey = ConfigTransfer.ExportConfig("https://open.bigmodel.cn/api/paas/v4/chat/completions", "glm-4-flash", "sk-secret", false);
                ImportedConfig parsedNoKey = ConfigTransfer.ImportConfig(noKey);
                AssertEq("glm-4-flash", parsedNoKey.Model, "zhipu model");
                AssertTrue(!parsedNoKey.HasApiKey && parsedNoKey.ApiKey == null, "key excluded");

                ImportedConfig rawWin = ConfigTransfer.ImportConfig("{\"ApiUrl\":\"https://api.openai.com/v1/chat/completions\",\"Model\":\"gpt-4o-mini\",\"ApiKey\":\"sk-win\"}");
                AssertEq("gpt-4o-mini", rawWin.Model, "win json model");
                AssertTrue(rawWin.HasApiKey && rawWin.ApiKey == "sk-win", "win json key");

                ImportedConfig rawSnake = ConfigTransfer.ImportConfig("{\"api_url\":\"https://api.moonshot.cn/v1/chat/completions\",\"model\":\"moonshot-v1-8k\",\"api_key\":\"sk-sn\"}");
                AssertEq("moonshot-v1-8k", rawSnake.Model, "snake json model");
                AssertTrue(rawSnake.HasApiKey && rawSnake.ApiKey == "sk-sn", "snake json key");

                bool rejected = false;
                try { ConfigTransfer.ImportConfig("not-a-config"); } catch (ArgumentException) { rejected = true; }
                AssertTrue(rejected, "invalid config rejected");
            });

            if (!string.IsNullOrEmpty(androidRewriterPath))
            {
                test("ConfigTransfer presets parity with Android ConfigTransfer.kt", delegate
                {
                    string transferPath = Path.Combine(Path.GetDirectoryName(androidRewriterPath), "ConfigTransfer.kt");
                    if (!File.Exists(transferPath))
                    {
                        throw new FileNotFoundException("Android ConfigTransfer.kt not found", transferPath);
                    }
                    string kt = File.ReadAllText(transferPath, Encoding.UTF8);
                    AssertTrue(kt.Contains("\"" + ConfigTransfer.Prefix + "\""), "SANGUO1 prefix parity");
                    for (int i = 0; i < ConfigTransfer.ApiPresets.Length; i++)
                    {
                        ApiPreset p = ConfigTransfer.ApiPresets[i];
                        AssertTrue(kt.Contains("\"" + p.ApiUrl + "\""), "Android missing preset URL " + p.ApiUrl);
                        AssertTrue(kt.Contains("\"" + p.Model + "\""), "Android missing preset model " + p.Model);
                    }
                });
            }

            test("Expansion: multi-step undo and redo (反悔) with branch discard", delegate
            {
                Expansion session = new Expansion();
                IntPtr owner = new IntPtr(77);
                IntPtr other = new IntPtr(88);
                Expansion.Change h1 = session.PrepareAsync(owner, "原句", false, false, CancellationToken.None,
                    (s, p) => Task.FromResult("第一版。")).GetAwaiter().GetResult();
                session.Accept(h1);
                Expansion.Change h2 = session.PrepareAsync(owner, h1.After.Text, false, false, CancellationToken.None,
                    (s, p) => Task.FromResult("第一版，再添半句以增其势也。")).GetAwaiter().GetResult();
                session.Accept(h2);
                Expansion.Change h3 = session.PrepareAsync(owner, h2.After.Text, false, false, CancellationToken.None,
                    (s, p) => Task.FromResult("第一版，再添半句以增其势也。复补数语，首尾呼应，气势益壮！")).GetAwaiter().GetResult();
                session.Accept(h3);

                AssertTrue(session.CanUndo(owner) && !session.CanRedo(owner), "at tip");
                AssertTrue(!session.CanUndo(other) && !session.CanRedo(other), "owner isolation");

                Expansion.Change u1 = session.PrepareAsync(owner, h3.After.Text, true, false, CancellationToken.None, null).GetAwaiter().GetResult();
                AssertTrue(u1.Undo && !u1.Redo && u1.After == h2.After, "undo 1");
                session.Accept(u1);
                AssertTrue(session.CanUndo(owner) && session.CanRedo(owner), "can undo & redo");

                Expansion.Change u2 = session.PrepareAsync(owner, h2.After.Text, true, false, CancellationToken.None, null).GetAwaiter().GetResult();
                AssertTrue(u2.After == h1.After, "undo 2");
                session.Accept(u2);

                Expansion.Change u3 = session.PrepareAsync(owner, h1.After.Text, true, false, CancellationToken.None, null).GetAwaiter().GetResult();
                AssertEq("原句", u3.After.Text, "undo to original");
                session.Accept(u3);
                AssertTrue(!session.CanUndo(owner) && session.CanRedo(owner), "at root");

                bool undoBlocked = false;
                try { session.PrepareAsync(owner, "原句", true, false, CancellationToken.None, null).GetAwaiter().GetResult(); }
                catch (InvalidOperationException ex) { undoBlocked = ex.Message.Contains("没有可回退的上一版"); }
                AssertTrue(undoBlocked, "boundary undo blocked");

                Expansion.Change r1 = session.PrepareAsync(owner, "原句", false, true, CancellationToken.None, null).GetAwaiter().GetResult();
                AssertTrue(r1.Redo && !r1.Undo && r1.After == h1.After, "redo 1");
                session.Accept(r1);
                Expansion.Change r2 = session.PrepareAsync(owner, h1.After.Text, false, true, CancellationToken.None, null).GetAwaiter().GetResult();
                AssertTrue(r2.After == h2.After, "redo 2");
                session.Accept(r2);
                Expansion.Change r3 = session.PrepareAsync(owner, h2.After.Text, false, true, CancellationToken.None, null).GetAwaiter().GetResult();
                AssertTrue(r3.After == h3.After, "redo 3");
                session.Accept(r3);
                AssertTrue(session.CanUndo(owner) && !session.CanRedo(owner), "back at tip");

                bool redoBlocked = false;
                try { session.PrepareAsync(owner, h3.After.Text, false, true, CancellationToken.None, null).GetAwaiter().GetResult(); }
                catch (InvalidOperationException ex) { redoBlocked = ex.Message.Contains("没有可反悔的版本"); }
                AssertTrue(redoBlocked, "boundary redo blocked");

                Expansion.Change back = session.PrepareAsync(owner, h3.After.Text, true, false, CancellationToken.None, null).GetAwaiter().GetResult();
                session.Accept(back);
                AssertTrue(session.CanRedo(owner), "can redo before branch");
                Expansion.Change branch = session.PrepareAsync(owner, h2.After.Text, false, false, CancellationToken.None,
                    (s, p) => Task.FromResult("第一版，另辟新径，辞意迥然不同，颇具金殿论辩之风！")).GetAwaiter().GetResult();
                session.Accept(branch);
                AssertTrue(session.CanUndo(owner) && !session.CanRedo(owner), "branch discards redo tail");
            });

            test("ResolveExternalTargetHwnd prefers live external fg, falls back from menu to saved target", delegate
            {
                IntPtr menuH = new IntPtr(10);
                IntPtr extLive = new IntPtr(20);
                IntPtr menuSaved = new IntPtr(30);
                IntPtr tracked = new IntPtr(40);
                IntPtr lastExt = new IntPtr(50);
                Func<IntPtr, bool> valid = delegate(IntPtr h)
                {
                    return h == extLive || h == menuSaved || h == tracked || h == lastExt;
                };
                AssertEq(extLive, ResolveExternalTargetHwnd(extLive, menuSaved, tracked, lastExt, valid), "live external wins");
                AssertEq(menuSaved, ResolveExternalTargetHwnd(menuH, menuSaved, tracked, lastExt, valid), "menu fg falls back to menuTarget");
                AssertEq(tracked, ResolveExternalTargetHwnd(menuH, IntPtr.Zero, tracked, lastExt, valid), "missing menuTarget falls back to tracked");
                AssertEq(tracked, ResolveExternalTargetHwnd(menuH, new IntPtr(99), tracked, lastExt, valid), "stale menuTarget skipped");
                AssertEq(lastExt, ResolveExternalTargetHwnd(menuH, IntPtr.Zero, IntPtr.Zero, lastExt, valid), "falls back to lastExternalTarget");
                AssertEq(IntPtr.Zero, ResolveExternalTargetHwnd(menuH, IntPtr.Zero, IntPtr.Zero, new IntPtr(99), valid), "all invalid returns zero");
            });

            test("ProbeConnectionAsync loopback (200 / 401 / 404 / validation)", delegate
            {
                AppConfig badUrl = new AppConfig();
                badUrl.ApiUrl = "ftp://invalid.local/chat";
                badUrl.ApiKey = "sk-test";
                ProbeResult badUrlRes = SanguoRewriter.ProbeConnectionAsync(badUrl, CancellationToken.None).GetAwaiter().GetResult();
                AssertTrue(!badUrlRes.Ok && badUrlRes.Message.Contains("http"), "bad url rejected");

                AppConfig noKey = new AppConfig();
                noKey.ApiUrl = "https://api.deepseek.com/chat/completions";
                noKey.ApiKey = "   ";
                ProbeResult noKeyRes = SanguoRewriter.ProbeConnectionAsync(noKey, CancellationToken.None).GetAwaiter().GetResult();
                AssertTrue(!noKeyRes.Ok && noKeyRes.Message.Contains("API Key"), "empty key rejected");

                System.Net.Sockets.TcpListener listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                string endpoint = "http://127.0.0.1:" + port + "/v1/chat/completions";
                int status = 200;
                string reason = "OK";
                string respBody = "{\"choices\":[{\"message\":{\"content\":\"通\"}}]}";
                string lastReqBody = string.Empty;

                CancellationTokenSource srvCts = new CancellationTokenSource();
                Task srvTask = Task.Run(async delegate
                {
                    while (!srvCts.IsCancellationRequested)
                    {
                        System.Net.Sockets.TcpClient client;
                        try { client = await listener.AcceptTcpClientAsync(); }
                        catch { break; }
                        using (client)
                        using (System.Net.Sockets.NetworkStream ns = client.GetStream())
                        {
                            MemoryStream hdr = new MemoryStream();
                            byte[] one = new byte[1];
                            int matched = 0;
                            while (await ns.ReadAsync(one, 0, 1) == 1)
                            {
                                hdr.WriteByte(one[0]);
                                byte b = one[0];
                                if ((matched == 0 || matched == 2) && b == '\r') matched++;
                                else if ((matched == 1 || matched == 3) && b == '\n') matched++;
                                else matched = (b == '\r') ? 1 : 0;
                                if (matched == 4) break;
                            }
                            string hdrText = Encoding.ASCII.GetString(hdr.ToArray());
                            int cl = 0;
                            string[] lines = hdrText.Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                            for (int i = 1; i < lines.Length; i++)
                            {
                                int colon = lines[i].IndexOf(':');
                                if (colon > 0 && string.Equals(lines[i].Substring(0, colon).Trim(), "Content-Length", StringComparison.OrdinalIgnoreCase))
                                {
                                    int.TryParse(lines[i].Substring(colon + 1).Trim(), out cl);
                                }
                            }
                            if (cl > 0)
                            {
                                byte[] buf = new byte[cl];
                                int off = 0;
                                while (off < cl)
                                {
                                    int r = await ns.ReadAsync(buf, off, cl - off);
                                    if (r <= 0) break;
                                    off += r;
                                }
                                lastReqBody = Encoding.UTF8.GetString(buf, 0, off);
                            }
                            byte[] bodyBytes = Encoding.UTF8.GetBytes(respBody);
                            string head = "HTTP/1.1 " + status + " " + reason + "\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: " + bodyBytes.Length + "\r\nConnection: close\r\n\r\n";
                            byte[] headBytes = Encoding.ASCII.GetBytes(head);
                            await ns.WriteAsync(headBytes, 0, headBytes.Length);
                            await ns.WriteAsync(bodyBytes, 0, bodyBytes.Length);
                            await ns.FlushAsync();
                        }
                    }
                });

                try
                {
                    AppConfig cfg = new AppConfig();
                    cfg.ApiUrl = endpoint;
                    cfg.ApiKey = "sk-loop";
                    cfg.Model = "probe-model";

                    ProbeResult ok = SanguoRewriter.ProbeConnectionAsync(cfg, CancellationToken.None).GetAwaiter().GetResult();
                    AssertTrue(ok.Ok && ok.Message.Contains("连通正常") && ok.ReplyPreview == "通", "probe 200 ok");
                    AssertTrue(lastReqBody.Contains("\"max_tokens\":16"), "probe sets max_tokens 16");

                    status = 401;
                    reason = "Unauthorized";
                    respBody = "{\"error\":{\"message\":\"invalid key\"}}";
                    ProbeResult r401 = SanguoRewriter.ProbeConnectionAsync(cfg, CancellationToken.None).GetAwaiter().GetResult();
                    AssertTrue(!r401.Ok && r401.Message.Contains("401") && r401.Message.Contains("无效"), "probe 401 diag");

                    status = 404;
                    reason = "Not Found";
                    respBody = "{\"error\":{\"message\":\"model not found\"}}";
                    ProbeResult r404 = SanguoRewriter.ProbeConnectionAsync(cfg, CancellationToken.None).GetAwaiter().GetResult();
                    AssertTrue(!r404.Ok && r404.Message.Contains("404") && r404.Message.Contains("/chat/completions"), "probe 404 diag");
                }
                finally
                {
                    srvCts.Cancel();
                    listener.Stop();
                    try { srvTask.Wait(1000); } catch { }
                    srvCts.Dispose();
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

        internal static IntPtr ResolveExternalTargetHwnd(
            IntPtr currentFg,
            IntPtr menuTarget,
            IntPtr trackedTarget,
            IntPtr lastExternalTarget,
            Func<IntPtr, bool> isValidExternal)
        {
            if (isValidExternal == null) return IntPtr.Zero;
            IntPtr[] candidates = new IntPtr[] { currentFg, menuTarget, trackedTarget, lastExternalTarget };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (candidates[i] != IntPtr.Zero && isValidExternal(candidates[i]))
                {
                    return candidates[i];
                }
            }
            return IntPtr.Zero;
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
        public event Action<int> HotkeyPressed;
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
                Action<int> hdl = HotkeyPressed;
                if (hdl != null) hdl(m.WParam.ToInt32());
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
        private const int QuickComposeHotkeyId = 1002;

        private readonly AppConfig _config;
        private readonly Icon _appIcon;
        private readonly Control _uiInvoker;
        private readonly MessageHostWindow _msgWindow;
        private readonly NotifyIcon _tray;
        private readonly ToolStripMenuItem _floatToggleItem;
        private readonly ToolStripMenuItem _customAppItem;
        private readonly FloatingButtonForm _floatingBtn;
        private readonly ToastForm _toast;
        private readonly EditorTracker _tracker;
        private SettingsForm _settingsForm;
        private QuickComposeForm _quickComposeForm;

        private TrackedTarget _currentTarget;
        private IntPtr _lastExternalTargetHwnd;
        private bool _lastTargetWasOwnDraft;
        private CancellationTokenSource _activeCts;
        private bool _hotkeyRegistered;
        private bool _quickComposeHotkeyRegistered;
        private string _pendingToggleApp = string.Empty;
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
            _msgWindow.HotkeyPressed += OnHotkeyPressed;
            _msgWindow.WakeRequested += delegate { ShowSettingsWindow(); };

            _floatingBtn = new FloatingButtonForm();
            GC.KeepAlive(_floatingBtn.Handle);
            _floatingBtn.RewriteOrCancelRequested += delegate { TriggerRewriteOrCancel("float"); };
            _floatingBtn.UndoRequested += delegate { TriggerRewriteOrCancel("undo"); };
            _floatingBtn.RedoRequested += delegate { TriggerRewriteOrCancel("redo"); };
            _floatingBtn.OpenSettingsRequested += delegate { ShowSettingsWindow(); };
            _floatingBtn.HideFloatingRequested += delegate
            {
                _config.ShowFloatingButton = false;
                _config.Save();
                SyncRuntimeState();
                ShowToast("已隐藏悬浮钮（可从托盘或热键继续使用）");
            };
            _floatingBtn.ExitRequested += delegate { ExitApp(); };
            _floatingBtn.HorizontalPositionDragged += OnFloatingHorizontalDragged;

            _toast = new ToastForm();
            GC.KeepAlive(_toast.Handle);

            _floatToggleItem = new ToolStripMenuItem("显示悬浮钮");
            _floatToggleItem.Click += delegate
            {
                _config.ShowFloatingButton = !_config.ShowFloatingButton;
                _config.Save();
                SyncRuntimeState();
            };

            _customAppItem = new ToolStripMenuItem("将当前应用加入支持名单");
            _customAppItem.Click += delegate { OnToggleCustomAppClick(); };

            ContextMenuStrip trayMenu = new ContextMenuStrip();
            ToolStripMenuItem openItem = new ToolStripMenuItem("打开配置与测试");
            openItem.Font = new Font(openItem.Font, FontStyle.Bold);
            openItem.Click += delegate { ShowSettingsWindow(); };

            ToolStripMenuItem quickItem = new ToolStripMenuItem("打开古风快写条");
            quickItem.Click += delegate { ShowQuickComposeWindow(); };

            ToolStripMenuItem triggerItem = new ToolStripMenuItem("立即改写当前输入框");
            triggerItem.Click += delegate { TriggerRewriteOrCancel("tray"); };

            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出");
            exitItem.Click += delegate { ExitApp(); };

            trayMenu.Items.Add(openItem);
            trayMenu.Items.Add(quickItem);
            trayMenu.Items.Add(triggerItem);
            trayMenu.Items.Add(_floatToggleItem);
            trayMenu.Items.Add(_customAppItem);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(exitItem);
            trayMenu.Opening += delegate { RefreshCustomAppMenuItem(); };

            _tray = new NotifyIcon();
            _tray.Icon = _appIcon ?? SystemIcons.Application;
            _tray.Text = "三国台词插件 v" + AppConfig.AppVersion;
            _tray.ContextMenuStrip = trayMenu;
            _tray.Visible = true;
            _tray.DoubleClick += delegate { ShowSettingsWindow(); };

            _tracker = new EditorTracker();
            _tracker.TargetChanged += OnTargetChanged;

            SyncRuntimeState();
            _tracker.InstallHooks();
            _tracker.Start();
            DiagLog.Write("app start v" + AppConfig.AppVersion + " hotkeyReg=" + (_hotkeyRegistered ? "1" : "0") + " qcReg=" + (_quickComposeHotkeyRegistered ? "1" : "0") + " float=" + (_config.ShowFloatingButton ? "1" : "0"));

            if (forceShow || string.IsNullOrEmpty(_config.ApiKey))
            {
                ShowSettingsWindow();
            }
        }

        private void OnHotkeyPressed(int id)
        {
            if (id == QuickComposeHotkeyId)
            {
                ShowQuickComposeWindow();
            }
            else if (id == HotkeyId)
            {
                TriggerRewriteOrCancel("hotkey");
            }
        }

        private void RefreshCustomAppMenuItem()
        {
            string proc = AppConfig.NormalizeProcessName(_tracker.LastExternalProcessName);
            _pendingToggleApp = proc;
            _customAppItem.Checked = false;

            if (string.IsNullOrEmpty(proc) || string.Equals(proc, "SanguoPlugin", StringComparison.OrdinalIgnoreCase))
            {
                _customAppItem.Text = "将当前应用加入支持（请先切到目标软件）";
                _customAppItem.Enabled = false;
                return;
            }
            if (EditorTracker.IsKnownGameProcess(proc))
            {
                _customAppItem.Text = "游戏已启用安全静默：" + proc;
                _customAppItem.Enabled = false;
                return;
            }
            if (EditorTracker.IsKnownChatApp(proc))
            {
                _customAppItem.Text = "已内置支持：" + proc;
                _customAppItem.Enabled = false;
                return;
            }
            if (_config.IsCustomAppSupported(proc))
            {
                _customAppItem.Text = "从支持名单移除：" + proc;
                _customAppItem.Checked = true;
                _customAppItem.Enabled = true;
            }
            else
            {
                _customAppItem.Text = "将「" + proc + "」加入支持名单";
                _customAppItem.Enabled = true;
            }
        }

        private void OnToggleCustomAppClick()
        {
            string proc = AppConfig.NormalizeProcessName(_pendingToggleApp);
            if (string.IsNullOrEmpty(proc)) return;
            bool added = _config.ToggleCustomSupportedApp(proc);
            _config.Save();
            _tracker.SetCustomSupportedApps(_config.CustomSupportedApps);
            _tracker.RequestProbe();
            if (_settingsForm != null && !_settingsForm.IsDisposed && _settingsForm.Visible)
            {
                _settingsForm.LoadConfigIntoUi();
            }
            ShowToast(added ? "已加入支持名单：" + proc : "已从支持名单移除：" + proc);
        }

        private SettingsForm EnsureSettingsForm()
        {
            if (_settingsForm == null || _settingsForm.IsDisposed)
            {
                _settingsForm = new SettingsForm(_config, _appIcon, delegate
                {
                    SyncRuntimeState();
                });
            }
            return _settingsForm;
        }

        private QuickComposeForm EnsureQuickComposeForm()
        {
            if (_quickComposeForm == null || _quickComposeForm.IsDisposed)
            {
                _quickComposeForm = new QuickComposeForm(_config, _appIcon, delegate
                {
                    ShowSettingsWindow();
                });
            }
            return _quickComposeForm;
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
            IntPtr settingsH = (_settingsForm != null && !_settingsForm.IsDisposed && _settingsForm.IsHandleCreated) ? _settingsForm.Handle : IntPtr.Zero;
            IntPtr draftH = (_settingsForm != null && !_settingsForm.IsDisposed && _settingsForm.DraftTextBox != null && _settingsForm.DraftTextBox.IsHandleCreated)
                ? _settingsForm.DraftTextBox.Handle
                : IntPtr.Zero;
            IntPtr qcH = (_quickComposeForm != null && !_quickComposeForm.IsDisposed && _quickComposeForm.IsHandleCreated)
                ? _quickComposeForm.Handle
                : IntPtr.Zero;
            _tracker.SetOwnHandles(floatH, toastH, settingsH, draftH, qcH);
        }

        private void SyncRuntimeState()
        {
            _floatToggleItem.Checked = _config.ShowFloatingButton;
            _tracker.PauseInFullscreenGame = _config.PauseInFullscreenGame;
            _tracker.SetCustomSupportedApps(_config.CustomSupportedApps);
            _tracker.Enabled = _config.ShowFloatingButton;

            if (!_config.ShowFloatingButton)
            {
                _floatingBtn.HideQuietly();
            }
            else if (_currentTarget != null && _currentTarget.Visible && !_currentTarget.AnchorRect.IsEmpty)
            {
                _floatingBtn.ShowOnTrack(_currentTarget.AnchorRect, _config.BarX);
            }

            RegisterOrUnregisterHotkeys();
            UpdateOwnHandles();
        }

        private void RegisterOrUnregisterHotkeys()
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

            if (_quickComposeHotkeyRegistered)
            {
                NativeMethods.UnregisterHotKey(_msgWindow.Handle, QuickComposeHotkeyId);
                _quickComposeHotkeyRegistered = false;
            }
            if (_config.QuickComposeEnabled && _config.QuickComposeKey > 0)
            {
                int qmods = _config.QuickComposeModifiers | NativeMethods.MOD_NOREPEAT;
                bool qok = NativeMethods.RegisterHotKey(_msgWindow.Handle, QuickComposeHotkeyId, qmods, (uint)_config.QuickComposeKey);
                _quickComposeHotkeyRegistered = qok;
                if (!qok)
                {
                    ShowToast("快写条热键 " + AppConfig.FormatHotkey(_config.QuickComposeModifiers, _config.QuickComposeKey) + " 已被占用，请在设置中更换");
                }
            }
        }

        private void OnFloatingHorizontalDragged(double barX)
        {
            _config.BarX = barX;
            _config.Save();
        }

        private void OnTargetChanged(TrackedTarget target)
        {
            if (_disposed) return;
            try
            {
                _msgWindowHandleInvoke(delegate
                {
                    if (_disposed) return;
                    _currentTarget = target;
                    if (target != null && target.Visible && target.ForegroundHwnd != IntPtr.Zero)
                    {
                        if (target.IsOwnDraftBox)
                        {
                            _lastTargetWasOwnDraft = true;
                        }
                        else if (!NativeMethods.IsOwnProcessWindow(target.ForegroundHwnd))
                        {
                            _lastExternalTargetHwnd = target.ForegroundHwnd;
                            _lastTargetWasOwnDraft = false;
                        }
                    }
                    UpdateOwnHandles();

                    if (!_config.ShowFloatingButton)
                    {
                        _floatingBtn.HideQuietly();
                        return;
                    }

                    if (target != null && target.Visible && !target.AnchorRect.IsEmpty)
                    {
                        _floatingBtn.ShowOnTrack(target.AnchorRect, _config.BarX);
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
            SettingsForm form = EnsureSettingsForm();
            form.LoadConfigIntoUi();
            if (!form.Visible)
            {
                form.Show();
            }
            if (form.WindowState == FormWindowState.Minimized)
            {
                form.WindowState = FormWindowState.Normal;
            }
            form.Activate();
            UpdateOwnHandles();
        }

        private void ShowQuickComposeWindow()
        {
            if (_disposed) return;
            QuickComposeForm qc = EnsureQuickComposeForm();
            qc.ShowAndFocus();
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

            bool isUndo = string.Equals(source, "undo", StringComparison.Ordinal);
            bool isRedo = string.Equals(source, "redo", StringComparison.Ordinal);

            if (!isUndo && !isRedo && string.IsNullOrEmpty(_config.ApiKey))
            {
                ShowToast("请先填写并保存 API Key");
                ShowSettingsWindow();
                return;
            }

            IntPtr menuTarget = _floatingBtn.MenuTargetHwnd;
            _floatingBtn.ClearMenuTarget();
            IntPtr fg = NativeMethods.GetForegroundWindow();

            bool ownSettingsOpen = _settingsForm != null && !_settingsForm.IsDisposed && _settingsForm.Visible && _settingsForm.IsHandleCreated;
            bool isOwnDraft = ownSettingsOpen && (
                (fg == _settingsForm.Handle && _settingsForm.DraftTextBox.Focused)
                || (_currentTarget != null && _currentTarget.IsOwnDraftBox && _settingsForm.DraftTextBox.Focused)
                || ((isUndo || isRedo) && (menuTarget == _settingsForm.Handle
                    || (_lastTargetWasOwnDraft && NativeMethods.IsOwnProcessWindow(fg)))));

            if (isOwnDraft)
            {
                DiagLog.Write("trigger src=" + source + " route=own-draft");
                if (!_settingsForm.DraftTextBox.Focused)
                {
                    _settingsForm.Activate();
                    _settingsForm.DraftTextBox.Focus();
                    await Task.Delay(30);
                }
                await RewriteOwnDraftBoxAsync(isUndo, isRedo);
                return;
            }

            Func<IntPtr, bool> isValidExternal = delegate(IntPtr h)
            {
                return h != IntPtr.Zero
                    && NativeMethods.IsWindow(h)
                    && NativeMethods.IsWindowVisible(h)
                    && !NativeMethods.IsOwnProcessWindow(h);
            };
            IntPtr trackedHwnd = _currentTarget != null ? _currentTarget.ForegroundHwnd : IntPtr.Zero;
            IntPtr target = Program.ResolveExternalTargetHwnd(fg, menuTarget, trackedHwnd, _lastExternalTargetHwnd, isValidExternal);
            if (target == IntPtr.Zero)
            {
                DiagLog.Write("trigger src=" + source + " abort=no-fg");
                ShowToast("未找到目标输入框，请先点击聊天窗口");
                return;
            }

            if (fg != target)
            {
                NativeMethods.SetForegroundWindow(target);
                for (int i = 0; i < 16; i++)
                {
                    if (NativeMethods.GetForegroundWindow() == target) break;
                    await Task.Delay(15);
                }
                uint targetPid;
                NativeMethods.GetWindowThreadProcessId(target, out targetPid);
                string targetProc = EditorTracker.GetProcessNameCached(targetPid);
                bool slowQt = string.Equals(targetProc, "Weixin", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(targetProc, "WeChat", StringComparison.OrdinalIgnoreCase);
                await Task.Delay(slowQt ? 110 : 45);
                DiagLog.Write("restore-fg src=" + source + " cls=" + NativeMethods.GetWindowClassName(target)
                    + " ok=" + (NativeMethods.GetForegroundWindow() == target ? "1" : "0"));
                fg = target;
            }

            string fgCls = NativeMethods.GetWindowClassName(fg);
            DiagLog.Write("trigger src=" + source + " fgCls=" + fgCls);

            // Zero-injection game guard: never call SendInput on games; open standalone QuickCompose bar instead.
            if (EditorTracker.IsForegroundGameBlocked(fg, _config.PauseInFullscreenGame))
            {
                DiagLog.Write("trigger src=" + source + " route=game-quick-compose");
                ShowQuickComposeWindow();
                ShowToast("检测到游戏窗口，已启用安全快写条（只写剪贴板）");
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
                    delegate(string msg) { ShowToast(msg); }, isUndo, isRedo, null);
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

        private async Task RewriteOwnDraftBoxAsync(bool undo, bool redo)
        {
            if (_settingsForm == null || _settingsForm.IsDisposed) return;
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
                Expansion.Change change = await _draftSession.PrepareAsync(_config, tb.Handle, trimmed, undo, redo, _activeCts.Token);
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
                ShowToast(undo ? "已回退上一版" : (redo ? "已反悔恢复（第" + change.After.Round + "轮）" : "第" + change.After.Round + "轮 · " + rewritten.Length + "字"));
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
            if (_quickComposeHotkeyRegistered)
            {
                NativeMethods.UnregisterHotKey(_msgWindow.Handle, QuickComposeHotkeyId);
                _quickComposeHotkeyRegistered = false;
            }
            _tracker.UninstallHooks();
            _tracker.Stop();
            _tracker.Dispose();
            _tray.Visible = false;
            _tray.Dispose();
            _floatingBtn.Dispose();
            _toast.Dispose();
            if (_quickComposeForm != null && !_quickComposeForm.IsDisposed)
            {
                _quickComposeForm.AllowClose = true;
                _quickComposeForm.Close();
                _quickComposeForm.Dispose();
            }
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.AllowClose = true;
                _settingsForm.Close();
                _settingsForm.Dispose();
            }
            _msgWindow.Dispose();
            _uiInvoker.Dispose();
            ExitThread();
        }
    }
}
