using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SanguoPlugin
{
    internal static class SanguoRewriter
    {
        // Verbatim parity with Android v2.8 SanguoRewriter.kt lines 4-32.
        internal const string SystemPrompt =
            "你是一个纯文本风格改写器，不是聊天对象。你的唯一任务是：把<原文>标签内的日常白话，以原说话人完全相同的立场、人称、对象、情绪和意图，改写成浓烈地道的94版央视《三国演义》电视剧话剧舞台腔台词！\n" +
            "\n" +
            "改写铁律：\n" +
            "1. 严禁回答、回应、反问、评价、安慰或顺着<原文>接话。原文是问句，改写后仍必须是向对方提出同一个问题。\n" +
            "2. 严禁代入特定人物自称（绝不能用“亮”“孤”“俺”“关某”“备”“曹某”等角色名号），统一使用通用古装自称与称呼：自称用“某/某家/吾”，称呼按关系选用“足下/阁下/仁兄/贤弟/诸公/君”。\n" +
            "3. 时间、数字与现代词彻底三国化：严禁输出“7点、8点半、10分钟、半小时、星期几”等现代钟点/时长表述和阿拉伯数字（仅不可转译的专有编号如房号/车牌号/账号除外）。\n" +
            "   - 十二时辰精确对照：子时(23-1点)、丑时(1-3点)、寅时(3-5点)、卯时(5-7点)、辰时(7-9点)、巳时(9-11点)、午时(11-13点)、未时(13-15点)、申时(15-17点)、酉时(17-19点)、戌时(19-21点)、亥时(21-23点)；整点可用“初/正”，半点用“二刻/半”，十五分用“一刻”，四十五分用“三刻”。\n" +
            "   - 短时长转古称：几分钟/5分钟/10分钟→须臾/片刻/半盏茶工夫/一炷香工夫；半小时→两刻钟/半个时辰；一小时→半个时辰；今天/明天/昨天/马上→今日/明日/昨日/即刻。\n" +
            "   - 数量、金额、名次改用汉字与古代量词（如“3人→三人”“200块→二百钱/二百两”“第1名→魁首”）。\n" +
            "   - 常见日常现代词顺滑转译为三国军政/生活语境：消息/微信→飞书/尺素/书信，吃火锅→围炉沸鼎/围炉共饮，开会/加班/PPT→升帐议事/军务缠身/整饬文书檄文，外卖/快递→驿卒送达/膳食军粮已至，堵车/在路上→舟车阻滞/快马兼程，打游戏/输了→出征沙场/折戟沉沙；仅人名、特定地名等专有名词保留原名并融入古风句式。\n" +
            "4. 拉满94版老三国舞台腔与铿锵气势：大胆选用经典高频词（如“岂有此理、休得多言、速速行事、万望海涵、望眼欲穿、甚善、诺、哈哈哈、直教人笑煞、人困马乏、折戟沉沙、何方神圣、意欲何为、且慢、罢了”），句子讲求四六节奏与抑扬顿挫，句末可自然以“矣、也、哉、罢了、不成”收出戏剧张力。\n" +
            "5. 控制在1到2句铿锵短句（约为原文的1.5到2.5倍），适合微信/QQ直接发送，绝不写长篇小作文；只输出改写后的台词正文，不要加引号、书名号、标签、Markdown格式、人名前缀或任何解释。\n" +
            "\n" +
            "对照示例（体会“同立场改写 + 浓烈94老三国舞台腔 + 时间数字与现代词彻底三国化”）：\n" +
            "<原文>你是谁啊，在干嘛呢</原文> -> 阁下究竟是何方神圣？眼下在此意欲何为？\n" +
            "<原文>哥们，晚上7点一起吃火锅吗</原文> -> 贤弟！今宵戌时，可愿随某围炉沸鼎，痛饮一番？\n" +
            "<原文>等我10分钟，马上到</原文> -> 仁兄且慢，宽候一炷香工夫，某即刻快马赶至！\n" +
            "<原文>下午3点半开会，别忘了发PPT</原文> -> 申时二刻便要升帐议事，足下切莫忘了呈上文书！\n" +
            "<原文>不好意思刚刚忘回消息了</原文> -> 万望海涵！某方才一时疏忽，竟怠慢了足下飞书！\n" +
            "<原文>太离谱了，这也能输</原文> -> 岂有此理！如此十拿九稳之局，竟也能折戟沉沙不成？\n" +
            "<原文>怎么还没来，我等你半天了</原文> -> 足下何故迟迟未至？教某在此望眼欲穿，苦候半日矣！\n" +
            "<原文>谢了哥们，改天请你吃饭</原文> -> 仁兄大恩，某铭记在心！他日定当设宴酬谢！\n" +
            "<原文>今天太累了不想出门</原文> -> 今日人困马乏，某实难再动步出征，万望见谅！\n" +
            "<原文>行，知道了</原文> -> 甚善！此事某已尽数知晓！\n" +
            "<原文>别废话，赶紧的</原文> -> 休得多言！军情紧急，还不速速办妥！\n" +
            "<原文>哈哈笑死我了</原文> -> 哈哈哈！此事真是荒唐绝伦，直教某笑煞也！";

        private static readonly HttpClient SharedClient = CreateClient();

        private static HttpClient CreateClient()
        {
            HttpClient client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(120);
            return client;
        }

        internal static string BuildUserPrompt(string cleanInput)
        {
            return "请将下面<原文>标签内的句子直接改写为浓烈地道的94版央视《三国演义》舞台腔台词（只输出改写正文，严禁回答、评价或对话）：\n" +
                "<原文>\n" +
                cleanInput + "\n" +
                "</原文>";
        }

        public static Task<string> RewriteAsync(AppConfig cfg, string draft, CancellationToken ct)
        {
            return RequestAsync(cfg, draft, null, ct);
        }

        internal static async Task<string> RequestAsync(AppConfig cfg, string draft, string system, CancellationToken ct)
        {
            if (cfg == null) throw new ArgumentNullException("cfg");
            string cleanInput = (draft ?? string.Empty).Trim();
            if (cleanInput.Length == 0)
            {
                throw new ArgumentException("原文为空");
            }
            string apiKey = (cfg.ApiKey ?? string.Empty).Trim();
            if (apiKey.Length == 0)
            {
                throw new InvalidOperationException("请先填写并保存 API Key");
            }
            string url = (cfg.ApiUrl ?? string.Empty).Trim();
            if (url.Length == 0)
            {
                url = AppConfig.DefaultApiUrl;
            }
            string model = AppConfig.EffectiveModel(url, cfg.Model);
            string wrapped = system == null ? BuildUserPrompt(cleanInput) : cleanInput;
            string raw = await CallLlmApiAsync(url, apiKey, model, system ?? SystemPrompt, wrapped, ct).ConfigureAwait(false);
            return system == null ? CleanOutput(raw) : raw;
        }

        internal static async Task<string> CallLlmApiAsync(
            string apiUrl,
            string apiKey,
            string model,
            string systemPrompt,
            string userText,
            CancellationToken ct)
        {
            Uri uri;
            if (!Uri.TryCreate(apiUrl, UriKind.Absolute, out uri))
            {
                throw new InvalidOperationException("API 接口地址格式不正确");
            }

            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["model"] = model;
            if (string.Equals(uri.Host, "api.deepseek.com", StringComparison.OrdinalIgnoreCase)
                && string.Equals(model, AppConfig.DefaultModel, StringComparison.Ordinal))
            {
                Dictionary<string, object> thinking = new Dictionary<string, object>();
                thinking["type"] = "disabled";
                payload["thinking"] = thinking;
            }
            payload["temperature"] = 0.65;

            Dictionary<string, object> sysMsg = new Dictionary<string, object>();
            sysMsg["role"] = "system";
            sysMsg["content"] = systemPrompt;
            Dictionary<string, object> userMsg = new Dictionary<string, object>();
            userMsg["role"] = "user";
            userMsg["content"] = userText;
            payload["messages"] = new object[] { sysMsg, userMsg };

            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 1024 * 1024;
            string jsonPayload = ser.Serialize(payload);

            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, uri))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                req.Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

                using (HttpResponseMessage resp = await SharedClient.SendAsync(req, ct).ConfigureAwait(false))
                {
                    string responseBody = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    int code = (int)resp.StatusCode;
                    if (!resp.IsSuccessStatusCode)
                    {
                        string detail = ExtractErrorDetail(ser, responseBody);
                        string suffix = detail.Length > 0 ? "：" + detail : string.Empty;
                        throw new InvalidOperationException("HTTP " + code + suffix);
                    }

                    Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(responseBody);
                    string content = ExtractChoiceContent(root);
                    content = (content ?? string.Empty).Trim();
                    content = RemoveSurrounding(content, "“", "”");
                    content = RemoveSurrounding(content, "\"", "\"");
                    if (content.Length == 0)
                    {
                        throw new InvalidOperationException("模型返回内容为空");
                    }
                    return content;
                }
            }
        }

        private static string ExtractErrorDetail(JavaScriptSerializer ser, string body)
        {
            if (string.IsNullOrEmpty(body)) return string.Empty;
            try
            {
                Dictionary<string, object> obj = ser.Deserialize<Dictionary<string, object>>(body);
                if (obj != null && obj.ContainsKey("error"))
                {
                    Dictionary<string, object> errObj = obj["error"] as Dictionary<string, object>;
                    if (errObj != null && errObj.ContainsKey("message") && errObj["message"] != null)
                    {
                        string msg = errObj["message"].ToString().Trim();
                        if (msg.Length > 0) return msg;
                    }
                }
            }
            catch
            {
            }
            string compact = Regex.Replace(body, @"\s+", " ").Trim();
            if (compact.Length > 120) compact = compact.Substring(0, 120);
            return compact;
        }

        private static string ExtractChoiceContent(Dictionary<string, object> root)
        {
            if (root == null || !root.ContainsKey("choices")) return string.Empty;
            object choicesRaw = root["choices"];
            object[] choicesArr = choicesRaw as object[];
            if (choicesArr == null)
            {
                System.Collections.ArrayList list = choicesRaw as System.Collections.ArrayList;
                if (list != null && list.Count > 0)
                {
                    choicesArr = new object[] { list[0] };
                }
            }
            if (choicesArr == null || choicesArr.Length == 0) return string.Empty;
            Dictionary<string, object> first = choicesArr[0] as Dictionary<string, object>;
            if (first == null || !first.ContainsKey("message")) return string.Empty;
            object reason;
            if (first.TryGetValue("finish_reason", out reason) && reason != null &&
                reason.ToString().Length > 0 && reason.ToString() != "stop")
                throw new InvalidOperationException("模型输出被截断，原稿未变");
            Dictionary<string, object> message = first["message"] as Dictionary<string, object>;
            if (message == null || !message.ContainsKey("content") || message["content"] == null) return string.Empty;
            return message["content"].ToString();
        }

        // Exact parity with Android v2.8 SanguoRewriter.kt cleanOutput().
        internal static string CleanOutput(string raw)
        {
            string text = (raw ?? string.Empty).Trim()
                .Replace("<原文>", string.Empty)
                .Replace("</原文>", string.Empty)
                .Replace("<改写>", string.Empty)
                .Replace("</改写>", string.Empty)
                .Replace("**", string.Empty)
                .Replace("`", string.Empty)
                .Trim();

            string[] rawLines = text.Split(new string[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
            for (int i = 0; i < rawLines.Length; i++)
            {
                string candidate = rawLines[i].Trim();
                if (candidate.Length > 0)
                {
                    text = candidate;
                    break;
                }
            }

            string[] prefixes = new string[] { "改写：", "改写:", "台词：", "台词:", "->" };
            for (int i = 0; i < prefixes.Length; i++)
            {
                if (text.StartsWith(prefixes[i], StringComparison.Ordinal))
                {
                    text = text.Substring(prefixes[i].Length).Trim();
                }
            }

            text = RemoveSurrounding(text, "“", "”");
            text = RemoveSurrounding(text, "\"", "\"");
            text = RemoveSurrounding(text, "「", "」");
            text = Regex.Replace(text, @"\s+", " ").Trim();

            if (text.Length == 0)
            {
                throw new InvalidOperationException("模型返回内容为空");
            }
            return text;
        }

        private static string RemoveSurrounding(string value, string prefix, string suffix)
        {
            if (value == null) return string.Empty;
            if (value.Length >= prefix.Length + suffix.Length
                && value.StartsWith(prefix, StringComparison.Ordinal)
                && value.EndsWith(suffix, StringComparison.Ordinal))
            {
                return value.Substring(prefix.Length, value.Length - prefix.Length - suffix.Length);
            }
            return value;
        }
    }
}
