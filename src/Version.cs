// The one place for the app version. The release workflow checks that the git tag matches it.
using System.Reflection;

[assembly: AssemblyTitle("DCS Mission Viewer")]
[assembly: AssemblyProduct("DCS Mission Viewer")]
[assembly: AssemblyCompany("blitzkneisser")]
[assembly: AssemblyCopyright("Copyright (c) 2026 blitzkneisser, MIT License")]
[assembly: AssemblyVersion(MissionViewer.AppInfo.Version + ".0")]
[assembly: AssemblyFileVersion(MissionViewer.AppInfo.Version + ".0")]
[assembly: AssemblyInformationalVersion(MissionViewer.AppInfo.Version)]

namespace MissionViewer
{
    public static class AppInfo
    {
        public const string Version = "1.0.0";
        public const string Repo = "blitzkneisser/dcs-mission-viewer";
        public const string ManifestUrl = "https://github.com/" + Repo + "/releases/latest/download/manifest.json";
    }
}
