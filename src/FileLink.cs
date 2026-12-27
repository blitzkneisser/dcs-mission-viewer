// Links .miz files with this app. Windows protects a choice the user has made once (UserChoice): that one is only changed by
// the user in the Windows settings, never by us. Without such a choice the entry of Link is enough.
// The same entries are made by installer\MissionViewer.iss: change both together.
using System;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace MissionViewer
{
    public static class FileLink
    {
        public const string ProgId = "DCSMissionViewer.miz", AppName = "DCS Mission Viewer";
        const string Choice = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.miz\";
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int AssocQueryString(int flags, int str, string assoc, string extra, StringBuilder result, ref int size);
        [DllImport("shell32.dll")] static extern void SHChangeNotify(int id, int flags, IntPtr a, IntPtr b);

        static string Query(int what) { try { StringBuilder b = new StringBuilder(2048); int n = b.Capacity; return AssocQueryString(0, what, ".miz", null, b, ref n) == 0 ? b.ToString() : ""; } catch { return ""; } }

        // Does a double-click on a .miz start this exe?
        public static bool IsLinked(string exe) { return string.Equals(Query(2), exe, StringComparison.OrdinalIgnoreCase); }                    // 2 = ASSOCSTR_EXECUTABLE

        public static bool HasUserChoice()
        {
            foreach (string k in new string[] { "UserChoice", "UserChoiceLatest" }) using (RegistryKey r = Registry.CurrentUser.OpenSubKey(Choice + k)) if (r != null) return true;
            return false;
        }

        // root: HKCU\Software (a test passes a key of its own). setDefault: also make it the program for .miz.
        public static void Register(RegistryKey root, string exe, bool setDefault)
        {
            string open = "\"" + exe + "\" \"%1\"", app = @"Classes\Applications\" + System.IO.Path.GetFileName(exe);
            Set(root, @"Classes\" + ProgId, "", "DCS mission"); Set(root, @"Classes\" + ProgId + @"\DefaultIcon", "", exe + ",0"); Set(root, @"Classes\" + ProgId + @"\shell\open\command", "", open);
            Set(root, @"Classes\.miz\OpenWithProgids", ProgId, ""); if (setDefault) Set(root, @"Classes\.miz", "", ProgId);
            Set(root, app, "FriendlyAppName", AppName); Set(root, app + @"\SupportedTypes", ".miz", ""); Set(root, app + @"\shell\open\command", "", open);
            Set(root, @"DCSMissionViewer\Capabilities", "ApplicationName", AppName); Set(root, @"DCSMissionViewer\Capabilities", "ApplicationDescription", "Shows the content of DCS World missions");
            Set(root, @"DCSMissionViewer\Capabilities\FileAssociations", ".miz", ProgId); Set(root, "RegisteredApplications", AppName, @"Software\DCSMissionViewer\Capabilities");
        }
        static void Set(RegistryKey root, string key, string name, string value) { using (RegistryKey k = root.CreateSubKey(key)) k.SetValue(name, value); }

        // Returns true when it is done, false when the user has to choose in the Windows settings.
        public static bool Link(string exe)
        {
            using (RegistryKey r = Registry.CurrentUser.CreateSubKey("Software")) Register(r, exe, !HasUserChoice());
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); return IsLinked(exe);                                                      // SHCNE_ASSOCCHANGED
        }
        public static void OpenSettings() { System.Diagnostics.Process.Start("ms-settings:defaultapps?registeredAppUser=" + Uri.EscapeDataString(AppName)); }
    }
}
