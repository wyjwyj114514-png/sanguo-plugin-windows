using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SanguoPlugin
{
    internal class AppConfig
    {
        public const string DefaultApiUrl = "https://api.deepseek.com/chat/completions";
        public const string DefaultModel = "deepseek-flash";
        public const string AppVersion = "1.10.1";
        public const string AutoStartValueName = "SanguoPluginWindows";
        public const double DefaultBarX = 0.85;

        public string ApiUrl { get; set; }
        public string ApiKey { get; set; }
        public string Model { get; set; }
        public int HotkeyModifiers { get; set; }
        public int HotkeyKey { get; set; }
        public bool HotkeyEnabled { get; set; }
        public bool ShowFloatingButton { get; set; }
        public double BarX { get; set; }
        public string AnchorMode { get; set; }
        public int FollowOffsetX { get; set; }
        public int FollowOffsetY { get; set; }
        public int PinnedX { get; set; }
        public int PinnedY { get; set; }
        public bool AutoStart { get; set; }
        public List<string> CustomSupportedApps { get; set; }
        public int QuickComposeModifiers { get; set; }
        public int QuickComposeKey { get; set; }
        public bool QuickComposeEnabled { get; set; }
        public bool PauseInFullscreenGame { get; set; }

        public AppConfig()
        {
            ApiUrl = DefaultApiUrl;
            ApiKey = string.Empty;
            Model = DefaultModel;
            HotkeyModifiers = NativeMethods.MOD_ALT;
            HotkeyKey = (int)Keys.Q;
            HotkeyEnabled = true;
            ShowFloatingButton = true;
            BarX = DefaultBarX;
            AnchorMode = "FollowInput";
            FollowOffsetX = 12;
            FollowOffsetY = -42;
            PinnedX = -1;
            PinnedY = -1;
            AutoStart = false;
            CustomSupportedApps = new List<string>();
            QuickComposeModifiers = NativeMethods.MOD_ALT | NativeMethods.MOD_SHIFT;
            QuickComposeKey = (int)Keys.Q;
            QuickComposeEnabled = true;
            PauseInFullscreenGame = true;
        }

        // Exact parity with Android Endpoint.kt: migrate legacy official DeepSeek default only.
        public static string EffectiveModel(string url, string model)
        {
            string trimmedUrl = (url ?? string.Empty).Trim().TrimEnd('/');
            string name = (model ?? string.Empty).Trim();
            bool official = string.Equals(trimmedUrl, DefaultApiUrl, StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmedUrl, "https://api.deepseek.com/v1/chat/completions", StringComparison.OrdinalIgnoreCase);

            if (official && (name.Length == 0 || string.Equals(name, "deepseek-chat", StringComparison.Ordinal)))
            {
                return DefaultModel;
            }
            if (name.Length == 0)
            {
                return "deepseek-chat";
            }
            return name;
        }

        public static string GetConfigPath()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string portable = Path.Combine(baseDir, "sanguo.config.json");
            if (File.Exists(portable))
            {
                return portable;
            }
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "SanguoPlugin", "config.json");
        }

        public static AppConfig Load()
        {
            return LoadFrom(GetConfigPath());
        }

        public static AppConfig LoadFrom(string path)
        {
            AppConfig cfg = new AppConfig();
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    AppConfig parsed = ser.Deserialize<AppConfig>(json);
                    if (parsed != null)
                    {
                        cfg = parsed;
                    }
                }
            }
            catch
            {
                cfg = new AppConfig();
            }
            cfg.Normalize();
            return cfg;
        }

        public void Normalize()
        {
            ApiUrl = (ApiUrl ?? string.Empty).Trim();
            if (ApiUrl.Length == 0)
            {
                ApiUrl = DefaultApiUrl;
            }
            ApiKey = (ApiKey ?? string.Empty).Trim();
            Model = EffectiveModel(ApiUrl, Model);
            if (!string.Equals(AnchorMode, "Pinned", StringComparison.OrdinalIgnoreCase))
            {
                AnchorMode = "FollowInput";
            }
            else
            {
                AnchorMode = "Pinned";
            }
            if (HotkeyKey < 0)
            {
                HotkeyKey = 0;
            }
            if (double.IsNaN(BarX) || double.IsInfinity(BarX)) BarX = DefaultBarX;
            else if (BarX < 0.0) BarX = 0.0;
            else if (BarX > 1.0) BarX = 1.0;
            if (FollowOffsetX < -120 || FollowOffsetX > 120) FollowOffsetX = 12;
            if (FollowOffsetY < -100 || FollowOffsetY > 100) FollowOffsetY = -42;
            HotkeyModifiers = HotkeyModifiers & (NativeMethods.MOD_ALT | NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_WIN);
            if (QuickComposeKey < 0)
            {
                QuickComposeKey = 0;
            }
            QuickComposeModifiers = QuickComposeModifiers & (NativeMethods.MOD_ALT | NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_WIN);

            List<string> cleanedApps = new List<string>();
            if (CustomSupportedApps != null)
            {
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < CustomSupportedApps.Count; i++)
                {
                    string norm = NormalizeProcessName(CustomSupportedApps[i]);
                    if (norm.Length > 0 && seen.Add(norm))
                    {
                        cleanedApps.Add(norm);
                    }
                }
            }
            CustomSupportedApps = cleanedApps;
        }

        public static string NormalizeProcessName(string name)
        {
            string s = (name ?? string.Empty).Trim();
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(0, s.Length - 4).Trim();
            }
            return s;
        }

        public bool IsCustomAppSupported(string processName)
        {
            string norm = NormalizeProcessName(processName);
            if (norm.Length == 0 || CustomSupportedApps == null) return false;
            for (int i = 0; i < CustomSupportedApps.Count; i++)
            {
                if (string.Equals(CustomSupportedApps[i], norm, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public bool ToggleCustomSupportedApp(string processName)
        {
            string norm = NormalizeProcessName(processName);
            if (norm.Length == 0) return false;
            if (CustomSupportedApps == null)
            {
                CustomSupportedApps = new List<string>();
            }
            for (int i = 0; i < CustomSupportedApps.Count; i++)
            {
                if (string.Equals(CustomSupportedApps[i], norm, StringComparison.OrdinalIgnoreCase))
                {
                    CustomSupportedApps.RemoveAt(i);
                    return false;
                }
            }
            CustomSupportedApps.Add(norm);
            return true;
        }

        public void Save()
        {
            SaveTo(GetConfigPath());
        }

        public void SaveTo(string path)
        {
            Normalize();
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            JavaScriptSerializer ser = new JavaScriptSerializer();
            string json = FormatJson(ser.Serialize(this));
            File.WriteAllText(path, json, new UTF8Encoding(false));
        }

        public static string FormatHotkey(int mods, int key)
        {
            if (key <= 0) return "未设置";
            StringBuilder sb = new StringBuilder();
            if ((mods & NativeMethods.MOD_CONTROL) != 0) sb.Append("Ctrl + ");
            if ((mods & NativeMethods.MOD_ALT) != 0) sb.Append("Alt + ");
            if ((mods & NativeMethods.MOD_SHIFT) != 0) sb.Append("Shift + ");
            if ((mods & NativeMethods.MOD_WIN) != 0) sb.Append("Win + ");
            Keys k = (Keys)key;
            sb.Append(FormatKeyName(k));
            return sb.ToString();
        }

        private static string FormatKeyName(Keys k)
        {
            switch (k)
            {
                case Keys.Oemtilde: return "`";
                case Keys.OemMinus: return "-";
                case Keys.Oemplus: return "=";
                case Keys.OemOpenBrackets: return "[";
                case Keys.OemCloseBrackets: return "]";
                case Keys.OemSemicolon: return ";";
                case Keys.OemQuotes: return "'";
                case Keys.Oemcomma: return ",";
                case Keys.OemPeriod: return ".";
                case Keys.OemQuestion: return "/";
                case Keys.OemBackslash:
                case Keys.OemPipe: return "\\";
                case Keys.Return: return "Enter";
                default: return k.ToString();
            }
        }

        public static void ApplyAutoStart(bool enabled)
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (rk == null) return;
                    if (enabled)
                    {
                        string exe = Application.ExecutablePath;
                        rk.SetValue(AutoStartValueName, "\"" + exe + "\"");
                    }
                    else
                    {
                        rk.DeleteValue(AutoStartValueName, false);
                    }
                }
            }
            catch
            {
            }
        }

        private static string FormatJson(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;
            StringBuilder sb = new StringBuilder(raw.Length + 64);
            bool inString = false;
            bool escaped = false;
            int indent = 0;

            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (escaped)
                {
                    sb.Append(ch);
                    escaped = false;
                    continue;
                }
                if (ch == '\\' && inString)
                {
                    sb.Append(ch);
                    escaped = true;
                    continue;
                }
                if (ch == '"')
                {
                    inString = !inString;
                    sb.Append(ch);
                    continue;
                }
                if (inString)
                {
                    sb.Append(ch);
                    continue;
                }
                if (ch == '{' || ch == '[')
                {
                    sb.Append(ch);
                    sb.Append(Environment.NewLine);
                    indent++;
                    sb.Append(new string(' ', indent * 2));
                }
                else if (ch == '}' || ch == ']')
                {
                    sb.Append(Environment.NewLine);
                    if (indent > 0) indent--;
                    sb.Append(new string(' ', indent * 2));
                    sb.Append(ch);
                }
                else if (ch == ',')
                {
                    sb.Append(ch);
                    sb.Append(Environment.NewLine);
                    sb.Append(new string(' ', indent * 2));
                }
                else if (ch == ':')
                {
                    sb.Append(": ");
                }
                else
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString();
        }
    }

    internal static class DiagLog
    {
        private static readonly object Sync = new object();
        private const long MaxBytes = 64 * 1024;
        public static volatile bool Enabled = true;

        public static string GetLogPath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "SanguoPlugin", "debug.log");
        }

        // Write non-sensitive diagnostic events only. Never log API keys or user text.
        public static void Write(string message)
        {
            if (!Enabled || string.IsNullOrEmpty(message)) return;
            try
            {
                lock (Sync)
                {
                    string path = GetLogPath();
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }
                    if (File.Exists(path))
                    {
                        FileInfo fi = new FileInfo(path);
                        if (fi.Length > MaxBytes)
                        {
                            string oldPath = path + ".old";
                            if (File.Exists(oldPath)) File.Delete(oldPath);
                            File.Move(path, oldPath);
                        }
                    }
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " | " + message + Environment.NewLine;
                    File.AppendAllText(path, line, new UTF8Encoding(false));
                }
            }
            catch
            {
            }
        }
    }
}
