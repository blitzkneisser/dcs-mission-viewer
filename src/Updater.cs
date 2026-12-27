// Settings, DCS path detection and update check for the app (manifest.json of the latest release, SHA256).
// Same code as in MissionScripting Manager; fixes belong into both.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace MissionViewer
{
    // ---- settings.ini next to the exe: simple key=value lines, unknown keys are kept
    public class Settings
    {
        readonly string path;
        readonly List<string> lines = new List<string>();
        public Settings(string path)
        {
            this.path = path;
            try { if (File.Exists(path)) lines.AddRange(File.ReadAllLines(path, Encoding.UTF8)); } catch { }
            if (lines.Count == 0) lines.Add("[MissionViewer]");
        }
        public string Get(string key, string def)
        {
            foreach (string l in lines)
                if (l.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) { string v = l.Substring(key.Length + 1).Trim(); return v.Length > 0 ? v : def; }
            return def;
        }
        public bool GetBool(string key, bool def)
        {
            string v = Get(key, def ? "true" : "false").ToLowerInvariant();
            return v == "true" || v == "1" || v == "yes" || v == "on";
        }
        public void Set(string key, string value)
        {
            for (int i = 0; i < lines.Count; i++)
                if (lines[i].StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) { lines[i] = key + "=" + value; return; }
            lines.Add(key + "=" + value);
        }
        public void Save()
        {
            try { File.WriteAllText(path, string.Join("\r\n", lines.ToArray()) + "\r\n", new UTF8Encoding(false)); } catch { }
        }
    }

    // ---- find the DCS World folder without a hard-coded path
    public static class DcsLocator
    {
        public static string Find()
        {
            foreach (string dir in Candidates())
            {
                try
                {
                    if (IsDcs(dir)) return dir;
                }
                catch { }
            }
            return "";
        }

        public static bool IsDcs(string dir) { return !string.IsNullOrEmpty(dir) && Directory.Exists(Path.Combine(dir, "Mods", "terrains")); }

        static IEnumerable<string> Candidates()
        {
            List<string> c = new List<string>();
            foreach (string k in new string[] { @"Software\Eagle Dynamics\DCS World", @"Software\Eagle Dynamics\DCS World OpenBeta", @"Software\Eagle Dynamics\DCS World Server" })
                foreach (RegistryKey root in new RegistryKey[] { Registry.CurrentUser, Registry.LocalMachine })
                    try { using (RegistryKey rk = root.OpenSubKey(k)) if (rk != null) { object v = rk.GetValue("Path"); if (v != null) c.Add(v.ToString()); } } catch { }
            // Steam: default library and the ones listed in libraryfolders.vdf
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                    if (rk != null && rk.GetValue("SteamPath") != null)
                    {
                        string steam = rk.GetValue("SteamPath").ToString().Replace('/', '\\');
                        c.Add(Path.Combine(steam, @"steamapps\common\DCSWorld"));
                        string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
                        if (File.Exists(vdf))
                            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                                c.Add(Path.Combine(m.Groups[1].Value.Replace("\\\\", "\\"), @"steamapps\common\DCSWorld"));
                    }
            }
            catch { }
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try { if (d.DriveType != DriveType.Fixed || !d.IsReady) continue; } catch { continue; }
                string r = d.RootDirectory.FullName;
                foreach (string sub in new string[] { @"Program Files\Eagle Dynamics\DCS World", @"Program Files\Eagle Dynamics\DCS World OpenBeta",
                                                      @"DCS World", @"DCS World OpenBeta", @"Games\DCS World", @"Spiele\DCS World", @"Eagle Dynamics\DCS World" })
                    c.Add(Path.Combine(r, sub));
            }
            return c;
        }
    }

    public static class Log
    {
        public static string FilePath;
        public static void Write(string msg)
        {
            try
            {
                if (FilePath == null) return;
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 200000) File.Delete(FilePath);
                File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + "\r\n");
            }
            catch { }
        }
    }

    public static class Http
    {
        // TLS 1.2, and 1.3 where Windows has it (11 and later): the satellite server offers no 1.2 cipher that Windows knows.
        static Http()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            try
            {
                int build; string v = Convert.ToString(Microsoft.Win32.Registry.GetValue("HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion", "CurrentBuildNumber", ""));
                if (int.TryParse(v, out build) && build >= 20348) ServicePointManager.SecurityProtocol |= (SecurityProtocolType)12288;
            }
            catch { }
        }

        public static readonly string UserAgent = "DCSMissionViewer/" + AppInfo.Version + " (+https://github.com/" + AppInfo.Repo + ")";
        static WebClient Client()
        {
            WebClient w = new WebClient();
            w.Headers[HttpRequestHeader.UserAgent] = UserAgent;
            w.Encoding = Encoding.UTF8;
            return w;
        }
        public static string GetString(string url) { using (WebClient w = Client()) return w.DownloadString(url); }
        public static byte[] GetBytes(string url) { using (WebClient w = Client()) return w.DownloadData(url); }
    }

    public static class Hash
    {
        public static string Sha256(byte[] data)
        {
            using (SHA256 s = SHA256.Create()) return Hex(s.ComputeHash(data));
        }
        static string Hex(byte[] b) { StringBuilder sb = new StringBuilder(); foreach (byte x in b) sb.Append(x.ToString("x2")); return sb.ToString(); }
        public static bool Matches(byte[] data, string expectedSha256)
        {
            return !string.IsNullOrEmpty(expectedSha256) && string.Equals(Sha256(data), expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }

    // ---- app update via manifest.json
    public class Manifest
    {
        public string Version, ExeUrl, ExeSha256, SetupUrl, SetupSha256, Notes;

        public static Manifest Parse(string json)
        {
            Dictionary<string, object> d = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
            Manifest m = new Manifest();
            m.Version = Str(d, "version");
            Dictionary<string, object> exe = d.ContainsKey("exe") ? d["exe"] as Dictionary<string, object> : null;
            Dictionary<string, object> setup = d.ContainsKey("setup") ? d["setup"] as Dictionary<string, object> : null;
            if (exe != null) { m.ExeUrl = Str(exe, "url"); m.ExeSha256 = Str(exe, "sha256"); }
            if (setup != null) { m.SetupUrl = Str(setup, "url"); m.SetupSha256 = Str(setup, "sha256"); }
            m.Notes = Str(d, "notes");
            return m;
        }
        static string Str(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? v.ToString() : null; }

        public static bool IsNewer(string remote, string local)
        {
            Version r, l;
            if (!System.Version.TryParse((remote ?? "").TrimStart('v', 'V'), out r)) return false;
            if (!System.Version.TryParse((local ?? "").TrimStart('v', 'V'), out l)) return true;
            return r > l;
        }
    }

    public static class SelfUpdate
    {
        // Downloads the new exe, checks SHA256, swaps it in (a running exe can be renamed) and returns the path to start.
        public static string Install(Manifest m, string exePath)
        {
            byte[] data = Http.GetBytes(m.ExeUrl);
            if (!Hash.Matches(data, m.ExeSha256))
                throw new Exception("The download does not match the SHA256 in manifest.json. Nothing was changed.");
            string dir = Path.GetDirectoryName(exePath);
            string fresh = exePath + ".new", old = exePath + ".old";
            File.WriteAllBytes(fresh, data);
            if (File.Exists(old)) File.Delete(old);
            File.Move(exePath, old);
            try { File.Move(fresh, exePath); }
            catch { File.Move(old, exePath); throw; }
            return exePath;
        }

        public static void CleanupOld(string exePath)
        {
            try { if (File.Exists(exePath + ".old")) File.Delete(exePath + ".old"); } catch { }
            try { if (File.Exists(exePath + ".new")) File.Delete(exePath + ".new"); } catch { }
        }
    }
}
