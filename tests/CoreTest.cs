// Tests without a window: Lua reader, coordinates, a small mission made here, and every .miz of a folder if one is given.
// CoreTest.exe <work folder> [folder with missions]
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;
using MissionViewer;

static class CoreTest
{
    static int fails;
    static void Check(string what, bool ok) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) fails++; }
    static bool Throws(Action a) { try { a(); return false; } catch (LuaException) { return true; } }

    static int Main(string[] a)
    {
        Directory.CreateDirectory(a[0]); Lua(); Coordinates(); Tables(); Synthetic(a[0]); KneeboardsAndLink(a[0]); Damaged(a[0]);
        if (a.Length > 1) RealFiles(a[1]);
        Console.WriteLine(fails == 0 ? "all passed" : fails + " FAILED"); return fails == 0 ? 0 : 1;
    }

    static void Lua()
    {
        LuaTable t = LuaReader.ParseTable("-- c\nmission = { [\"a\"] = 1.5, [2] = 'x\\'y', b = { true, false, nil, 7 }, --[[ long\n]] [\"s\"] = \"l1\\\nl2\\n\\\"q\\\"\\65\", l = [==[raw ]] text]==], n = -1e3, h = 0x10, bad = -nan(ind), } -- end of mission", "mission");
        Check("lua: number, negative, hex", t.Num("a", 0) == 1.5 && t.Num("n", 0) == -1000 && t.Num("h", 0) == 16);
        Check("lua: strings and escapes", LuaTable.Text(t[2]) == "x'y" && t.Str("s") == "l1\nl2\n\"q\"A" && t.Str("l") == "raw ]] text");
        Check("lua: list with nil keeps positions", t.Table("b") != null && LuaTable.ToNum(t.Table("b")[4], 0) == 7);
        Check("lua: nan is accepted", t.Has("bad"));
        Check("lua: utf-8 text", LuaReader.ParseTable("d = { [\"k\"] = \"Grüße – 日本\" }", "d").Str("k") == "Grüße – 日本");
        Check("lua: broken input gives a LuaException", Throws(delegate { LuaReader.Parse("mission = { a = "); }) && Throws(delegate { LuaReader.Parse("mission = { a = os.exit() }"); }) && Throws(delegate { LuaReader.Parse("x = \"abc"); }) && Throws(delegate { LuaReader.Parse("x = " + new string('{', 5000)); }));
    }

    // Reference values: pydcs and pyproj
    static void Coordinates()
    {
        object[][] r = {
            new object[] { "Caucasus", -355692.0, 617269.0, 41.610759, 41.598988, "37T GG 16557 09823" }, new object[] { "Syria", 50000.0, -30000.0, 35.463122, 35.553254, "36S YE 31693 27399" },
            new object[] { "Falklands", 73000.0, 46000.0, -51.823328, -58.474782, "21F UC 98360 57583" }, new object[] { "Nevada", -399000.0, -18000.0, 36.228114, -115.041709, "11S PA 75996 11028" } };
        foreach (object[] c in r)
        {
            Projection p = Data.Projection((string)c[0]); double lat, lon, x, z; p.ToGeo((double)c[1], (double)c[2], out lat, out lon); p.FromGeo(lat, lon, out x, out z);
            Check("coordinates: " + c[0], Math.Abs(lat - (double)c[3]) < 2e-6 && Math.Abs(lon - (double)c[4]) < 2e-6 && Math.Abs(x - (double)c[1]) < 0.01 && Math.Abs(z - (double)c[2]) < 0.01);
            string m = p.Mgrs((double)c[1], (double)c[2]); Check("mgrs: " + c[0] + " " + m, m == (string)c[5]);
        }
    }

    static void Tables()
    {
        Check("web mercator", (int)OnlineMap.TileX(9.957, 10) == 540 && Math.Abs(OnlineMap.Lat(OnlineMap.TileY(49.6438, 10), 10) - 49.6438) < 1e-9 && Math.Abs(OnlineMap.Lon(OnlineMap.TileX(-115.04, 7), 7) + 115.04) < 1e-9);
        TypeInfo t = Data.Type("A-10C_2"); Check("type table", t != null && t.Class == "Plane");
        Check("predicate table", Data.Predicate("a_do_script") != null && Data.Predicate("c_time_after") != null);
        Check("airfields", Data.Airfields("Caucasus").Count >= 20 && Data.Airfields("SinaiMap").Count > 10 && Data.Airfields("Unknown").Count == 0);
    }

    static readonly string Png = MakePng();
    static string MakePng() { using (System.Drawing.Bitmap b = new System.Drawing.Bitmap(60, 80)) using (MemoryStream m = new MemoryStream()) { using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(b)) g.Clear(System.Drawing.Color.Beige); b.Save(m, System.Drawing.Imaging.ImageFormat.Png); return Convert.ToBase64String(m.ToArray()); } }

    static void Zip(string path, params string[] nameText)
    {
        if (File.Exists(path)) File.Delete(path);
        using (ZipArchive z = ZipFile.Open(path, ZipArchiveMode.Create)) for (int i = 0; i < nameText.Length; i += 2) using (Stream w = z.CreateEntry(nameText[i]).Open()) { byte[] b = nameText[i + 1] == Png ? Convert.FromBase64String(Png) : new UTF8Encoding(false).GetBytes(nameText[i + 1]); w.Write(b, 0, b.Length); }
    }

    public static string Sample(string dir)
    {
        string f = Path.Combine(dir, "sample.miz");
        string unit = "{ [\"unitId\"]=%1, [\"name\"]=\"%2\", [\"type\"]=\"%3\", [\"x\"]=-355000, [\"y\"]=617000, [\"heading\"]=1.5707963, [\"skill\"]=\"%4\", [\"payload\"]={ [\"pylons\"]={ [1]={ [\"CLSID\"]=\"nothing\" } }, [\"fuel\"]=1000, [\"gun\"]=100 } }";
        Func<string, string, string, string, string> u = delegate(string id, string n, string t, string s) { return unit.Replace("%1", id).Replace("%2", n).Replace("%3", t).Replace("%4", s); };
        Zip(f, "theatre", "Caucasus",
            "mission", "mission = { [\"theatre\"]=\"Caucasus\", [\"sortie\"]=\"DictKey_1\", [\"start_time\"]=28800, [\"date\"]={ [\"Year\"]=2026, [\"Month\"]=6, [\"Day\"]=1 },\n" +
              "[\"coalition\"]={ [\"blue\"]={ [\"bullseye\"]={ [\"x\"]=-300000, [\"y\"]=617000 }, [\"country\"]={ [1]={ [\"id\"]=2, [\"name\"]=\"USA\",\n" +
              "[\"plane\"]={ [\"group\"]={ [1]={ [\"groupId\"]=1, [\"name\"]=\"Hawg\", [\"task\"]=\"CAS\", [\"units\"]={ [1]=" + u("1", "Hawg-1", "A-10C_2", "Client") + ", [2]=" + u("2", "Hawg-2", "A-10C_2", "High") + " },\n" +
              "[\"route\"]={ [\"points\"]={ [1]={ [\"x\"]=-355000, [\"y\"]=617000, [\"alt\"]=2000, [\"type\"]=\"Turning Point\", [\"action\"]=\"Turning Point\" }, [2]={ [\"x\"]=-345000, [\"y\"]=617000, [\"alt\"]=3000, [\"name\"]=\"Target\" } } } } } } } } },\n" +
              "[\"red\"]={ [\"country\"]={ [1]={ [\"id\"]=0, [\"name\"]=\"Russia\", [\"vehicle\"]={ [\"group\"]={ [1]={ [\"groupId\"]=2, [\"name\"]=\"SAM\", [\"lateActivation\"]=true, [\"units\"]={ [1]=" + u("3", "SAM-1", "No such type", "Average") + " } } } } } } } },\n" +
              "[\"triggers\"]={ [\"zones\"]={ [1]={ [\"zoneId\"]=9, [\"name\"]=\"Ring\", [\"x\"]=-355000, [\"y\"]=617000, [\"radius\"]=500 }, [2]={ [\"zoneId\"]=10, [\"type\"]=2, [\"name\"]=\"Quad\", [\"x\"]=0, [\"y\"]=0, [\"radius\"]=1, [\"verticies\"]={ [1]={[\"x\"]=-1000,[\"y\"]=-1000}, [2]={[\"x\"]=-1000,[\"y\"]=1000}, [3]={[\"x\"]=1000,[\"y\"]=1000}, [4]={[\"x\"]=1000,[\"y\"]=-1000} } } } },\n" +
              "[\"trigrules\"]={ [1]={ [\"predicate\"]=\"triggerOnce\", [\"comment\"]=\"Wake the SAM\", [\"eventlist\"]=\"\", [\"rules\"]={ [1]={ [\"predicate\"]=\"c_part_of_group_in_zone\", [\"group\"]=1, [\"zone\"]=9 } }, [\"actions\"]={ [1]={ [\"predicate\"]=\"a_activate_group\", [\"group\"]=2 }, [2]={ [\"predicate\"]=\"a_do_script_file\", [\"file\"]=\"ResKey_1\" } } } },\n" +
              "[\"goals\"]={ [1]={ [\"comment\"]=\"Win\", [\"score\"]=100, [\"side\"]=\"BLUE\", [\"predicate\"]=\"score\", [\"rules\"]={ [1]={ [\"predicate\"]=\"c_group_dead\", [\"group\"]=2 } } } } } -- end of mission",
            "l10n/DEFAULT/dictionary", "dictionary = { [\"DictKey_1\"]=\"Sample sortie\" }", "l10n/DEFAULT/mapResource", "mapResource = { [\"ResKey_1\"]=\"hello.lua\" }", "l10n/DEFAULT/hello.lua", "env.info('hello')",
            "warehouses", "warehouses = { [\"airports\"]={ [22]={ [\"coalition\"]=\"BLUE\" } } }",
            "KNEEBOARD/IMAGES/02 Map.png", Png, "KNEEBOARD/IMAGES/01 Brief.png", Png, "KNEEBOARD/A-10C_2/IMAGES/01.png", Png, "KNEEBOARD/IMAGES/notes.txt", "no page");
        return f;
    }

    static bool HasText(Card c, string s) { foreach (Section x in c.Sections) foreach (Row r in x.Rows) if (r.Value.IndexOf(s, StringComparison.Ordinal) >= 0) return true; return false; }

    static void Synthetic(string dir)
    {
        string f = Sample(dir); byte[] before = File.ReadAllBytes(f); Mission m = Mission.Load(f); Details d = new Details(m);
        Check("sample: counts", m.Groups.Count == 2 && m.Zones.Count == 2 && m.Triggers.Count == 1 && m.Goals.Count == 1 && m.UnitById.Count == 3);
        Check("sample: sides and flags", m.GroupById[1].Side == Side.Blue && m.GroupById[1].Flyable && m.GroupById[2].Side == Side.Red && m.GroupById[2].Late);
        Check("sample: zones", m.ZoneById[9].Contains(-355100, 617100) && !m.ZoneById[9].Contains(-356000, 617000) && m.ZoneById[10].Contains(900, 900) && !m.ZoneById[10].Contains(1100, 0));
        Check("sample: used in triggers", m.UsedIn(m.GroupById[2]).Count == 2 && m.UsedIn(m.ZoneById[9]).Count == 1 && m.UsedIn(m.ZoneById[10]).Count == 0);
        Check("sample: airfield side", m.Airfields.Exists(delegate(Field x) { return x.Info.Id == 22 && x.Side == Side.Blue; }));
        Card c = d.For(m.UnitById[1]); Check("sample: unit card", c.Title == "Hawg-1" && HasText(c, "Client (player slot)") && HasText(c, "090°") && HasText(c, "Wake the SAM"));
        Check("sample: trigger card names group, zone and file", HasText(d.For(m.Triggers[0]), "Hawg") && HasText(d.For(m.Triggers[0]), "Ring") && HasText(d.For(m.Triggers[0]), "hello.lua"));
        Check("sample: mission card", d.For(m).Title == "Sample sortie" && HasText(d.For(m), "2026-06-01") && HasText(d.For(m), "08:00:00"));
        Check("sample: read an entry", Encoding.UTF8.GetString(m.Read(m.FindEntry("hello.lua").Path)) == "env.info('hello')");
        Check("sample: file unchanged", Convert.ToBase64String(before) == Convert.ToBase64String(File.ReadAllBytes(f)));
    }

    static void KneeboardsAndLink(string dir)
    {
        Mission m = Mission.Load(Path.Combine(dir, "sample.miz")); string own = Path.Combine(dir, "Kneeboard"); foreach (string t in new string[] { "A-10C_2", "F-16C_50" }) { Directory.CreateDirectory(Path.Combine(own, t)); File.WriteAllBytes(Path.Combine(own, t, "own.png"), Convert.FromBase64String(Png)); }
        List<KneeboardPage> p = Kneeboards.Find(m, own); string s = ""; foreach (KneeboardPage k in p) s += (k.Own ? "own " : "") + k.Aircraft + ":" + k.FileName + " " + k.Number + "/" + k.Count + "; ";
        Check("kneeboards: " + s, s == ":01 Brief.png 1/2; :02 Map.png 2/2; A-10C_2:01.png 1/1; own A-10C_2:own.png 1/1; "); Check("kneeboards: without own folder", Kneeboards.Find(m, null).Count == 3 && p[0].Read(m).Length > 50 && p[3].Read(m).Length > 50);
        const string test = @"Software\DCSMissionViewerTest"; try
        {
            using (Microsoft.Win32.RegistryKey r = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(test))
            {
                FileLink.Register(r, @"C:\Some Folder\MissionViewer.exe", false); Check("link: default untouched", r.OpenSubKey(@"Classes\.miz").GetValue("") == null); FileLink.Register(r, @"C:\Some Folder\MissionViewer.exe", true);
                Check("link: entries", (string)r.OpenSubKey(@"Classes\.miz").GetValue("") == FileLink.ProgId && (string)r.OpenSubKey(@"Classes\" + FileLink.ProgId + @"\shell\open\command").GetValue("") == "\"C:\\Some Folder\\MissionViewer.exe\" \"%1\"" && (string)r.OpenSubKey(@"DCSMissionViewer\Capabilities\FileAssociations").GetValue(".miz") == FileLink.ProgId);
            }
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(test, false); }
    }

    static string LoadError(string f) { try { Mission.Load(f); return null; } catch (Exception e) { return e.GetType().Name + ": " + e.Message; } }
    static void Damaged(string dir)
    {
        string f = Path.Combine(dir, "bad.miz"); File.WriteAllText(f, "no zip"); Check("damaged: not a zip", (LoadError(f) ?? "").Contains("not a DCS mission"));
        Zip(f, "other", "x"); Check("damaged: zip without mission", (LoadError(f) ?? "").Contains("no mission"));
        Zip(f, "mission", "mission = { [\"coalition\"] = 5, [\"trigrules\"] = { 1, 2 }, [\"triggers\"] = \"x\" }"); Check("damaged: strange values do not crash", LoadError(f) == null);
        File.Delete(f);
    }

    static void RealFiles(string dir)
    {
        int n = 0, bad = 0, cards = 0, warn = 0; Stopwatch all = Stopwatch.StartNew(); long worst = 0; string worstName = ""; SortedDictionary<string, int> types = new SortedDictionary<string, int>(), preds = new SortedDictionary<string, int>(), weapons = new SortedDictionary<string, int>();
        foreach (string f in Directory.GetFiles(dir, "*.miz", SearchOption.AllDirectories))
        {
            n++; Stopwatch w = Stopwatch.StartNew(); string at = "load";
            try
            {
                Mission m = Mission.Load(f); if (w.ElapsedMilliseconds > worst) { worst = w.ElapsedMilliseconds; worstName = Path.GetFileName(f); }
                Details d = new Details(m); List<object> o = new List<object>(); o.Add(m); foreach (Group g in m.Groups) { o.Add(g); foreach (Unit u in g.Units) { o.Add(u); if (u.Info == null) Count(types, u.Type); } }
                foreach (Zone z in m.Zones) o.Add(z); foreach (Trigger t in m.Triggers) o.Add(t); foreach (Trigger t in m.Goals) o.Add(t); foreach (Field x in m.Airfields) o.Add(x);
                foreach (Trigger t in m.Triggers) { foreach (LuaTable p in t.Rules) Pred(preds, p); foreach (LuaTable p in t.Actions) Pred(preds, p); }
                foreach (object x in o) { at = x.GetType().Name + " " + x; if (d.For(x).Sections.Count == 0) throw new Exception("empty card"); cards++; }
                foreach (string s in m.Warnings) { warn++; Console.WriteLine("  note   " + Path.GetFileName(f) + ": " + s); }
            }
            catch (Exception e) { bad++; Console.WriteLine("  ERROR  " + f + " (" + at + "): " + e.GetType().Name + ": " + e.Message); }
        }
        Print("unknown types", types); Print("unknown conditions/actions", preds);
        Check("real missions: " + n + " files, " + cards + " cards, " + all.ElapsedMilliseconds + " ms, slowest " + worst + " ms (" + worstName + "), " + warn + " notes, " + bad + " errors", bad == 0);
    }
    static void Pred(SortedDictionary<string, int> d, LuaTable p) { string s = p.Str("predicate"); if (s != "or" && Data.Predicate(s) == null) Count(d, s); }
    static void Count(SortedDictionary<string, int> d, string k) { int n; d.TryGetValue(k ?? "", out n); d[k ?? ""] = n + 1; }
    static void Print(string what, SortedDictionary<string, int> d) { if (d.Count == 0) return; List<string> l = new List<string>(); foreach (KeyValuePair<string, int> kv in d) l.Add(kv.Key + " " + kv.Value); Console.WriteLine("  " + what + ": " + string.Join(", ", l.ToArray())); }
}
