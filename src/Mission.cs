// Opens a .miz (a zip file) and turns its Lua tables into objects. Read-only: the file is never written.
// Every object keeps its Lua table (Raw); values nobody needs in a list are read from there when they are shown.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace MissionViewer
{
    public enum Side { Neutral, Blue, Red }
    public enum Kind { Plane, Helicopter, Vehicle, Ship, Static }

    public class Unit
    {
        public LuaTable Raw; public Group Group; public int Id; public string Name, Type; public double X, Z, Heading; public TypeInfo Info;
        public string TypeName { get { return Info != null ? Info.Name : Type; } }
        public string Skill { get { return Raw.Str("skill"); } }
        public bool Client { get { return Skill == "Client"; } }
        public bool Player { get { return Skill == "Player"; } }
        public string Class { get { return Info != null ? Info.Class : ""; } }
        public override string ToString() { return Name; }
    }

    public class Waypoint { public LuaTable Raw; public int Number; public string Name; public double X, Z, Alt, Speed; }

    public class Group
    {
        public LuaTable Raw; public int Id; public string Name, Country; public Side Side; public Kind Kind; public double X, Z;
        public List<Unit> Units = new List<Unit>(); public List<Waypoint> Route = new List<Waypoint>();
        public bool Late { get { return Raw.Bool("lateActivation"); } }
        public bool Hidden { get { return Raw.Bool("hidden"); } }
        public bool Flyable { get { foreach (Unit u in Units) if (u.Client || u.Player) return true; return false; } }
        public string TypeSummary
        {
            get
            {
                List<string> names = new List<string>(); Dictionary<string, int> n = new Dictionary<string, int>();
                foreach (Unit u in Units) { string t = u.TypeName ?? "?"; if (n.ContainsKey(t)) n[t]++; else { n[t] = 1; names.Add(t); } }
                for (int i = 0; i < names.Count; i++) if (n[names[i]] > 1) names[i] = n[names[i]] + "x " + names[i];
                return string.Join(", ", names.ToArray());
            }
        }
        public override string ToString() { return Name; }
    }

    public class Zone
    {
        public LuaTable Raw; public int Id; public string Name; public double X, Z, Radius; public double[] Quad;   // Quad: x,z pairs or null
        public uint Argb;
        public bool Contains(double x, double z)
        {
            if (Quad == null) return (x - X) * (x - X) + (z - Z) * (z - Z) <= Radius * Radius;
            bool c = false; int n = Quad.Length / 2;
            for (int i = 0, j = n - 1; i < n; j = i++)
                if ((Quad[2 * i + 1] > z) != (Quad[2 * j + 1] > z) &&
                    x < (Quad[2 * j] - Quad[2 * i]) * (z - Quad[2 * i + 1]) / (Quad[2 * j + 1] - Quad[2 * i + 1]) + Quad[2 * i]) c = !c;
            return c;
        }
        public override string ToString() { return Name; }
    }

    public class Trigger            // a trigger, or a mission goal
    {
        public LuaTable Raw; public int Number; public bool Goal; public string Name, Type, Event;
        public List<LuaTable> Rules = new List<LuaTable>(), Actions = new List<LuaTable>();
        public string TypeName { get { Predicate p = Data.Predicate(Type); return Goal ? "GOAL" : p != null ? p.Name : Type; } }
        public override string ToString() { return Name; }
    }

    public class Drawing { public LuaTable Raw; public string Layer, Kind, Mode, Text; public double X, Z; public double[] Points; public uint Line, Fill; }

    public class Field               // an airfield of the map with its state in this mission
    {
        public Airfield Info; public Side Side; public LuaTable Raw;
        public override string ToString() { return Info.Name; }
    }

    public class Entry { public string Path; public long Size; public string FileName { get { return Path.Substring(Path.LastIndexOf('/') + 1); } } public override string ToString() { return Path; } }

    // A text to be shown in its own window, e.g. the code of DO SCRIPT.
    public class TextView { public string Title, Text; }

    public class Mission
    {
        public string FilePath, Theatre; public LuaTable Raw;
        public List<Group> Groups = new List<Group>(); public List<Zone> Zones = new List<Zone>(); public List<Trigger> Triggers = new List<Trigger>();
        public List<Trigger> Goals = new List<Trigger>(); public List<Drawing> Drawings = new List<Drawing>(); public List<Field> Airfields = new List<Field>();
        public List<Entry> Entries = new List<Entry>();
        public Dictionary<int, Group> GroupById = new Dictionary<int, Group>(); public Dictionary<int, Unit> UnitById = new Dictionary<int, Unit>();
        public Dictionary<int, Zone> ZoneById = new Dictionary<int, Zone>();
        public Dictionary<Side, double[]> Bullseye = new Dictionary<Side, double[]>();
        public Dictionary<int, string> Countries = new Dictionary<int, string>();
        public Projection Projection;
        public List<string> Warnings = new List<string>();
        Dictionary<string, string> texts = new Dictionary<string, string>(), files = new Dictionary<string, string>();
        Dictionary<object, List<Trigger>> uses = new Dictionary<object, List<Trigger>>();

        // ---- file

        static ZipArchive OpenZip(string path) { return new ZipArchive(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), ZipArchiveMode.Read); }

        static byte[] ReadAll(ZipArchiveEntry e, long limit)
        {
            using (Stream s = e.Open())
            {
                MemoryStream m = new MemoryStream(); byte[] b = new byte[65536]; int n;
                while ((n = s.Read(b, 0, b.Length)) > 0) { m.Write(b, 0, n); if (m.Length > limit) throw new IOException(e.FullName + " is too large."); }
                return m.ToArray();
            }
        }

        public byte[] Read(string entry)
        {
            using (ZipArchive z = OpenZip(FilePath)) { ZipArchiveEntry e = z.GetEntry(entry); return e == null ? null : ReadAll(e, 200L << 20); }
        }

        public static Mission Load(string path)
        {
            Mission m = new Mission(); m.FilePath = path;
            ZipArchive zip;
            try { zip = OpenZip(path); }
            catch (InvalidDataException) { throw new IOException("This is not a DCS mission file (.miz), or it is damaged."); }
            LuaTable warehouses = null; string theatre = null;
            using (zip)
            {
                Dictionary<string, ZipArchiveEntry> e = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (ZipArchiveEntry x in zip.Entries)
                {
                    string n = x.FullName.Replace('\\', '/'); if (n.EndsWith("/")) continue;
                    e[n] = x; Entry it = new Entry(); it.Path = n; it.Size = x.Length; m.Entries.Add(it);
                }
                if (!e.ContainsKey("mission")) throw new IOException("The file contains no mission. It is not a DCS mission file (.miz).");
                m.Raw = LuaReader.ParseTable(Encoding.UTF8.GetString(ReadAll(e["mission"], 400L << 20)), "mission");
                if (e.ContainsKey("theatre")) theatre = Encoding.UTF8.GetString(ReadAll(e["theatre"], 10000)).Trim();
                m.LoadStrings(e, "dictionary", m.texts); m.LoadStrings(e, "mapResource", m.files);
                if (e.ContainsKey("warehouses"))
                    try { warehouses = LuaReader.ParseTable(Encoding.UTF8.GetString(ReadAll(e["warehouses"], 400L << 20)), "warehouses"); }
                    catch (Exception x) { m.Warnings.Add("Airfield data (warehouses) could not be read: " + x.Message); }
            }
            m.Entries.Sort(delegate(Entry a, Entry b) { return string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase); });
            m.Theatre = m.Raw.Str("theatre"); if (m.Theatre.Length == 0) m.Theatre = theatre ?? "";
            m.Projection = Data.Projection(m.Theatre);
            m.Build(warehouses);
            return m;
        }

        // DEFAULT first, then the languages for keys that are missing there.
        void LoadStrings(Dictionary<string, ZipArchiveEntry> e, string file, Dictionary<string, string> into)
        {
            List<string> names = new List<string>(); names.Add("l10n/DEFAULT/" + file); names.Add("l10n/EN/" + file);
            foreach (string n in e.Keys) if (n.StartsWith("l10n/", StringComparison.OrdinalIgnoreCase) && n.EndsWith("/" + file, StringComparison.OrdinalIgnoreCase)) names.Add(n);
            foreach (string n in names)
            {
                if (!e.ContainsKey(n)) continue;
                try
                {
                    LuaTable t = LuaReader.ParseTable(Encoding.UTF8.GetString(ReadAll(e[n], 100L << 20)), file);
                    foreach (KeyValuePair<object, object> kv in t.Items) { string k = kv.Key as string; if (k != null && !into.ContainsKey(k)) into[k] = LuaTable.Text(kv.Value); }
                }
                catch (Exception x) { Warnings.Add(n + " could not be read: " + x.Message); }
            }
        }

        // ---- objects

        public string Localized(string s) { string t; return s != null && texts.TryGetValue(s, out t) ? t : s ?? ""; }
        public string FileOf(string key) { string t; return key != null && files.TryGetValue(key, out t) ? t : key ?? ""; }
        public Entry FindEntry(string fileName)
        {
            foreach (Entry e in Entries) if (e.Path.StartsWith("l10n/", StringComparison.OrdinalIgnoreCase) && string.Equals(e.FileName, fileName, StringComparison.OrdinalIgnoreCase)) return e;
            return null;
        }

        static Side SideOf(string s)
        {
            s = (s ?? "").ToLowerInvariant(); return s == "blue" ? Side.Blue : s == "red" ? Side.Red : Side.Neutral;
        }

        void Build(LuaTable warehouses)
        {
            LuaTable coalition = Raw.Table("coalition");
            if (coalition != null) foreach (KeyValuePair<object, object> c in coalition.Items)
            {
                LuaTable t = c.Value as LuaTable; if (t == null) continue;
                Side side = SideOf(c.Key as string); LuaTable b = t.Table("bullseye");
                if (b != null) Bullseye[side] = new double[] { b.Num("x", 0), b.Num("y", 0) };
                foreach (LuaTable country in t.List("country"))
                {
                    int id = country.Int("id", -1); if (id >= 0) Countries[id] = country.Str("name");
                    foreach (string kind in new string[] { "plane", "helicopter", "vehicle", "ship", "static" })
                    {
                        LuaTable k = country.Table(kind); if (k == null) continue;
                        foreach (LuaTable g in k.List("group")) AddGroup(g, side, country.Str("name"), (Kind)Enum.Parse(typeof(Kind), kind, true));
                    }
                }
            }
            LuaTable trg = Raw.Table("triggers");
            if (trg != null) foreach (LuaTable z in trg.List("zones")) AddZone(z);
            int no = 0;
            foreach (LuaTable t in Raw.List("trigrules")) AddTrigger(t, ++no, false);
            no = 0;
            foreach (LuaTable t in Raw.List("goals")) AddTrigger(t, ++no, true);
            LuaTable dr = Raw.Table("drawings");
            if (dr != null) foreach (LuaTable layer in dr.List("layers"))
                foreach (LuaTable o in layer.List("objects")) AddDrawing(o, layer.Str("name"));

            Dictionary<int, LuaTable> ports = new Dictionary<int, LuaTable>(); LuaTable ap = warehouses == null ? null : warehouses.Table("airports");
            if (ap != null) foreach (KeyValuePair<object, object> kv in ap.Items) if (kv.Key is double && kv.Value is LuaTable) ports[(int)(double)kv.Key] = (LuaTable)kv.Value;
            foreach (Airfield a in Data.Airfields(Theatre))
            {
                Field f = new Field(); f.Info = a; ports.TryGetValue(a.Id, out f.Raw);
                f.Side = f.Raw == null ? Side.Neutral : SideOf(f.Raw.Str("coalition")); Airfields.Add(f);
            }
            if (Projection == null) Warnings.Add("The map \"" + Theatre + "\" is not known: no coordinates in degrees and no airfields.");
        }

        void AddGroup(LuaTable g, Side side, string country, Kind kind)
        {
            Group r = new Group(); r.Raw = g; r.Id = g.Int("groupId", 0); r.Name = Localized(g.Str("name")); r.Side = side; r.Country = country; r.Kind = kind;
            foreach (LuaTable u in g.List("units"))
            {
                Unit n = new Unit(); n.Raw = u; n.Group = r; n.Id = u.Int("unitId", 0); n.Name = Localized(u.Str("name")); n.Type = u.Str("type");
                n.X = u.Num("x", 0); n.Z = u.Num("y", 0); n.Heading = u.Num("heading", 0) * 180 / Math.PI; n.Info = Data.Type(n.Type);
                r.Units.Add(n); if (n.Id != 0) UnitById[n.Id] = n;
            }
            if (r.Units.Count == 0) { Warnings.Add("Group \"" + r.Name + "\" has no units."); return; }
            r.X = g.Num("x", r.Units[0].X); r.Z = g.Num("y", r.Units[0].Z);
            if (kind == Kind.Static) { if (r.Name.Length == 0) r.Name = r.Units[0].Name; }
            LuaTable route = g.Table("route"); int no = 0;
            if (route != null && kind != Kind.Static) foreach (LuaTable w in route.List("points"))
            {
                Waypoint p = new Waypoint(); p.Raw = w; p.Number = no++; p.Name = Localized(w.Str("name")); p.X = w.Num("x", 0); p.Z = w.Num("y", 0);
                p.Alt = w.Num("alt", 0); p.Speed = w.Num("speed", 0); r.Route.Add(p);
            }
            Groups.Add(r); if (r.Id != 0) GroupById[r.Id] = r;
        }

        void AddZone(LuaTable z)
        {
            Zone r = new Zone(); r.Raw = z; r.Id = z.Int("zoneId", 0); r.Name = Localized(z.Str("name")); r.X = z.Num("x", 0); r.Z = z.Num("y", 0); r.Radius = z.Num("radius", 0);
            List<LuaTable> v = z.List("verticies"); if (v.Count == 0) v = z.List("vertices");
            if (z.Int("type", 0) == 2 && v.Count >= 3)
            {
                r.Quad = new double[v.Count * 2];
                for (int i = 0; i < v.Count; i++) { r.Quad[2 * i] = v[i].Num("x", 0); r.Quad[2 * i + 1] = v[i].Num("y", 0); }
            }
            LuaTable c = z.Table("color"); r.Argb = 0x26FFFFFF;
            if (c != null) r.Argb = (Part(c, 4, 0.15) << 24) | (Part(c, 1, 1) << 16) | (Part(c, 2, 1) << 8) | Part(c, 3, 1);
            Zones.Add(r); ZoneById[r.Id] = r;
        }
        static uint Part(LuaTable c, int i, double def) { double d = LuaTable.ToNum(c[i], def); return (uint)Math.Max(0, Math.Min(255, d * 255)); }

        void AddTrigger(LuaTable t, int no, bool goal)
        {
            Trigger r = new Trigger(); r.Raw = t; r.Number = no; r.Goal = goal; r.Type = t.Str("predicate"); r.Event = t.Str("eventlist"); r.Name = Localized(t.Str("comment"));
            r.Rules = t.List("rules"); r.Actions = t.List("actions");
            if (r.Name.Length == 0) r.Name = goal ? "Goal " + no : "Trigger " + no;
            if (!goal) Triggers.Add(r); else Goals.Add(r);
            foreach (LuaTable p in r.Rules) Note(r, p);
            foreach (LuaTable p in r.Actions) Note(r, p);
        }

        // Remembers which triggers name a group, unit or zone ("used in triggers").
        void Note(Trigger t, LuaTable p)
        {
            Predicate q = Data.Predicate(p.Str("predicate"));
            foreach (KeyValuePair<object, object> kv in p.Items)
            {
                string k = kv.Key as string; if (k == null || (q != null && q.Fields != null && Array.IndexOf(q.Fields, k) < 0)) continue;
                object o = Target(k, kv.Value); if (o == null) continue;
                List<Trigger> l; if (!uses.TryGetValue(o, out l)) uses[o] = l = new List<Trigger>();
                if (!l.Contains(t)) l.Add(t);
            }
        }
        public List<Trigger> UsedIn(object o) { List<Trigger> l; return o != null && uses.TryGetValue(o, out l) ? l : new List<Trigger>(); }

        // The object that a trigger parameter points to, or null.
        public object Target(string key, object value)
        {
            LuaTable t = value as LuaTable;
            if (key == "set_ai_task" || key == "ai_task") { value = t == null ? null : t[1]; key = "group"; }
            double d = LuaTable.ToNum(value, -1); if (d < 0 || d > int.MaxValue) return null;
            int id = (int)d; Group g; Unit u; Zone z;
            switch (key)
            {
                case "group": case "template": return GroupById.TryGetValue(id, out g) ? g : null;
                case "unit": case "object": case "zoneunit": case "cargo": case "helipadlist": case "unitId": return UnitById.TryGetValue(id, out u) ? u : null;
                case "zone": case "zoneId": return ZoneById.TryGetValue(id, out z) ? z : null;
                case "groupId": return GroupById.TryGetValue(id, out g) ? g : null;
                case "airdromelist": case "airdromeId": foreach (Field f in Airfields) if (f.Info.Id == id) return f; return null;
            }
            return null;
        }

        static uint ColorOf(string s, uint def)      // "0xrrggbbaa" -> argb
        {
            uint v; s = s ?? ""; if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);
            return s.Length == 8 && uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) ? (v >> 8) | (v << 24) : def;
        }

        void AddDrawing(LuaTable o, string layer)
        {
            Drawing d = new Drawing(); d.Raw = o; d.Layer = layer; d.Kind = o.Str("primitiveType"); d.Mode = o.Str("polygonMode"); d.X = o.Num("mapX", 0); d.Z = o.Num("mapY", 0);
            d.Text = Localized(o.Str("text")); d.Line = ColorOf(o.Str("colorString"), 0xFFFF0000); d.Fill = ColorOf(o.Str("fillColorString"), 0);
            List<double> p = new List<double>(); double a = o.Num("angle", 0) * Math.PI / 180;
            if (d.Kind == "Line" || d.Mode == "free") foreach (LuaTable v in o.List("points")) { p.Add(d.X + v.Num("x", 0)); p.Add(d.Z + v.Num("y", 0)); }
            else if (d.Mode == "arrow") foreach (LuaTable v in o.List("points")) Rotated(p, d, v.Num("x", 0), v.Num("y", 0), a);
            else if (d.Mode == "rect")
            {
                double h = o.Num("height", 0) / 2, w = o.Num("width", 0) / 2;
                Rotated(p, d, h, -w, a); Rotated(p, d, h, w, a); Rotated(p, d, -h, w, a); Rotated(p, d, -h, -w, a);
            }
            else if (d.Mode == "circle" || d.Mode == "oval")
            {
                double r1 = o.Num(d.Mode == "circle" ? "radius" : "r1", 0), r2 = o.Num(d.Mode == "circle" ? "radius" : "r2", r1);
                for (int i = 0; i < 48; i++) Rotated(p, d, r1 * Math.Cos(i * Math.PI / 24), r2 * Math.Sin(i * Math.PI / 24), a);
            }
            if (p.Count > 0 && (d.Kind == "Polygon" || o.Bool("closed"))) { p.Add(p[0]); p.Add(p[1]); }
            d.Points = p.ToArray(); Drawings.Add(d);
        }
        static void Rotated(List<double> p, Drawing d, double x, double z, double a)
        {
            p.Add(d.X + x * Math.Cos(a) - z * Math.Sin(a)); p.Add(d.Z + x * Math.Sin(a) + z * Math.Cos(a));
        }
    }
}
