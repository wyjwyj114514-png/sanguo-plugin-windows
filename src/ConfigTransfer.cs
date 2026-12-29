using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SanguoPlugin
{
    internal sealed class ApiPreset
    {
        public string Name { get; private set; }
        public string ApiUrl { get; private set; }
        public string Model { get; private set; }

        public ApiPreset(string name, string apiUrl, string model)
        {
            Name = name;
            ApiUrl = apiUrl;
            Model = model;
        }

        public override string ToString()
        {
            return Name + "（" + Model + "）";
        }
    }

    internal sealed class ImportedConfig
    {
        public string ApiUrl { get; set; }
        public string Model { get; set; }
        public string ApiKey { get; set; }
        public bool HasApiKey { get; set; }
    }

    internal static class ConfigTransfer
    {
        public const string Prefix = "SANGUO1:";

        public static readonly ApiPreset[] ApiPresets = new ApiPreset[]
        {
            new ApiPreset("DeepSeek 官方", "https://api.deepseek.com/chat/completions", "deepseek-flash"),
            new ApiPreset("硅基流动 (SiliconFlow)", "https://api.siliconflow.cn/v1/chat/completions", "deepseek-ai/DeepSeek-V3"),
            new ApiPreset("火山方舟 / 豆包", "https://ark.cn-beijing.volces.com/api/v3/chat/completions", "doubao-seed-1-6-flash-250615"),
            new ApiPreset("智谱 BigModel", "https://open.bigmodel.cn/api/paas/v4/chat/completions", "glm-4-flash"),
            new ApiPreset("通义千问 (DashScope)", "https://dashscope.aliyuncs.com/compatible-mode/v1/chat/completions", "qwen-turbo"),
            new ApiPreset("月之暗面 (Kimi)", "https://api.moonshot.cn/v1/chat/completions", "moonshot-v1-8k"),
            new ApiPreset("OpenAI 官方", "https://api.openai.com/v1/chat/completions", "gpt-4o-mini")
        };

        public static string ExportConfig(AppConfig cfg, bool includeKey)
        {
            if (cfg == null) throw new ArgumentNullException("cfg");
            return ExportConfig(cfg.ApiUrl, cfg.Model, cfg.ApiKey, includeKey);
        }

        public static string ExportConfig(string apiUrl, string model, string apiKey, bool includeKey)
        {
            string url = (apiUrl ?? string.Empty).Trim();
            if (url.Length == 0) url = AppConfig.DefaultApiUrl;
            string normalizedModel = AppConfig.EffectiveModel(url, model);

            Dictionary<string, object> obj = new Dictionary<string, object>();
            obj["v"] = 1;
            obj["apiUrl"] = url;
            obj["model"] = normalizedModel;
            string key = (apiKey ?? string.Empty).Trim();
            if (includeKey && key.Length > 0)
            {
                obj["apiKey"] = key;
            }

            JavaScriptSerializer ser = new JavaScriptSerializer();
            string json = ser.Serialize(obj);
            string encoded = Base64UrlEncode(Encoding.UTF8.GetBytes(json));
            return Prefix + encoded;
        }

        public static ImportedConfig ImportConfig(string raw)
        {
            string cleaned = UnwrapInput(raw);
            if (cleaned.Length == 0)
            {
                throw new ArgumentException("配置内容为空，请粘贴 SANGUO1: 配置串或 JSON 配置");
            }

            string jsonText;
            if (cleaned.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            {
                string payload = Regex.Replace(cleaned.Substring(Prefix.Length), @"\s+", string.Empty);
                if (payload.Length == 0)
                {
                    throw new ArgumentException("配置串内容为空");
                }
                jsonText = DecodeFlexibleBase64(payload);
            }
            else if (cleaned.StartsWith("{", StringComparison.Ordinal))
            {
                jsonText = cleaned;
            }
            else
            {
                throw new ArgumentException("无法识别的配置格式，请使用 SANGUO1: 开头的配置串或 JSON 对象");
            }

            Dictionary<string, object> map;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                map = ser.Deserialize<Dictionary<string, object>>(jsonText);
            }
            catch (Exception ex)
            {
                throw new ArgumentException("配置 JSON 解析失败：" + ex.Message);
            }

            if (map == null)
            {
                throw new ArgumentException("配置 JSON 内容无效");
            }

            string rawUrl = FirstNonBlank(map, new string[] { "apiUrl", "api_url", "ApiUrl", "baseUrl" });
            if (rawUrl == null)
            {
                throw new ArgumentException("配置中缺少有效的 apiUrl 字段");
            }

            Uri uri;
            if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                || string.IsNullOrEmpty(uri.Host))
            {
                throw new ArgumentException("API 接口地址必须以 http:// 或 https:// 开头");
            }

            string rawModel = FirstNonBlank(map, new string[] { "model", "Model" });
            string model = AppConfig.EffectiveModel(rawUrl, rawModel);
            string rawKey = FirstNonBlank(map, new string[] { "apiKey", "api_key", "ApiKey" });

            ImportedConfig result = new ImportedConfig();
            result.ApiUrl = rawUrl;
            result.Model = model;
            result.ApiKey = rawKey;
            result.HasApiKey = rawKey != null;
            return result;
        }

        private static string UnwrapInput(string raw)
        {
            string cur = (raw ?? string.Empty).Trim();
            if (cur.StartsWith("```", StringComparison.Ordinal) && cur.EndsWith("```", StringComparison.Ordinal) && cur.Length >= 6)
            {
                int nl = cur.IndexOf('\n');
                int end = cur.Length - 3;
                if (nl >= 0 && nl < end)
                {
                    cur = cur.Substring(nl + 1, end - nl - 1).Trim();
                }
                else
                {
                    cur = cur.Substring(3, end - 3).Trim();
                }
            }
            if (cur.Length >= 2)
            {
                char first = cur[0];
                char last = cur[cur.Length - 1];
                if ((first == '"' && last == '"') || (first == '\'' && last == '\''))
                {
                    string inner = cur.Substring(1, cur.Length - 2).Trim();
                    if (inner.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) || inner.StartsWith("{", StringComparison.Ordinal))
                    {
                        cur = inner;
                    }
                }
            }
            return cur;
        }

        private static string Base64UrlEncode(byte[] bytes)
        {
            return Convert.ToBase64String(bytes)
                .Replace('+', '-')
                .Replace('/', '_')
                .TrimEnd('=');
        }

        private static string DecodeFlexibleBase64(string input)
        {
            string normalized = input.Replace('-', '+').Replace('_', '/');
            int mod = normalized.Length % 4;
            if (mod > 0)
            {
                normalized = normalized + new string('=', 4 - mod);
            }
            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(normalized);
            }
            catch (FormatException)
            {
                throw new ArgumentException("配置串 Base64 解码失败，请确认是否完整复制");
            }
            return Encoding.UTF8.GetString(bytes);
        }

        private static string FirstNonBlank(Dictionary<string, object> map, string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                object val;
                if (map.TryGetValue(keys[i], out val) && val != null)
                {
                    string s = val.ToString().Trim();
                    if (s.Length > 0) return s;
                }
            }
            return null;
        }
    }
}
