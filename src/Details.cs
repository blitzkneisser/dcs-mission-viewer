// What the details panel shows for each kind of object: sections with rows of label and value. No drawing here.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MissionViewer
{
    public class Row { public string Label, Value; public object Link; public bool Wide; }      // Wide: value over the full width, label above

    public class Section
    {
        public string Title; public bool ClosedAtFirst; public List<Row> Rows = new List<Row>();
        public Section(string t) { Title = t; }
        public Section Add(string label, string value) { return Add(label, value, null); }
        public Section Add(string label, string value, object link)
        {
            if (string.IsNullOrEmpty(value)) return this;
            Row r = new Row(); r.Label = label; r.Value = value; r.Link = link; Rows.Add(r); return this;
        }
        public Section Text(string label, string value, object link)
        {
            if (string.IsNullOrEmpty(value)) return this;
            Row r = new Row(); r.Label = label; r.Value = value; r.Wide = true; r.Link = link; Rows.Add(r); return this;
        }
    }

    public class Card { public string Title = "", Sub = ""; public Side? Side; public List<Section> Sections = new List<Section>(); }

    public class Details
    {
        readonly Mission m;
        public Details(Mission mission) { m = mission; }
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string N(double v) { return v.ToString("#,0", Inv); }
        public static string Deg(double v) { v = Math.Round((v % 360 + 360) % 360); return (v == 360 ? 0 : v).ToString("000", Inv) + "°"; }
        static string Alt(double metres) { return N(metres * 3.28084) + " ft (" + N(metres) + " m)"; }
        static string Speed(double ms) { return N(ms * 1.943844) + " kt (" + N(ms * 3.6) + " km/h)"; }
        static string Dist(double metres) { return metres >= 1000 ? (metres / 1852).ToString("0.0", Inv) + " NM (" + (metres / 1000).ToString("0.0", Inv) + " km)" : N(metres) + " m (" + N(metres * 3.28084) + " ft)"; }
        static string Clock(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds)) return "";
            long s = (long)Math.Round(seconds); long d = s / 86400; s %= 86400;
            return (d > 0 ? "day " + (d + 1) + ", " : "") + (s / 3600).ToString("00") + ":" + (s / 60 % 60).ToString("00") + ":" + (s % 60).ToString("00");
        }
        static string Mhz(double v) { return v.ToString("0.000", Inv) + " MHz"; }
        static string YesOnly(bool b) { return b ? "yes" : ""; }

        public Card For(object o)
        {
            if (o is Unit) return OfUnit((Unit)o);
            if (o is Group) return OfGroup((Group)o);
            if (o is Zone) return OfZone((Zone)o);
            if (o is Trigger) return OfTrigger((Trigger)o);
            if (o is Field) return OfField((Field)o);
            if (o is Mission) return OfMission();
            return null;
        }

        static void AddTo(Card c, Section s) { if (s.Rows.Count > 0) c.Sections.Add(s); }

        void Position(Card c, double x, double z)
        {
            Section s = new Section("Position");
            if (m.Projection != null) { s.Add("Lat / Lon", m.Projection.LatLon(x, z)); s.Add("MGRS", m.Projection.Mgrs(x, z)); }
            s.Add("DCS x / z", x.ToString("0", Inv) + " / " + z.ToString("0", Inv));
            foreach (KeyValuePair<Side, double[]> b in m.Bullseye)
            {
                if (b.Key == Side.Neutral) continue;
                double dx = x - b.Value[0], dz = z - b.Value[1];
                s.Add("From " + b.Key.ToString().ToLowerInvariant() + " bullseye", Deg(Math.Atan2(dz, dx) * 180 / Math.PI) + " / " + (Math.Sqrt(dx * dx + dz * dz) / 1852).ToString("0", Inv) + " NM (grid)");
            }
            AddTo(c, s);
        }

        void Used(Card c, params object[] objects)
        {
            Section s = new Section("Used in triggers"); List<Trigger> seen = new List<Trigger>();
            foreach (object o in objects) foreach (Trigger t in m.UsedIn(o)) if (!seen.Contains(t)) { seen.Add(t); s.Add(t.Goal ? "Goal " + t.Number : "Trigger " + t.Number, t.Name, t); }
            AddTo(c, s);
        }

        static void AllValues(Card c, LuaTable t)
        {
            Section s = new Section("All values"); s.ClosedAtFirst = true; Flatten(s, t, "", 0); AddTo(c, s);
        }
        static void Flatten(Section s, LuaTable t, string prefix, int depth)
        {
            foreach (KeyValuePair<object, object> kv in t.Items)
            {
                if (s.Rows.Count >= 300) { if (s.Rows.Count == 300) s.Add("...", "more values are not shown"); return; }
                string k = prefix + (kv.Key is double ? "[" + LuaTable.Text(kv.Key) + "]" : (prefix.Length > 0 ? "." : "") + kv.Key);
                LuaTable sub = kv.Value as LuaTable;
                if (sub == null) s.Add(k, LuaTable.Text(kv.Value).Length == 0 ? "\"\"" : LuaTable.Text(kv.Value));
                else if (sub.Count == 0) s.Add(k, "{}");
                else if (depth < 8 && k != "units" && k != "route") Flatten(s, sub, k, depth + 1);
            }
        }

        // ---- units and groups

        Card OfUnit(Unit u)
        {
            Group g = u.Group; Card c = new Card(); c.Title = u.Name; c.Sub = u.TypeName; c.Side = g.Side;
            Section s = new Section("Unit");
            s.Add("Type", u.TypeName == u.Type ? u.Type : u.TypeName); if (u.TypeName != u.Type) s.Add("DCS type", u.Type);
            s.Add("Class", u.Class); s.Add("Skill", u.Client ? "Client (player slot)" : u.Player ? "Player" : u.Skill);
            s.Add("Heading", Deg(u.Heading));
            if (g.Kind == Kind.Plane || g.Kind == Kind.Helicopter) { s.Add("Altitude", Alt(u.Raw.Num("alt", 0)) + (u.Raw.Str("alt_type") == "RADIO" ? " AGL" : " MSL")); s.Add("Speed", Speed(u.Raw.Num("speed", 0))); }
            LuaTable cs = u.Raw.Table("callsign"); s.Add("Callsign", cs != null ? cs.Str("name") : u.Raw.Str("callsign"));
            s.Add("Tail number", u.Raw.Str("onboard_num")); s.Add("Livery", u.Raw.Str("livery_id")); s.Add("Parking", u.Raw.Str("parking_id"));
            s.Add("Unit id", u.Id.ToString());
            if (u.Raw.Has("heliport_frequency")) s.Add("FARP radio", LuaTable.ToNum(u.Raw["heliport_frequency"], 0).ToString("0.000", Inv) + " MHz " + (u.Raw.Int("heliport_modulation", 0) == 0 ? "AM" : "FM"));
            if (g.Kind == Kind.Ship && u.Raw.Has("frequency")) s.Add("Radio", Mhz(u.Raw.Num("frequency", 0) / 1e6) + (u.Raw.Int("modulation", 0) == 0 ? " AM" : " FM"));
            if (u.Raw.Has("mass")) s.Add("Mass", N(u.Raw.Num("mass", 0)) + " kg"); s.Add("Can be slung", YesOnly(u.Raw.Bool("canCargo")));
            c.Sections.Add(s);

            c.Sections.Add(GroupSection(g)); Members(c, g, u); Position(c, u.X, u.Z);
            if (u.Info != null && g.Kind != Kind.Static && (u.Info.AirRange > 0 || u.Info.Detection > 0))
                AddTo(c, new Section("Ranges (DCS data)").Add("Weapons", u.Info.AirRange > 0 ? Dist(u.Info.AirRange) : "").Add("Detection", u.Info.Detection > 0 ? Dist(u.Info.Detection) : ""));
            Payload(c, u); Radios(c, u); Route(c, g); Used(c, u, g); AllValues(c, u.Raw);
            return c;
        }

        Card OfGroup(Group g)
        {
            if (g.Units.Count == 1) return OfUnit(g.Units[0]);
            Card c = new Card(); c.Title = g.Name; c.Sub = g.TypeSummary; c.Side = g.Side;
            c.Sections.Add(GroupSection(g)); Members(c, g, null); Position(c, g.Units[0].X, g.Units[0].Z); Route(c, g); Used(c, g); AllValues(c, g.Raw);
            return c;
        }

        Section GroupSection(Group g)
        {
            Section s = new Section("Group"); LuaTable r = g.Raw;
            s.Add("Name", g.Name, g); s.Add("Side", g.Side + ", " + g.Country); s.Add("Kind", g.Kind.ToString()); s.Add("Task", r.Str("task"));
            if (r.Has("frequency") && g.Kind != Kind.Ship) s.Add("Radio", Mhz(r.Num("frequency", 0)) + (r.Int("modulation", 0) == 0 ? " AM" : " FM"));
            s.Add("Late activation", YesOnly(g.Late)); s.Add("Uncontrolled", YesOnly(r.Bool("uncontrolled")));
            s.Add("Start", r.Num("start_time", 0) > 0 ? "after " + Clock(r.Num("start_time", 0)) : "");
            if (r.Has("probability") && r.Num("probability", 1) < 1) s.Add("Probability", (r.Num("probability", 1) * 100).ToString("0", Inv) + " %");
            s.Add("Hidden on map", YesOnly(g.Hidden)); s.Add("Hidden in planner", YesOnly(r.Bool("hiddenOnPlanner"))); s.Add("Hidden on MFD", YesOnly(r.Bool("hiddenOnMFD")));
            s.Add("Dynamic slot template", YesOnly(r.Bool("dynSpawnTemplate"))); s.Add("Slot password", r.Str("password").Length > 0 ? "set" : "");
            s.Add("Dead at start", YesOnly(r.Bool("dead"))); s.Add("Condition", r.Str("condition")); s.Add("Group id", g.Id.ToString());
            return s;
        }

        static void Members(Card c, Group g, Unit self)
        {
            if (g.Units.Count < 2) return;
            Section s = new Section("Units in the group (" + g.Units.Count + ")"); int i = 0;
            foreach (Unit u in g.Units) { i++; s.Add(u == self ? "> " + i : i.ToString(), u.Name + "  ·  " + u.TypeName, u == self ? null : u); }
            c.Sections.Add(s);
        }

        void Payload(Card c, Unit u)
        {
            LuaTable p = u.Raw.Table("payload"); if (p == null) return;
            Section s = new Section("Payload"); LuaTable py = p.Table("pylons");
            if (py != null)
            {
                List<KeyValuePair<double, LuaTable>> l = new List<KeyValuePair<double, LuaTable>>();
                foreach (KeyValuePair<object, object> kv in py.Items) if (kv.Value is LuaTable) l.Add(new KeyValuePair<double, LuaTable>(LuaTable.ToNum(kv.Key, 0), (LuaTable)kv.Value));
                l.Sort(delegate(KeyValuePair<double, LuaTable> a, KeyValuePair<double, LuaTable> b) { return a.Key.CompareTo(b.Key); });
                foreach (KeyValuePair<double, LuaTable> kv in l) s.Add("Station " + kv.Key.ToString("0", Inv), Data.Weapon(kv.Value.Str("CLSID")));
            }
            if (p.Has("fuel")) s.Add("Fuel", N(p.Num("fuel", 0)) + " kg (" + N(p.Num("fuel", 0) * 2.204623) + " lb)");
            if (p.Has("gun")) s.Add("Gun", N(p.Num("gun", 0)) + " %"); s.Add("Flares", p.Str("flare")); s.Add("Chaff", p.Str("chaff"));
            AddTo(c, s);
        }

        void Radios(Card c, Unit u)
        {
            int no = 0;
            foreach (LuaTable r in u.Raw.List("Radio"))
            {
                Section s = new Section("Radio " + (++no) + " presets"); s.ClosedAtFirst = true; LuaTable ch = r.Table("channels"), names = r.Table("channelsNames"), mod = r.Table("modulations");
                if (ch == null) continue;
                List<int> keys = new List<int>(); foreach (KeyValuePair<object, object> kv in ch.Items) if (kv.Key is double) keys.Add((int)(double)kv.Key);
                keys.Sort();
                foreach (int k in keys)
                    s.Add("Channel " + k, Mhz(LuaTable.ToNum(ch[k], 0)) + (mod != null && mod[k] != null ? (LuaTable.ToNum(mod[k], 0) == 1 ? " FM" : " AM") : "") +
                          (names != null && LuaTable.Text(names[k]).Length > 0 ? "  ·  " + m.Localized(LuaTable.Text(names[k])) : ""));
                AddTo(c, s);
            }
        }

        void Route(Card c, Group g)
        {
            if (g.Route.Count == 0) return;
            Section s = new Section("Route (" + g.Route.Count + (g.Route.Count == 1 ? " point)" : " points)")); Waypoint last = null;
            bool air = g.Kind == Kind.Plane || g.Kind == Kind.Helicopter;
            foreach (Waypoint w in g.Route)
            {
                List<string> p = new List<string>(); string action = w.Raw.Str("action");
                p.Add(action.Length > 0 ? action : w.Raw.Str("type"));
                object at = m.Target("airdromeId", w.Raw["airdromeId"]) ?? m.Target("unitId", w.Raw["helipadId"]); if (at != null) p.Add("at " + at);
                if (last != null)
                {
                    double dx = w.X - last.X, dz = w.Z - last.Z, d = Math.Sqrt(dx * dx + dz * dz);
                    if (d > 1) p.Add(Deg(Math.Atan2(dz, dx) * 180 / Math.PI) + " / " + (d / 1852).ToString("0.0", Inv) + " NM");
                }
                if (air && w.Alt > 0) p.Add(N(w.Alt * 3.28084) + " ft" + (w.Raw.Str("alt_type") == "RADIO" ? " AGL" : ""));
                if (w.Speed > 0) p.Add(N(w.Speed * 1.943844) + " kt");
                if (w.Raw.Num("ETA", 0) > 0) p.Add("ETA " + Clock(w.Raw.Num("ETA", 0)));
                string text = string.Join("  ·  ", p.ToArray()); string tasks = Tasks(w.Raw);
                s.Text(w.Number + (w.Name.Length > 0 ? "  " + w.Name : ""), text + (tasks.Length > 0 ? "\n" + tasks : ""), null); last = w;
            }
            AddTo(c, s);
        }

        string Tasks(LuaTable w)
        {
            LuaTable t = w.Table("task"), p = t == null ? null : t.Table("params"); if (p == null) return "";
            StringBuilder sb = new StringBuilder();
            foreach (LuaTable k in p.List("tasks"))
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append("- ").Append(TaskText(k)); if (k["enabled"] is bool && !(bool)k["enabled"]) sb.Append(" (off)");
            }
            return sb.ToString();
        }

        string TaskText(LuaTable k)
        {
            string name = m.Localized(k.Str("name")); LuaTable p = k.Table("params"); string id = k.Str("id");
            if (id == "WrappedAction" && p != null && p.Table("action") != null) { LuaTable a = p.Table("action"); id = a.Str("id"); p = a.Table("params"); }
            if (id == "ControlledTask" && p != null && p.Table("task") != null) { LuaTable a = p.Table("task"); id = a.Str("id"); p = a.Table("params"); }
            List<string> v = new List<string>();
            if (p != null) foreach (KeyValuePair<object, object> kv in p.Items)
            {
                string key = kv.Key as string; if (key == null || v.Count >= 6) continue;
                if (key == "x" || key == "y" || kv.Value is LuaTable) continue;
                object o = id == "EPLRS" ? null : m.Target(key, kv.Value); string text = LuaTable.Text(kv.Value); if (text.Length > 120) text = text.Substring(0, 120) + "...";
                if (text.Length > 0) v.Add(o != null ? key + " " + o : key + " " + text);
            }
            return id + (name.Length > 0 && name != id ? " \"" + name + "\"" : "") + (v.Count > 0 ? ": " + string.Join(", ", v.ToArray()) : "");
        }

        // ---- zones, triggers, airfields

        Card OfZone(Zone z)
        {
            Card c = new Card(); c.Title = z.Name; c.Sub = z.Quad != null ? "Trigger zone, polygon" : "Trigger zone, circle";
            Section s = new Section("Zone"); s.Add("Radius", z.Quad == null ? Dist(z.Radius) : ""); s.Add("Hidden", YesOnly(z.Raw.Bool("hidden"))); s.Add("Zone id", z.Id.ToString());
            Unit u; if (z.Raw.Has("linkUnit") && m.UnitById.TryGetValue(z.Raw.Int("linkUnit", 0), out u)) s.Add("Moves with", u.Name, u);
            c.Sections.Add(s); Position(c, z.X, z.Z);
            Section pr = new Section("Properties"); foreach (LuaTable p in z.Raw.List("properties")) pr.Add(p.Str("key"), p.Str("value").Length == 0 ? "\"\"" : p.Str("value")); AddTo(c, pr);
            Used(c, z);
            Section inside = new Section("Groups inside at the start"); int more = 0;
            foreach (Group g in m.Groups)
            {
                bool hit = false; foreach (Unit x in g.Units) if (z.Contains(x.X, x.Z)) { hit = true; break; }
                if (!hit) continue; if (inside.Rows.Count < 60) inside.Add(g.Side.ToString(), g.Name + "  ·  " + g.TypeSummary, g); else more++;
            }
            if (more > 0) inside.Add("", more + " more"); AddTo(c, inside); AllValues(c, z.Raw);
            return c;
        }

        Card OfTrigger(Trigger t)
        {
            Card c = new Card(); c.Title = t.Name; c.Sub = (t.Goal ? "Mission goal " : "Trigger ") + t.Number + (t.Goal ? "" : "  ·  " + t.TypeName);
            Section s = new Section(t.Goal ? "Goal" : "Trigger"); if (!t.Goal) s.Add("Type", t.TypeName); s.Add("Event", t.Event.Length > 0 ? EventName(t.Event) : t.Goal ? "" : "none");
            s.Add("Side", t.Raw.Str("side")); s.Add("Score", t.Goal ? t.Raw.Str("score") : ""); c.Sections.Add(s);
            Section r = new Section("Conditions (" + Count(t.Rules) + ")"); foreach (LuaTable p in t.Rules) Describe(r, p);
            if (r.Rows.Count == 0) r.Add("", t.Type == "triggerStart" ? "none, runs at mission start" : "none"); c.Sections.Add(r);
            if (!t.Goal) { Section a = new Section("Actions (" + t.Actions.Count + ")"); foreach (LuaTable p in t.Actions) Describe(a, p); if (a.Rows.Count == 0) a.Add("", "none"); c.Sections.Add(a); }
            AllValues(c, t.Raw); return c;
        }
        public static int Count(List<LuaTable> rules) { int n = 0; foreach (LuaTable p in rules) if (p.Str("predicate") != "or") n++; return n; }

        // onTakeOff, mission start -> ON TAKE OFF, MISSION START
        public static string EventName(string e)
        {
            StringBuilder sb = new StringBuilder(); for (int i = 0; i < e.Length; i++) { if (i > 0 && char.IsUpper(e[i]) && char.IsLower(e[i - 1])) sb.Append(' '); sb.Append(e[i]); }
            return sb.ToString().ToUpperInvariant();
        }

        void Describe(Section s, LuaTable p)
        {
            string id = p.Str("predicate"); Predicate q = Data.Predicate(id);
            if (id == "or") { s.Text("", "OR", null); return; }
            s.Text("", q != null ? q.Name : id, null); s.Rows[s.Rows.Count - 1].Label = "#";         // "#": headline of one condition or action
            foreach (KeyValuePair<object, object> kv in p.Items)
            {
                string k = kv.Key as string; if (k == null || k == "predicate" || k.StartsWith("KeyDict_")) continue;
                if (q != null && q.Fields != null && Array.IndexOf(q.Fields, k) < 0) continue;
                string v = LuaTable.Text(kv.Value); if (v.Length == 0 || (k == "start_delay" && v == "0")) continue;
                string label = Label(k); object o = m.Target(k, kv.Value);
                if (o != null) { s.Add(label, o.ToString(), o); continue; }
                if (k == "file" || k == "picture") { string f = m.FileOf(v); s.Add(label, f, m.FindEntry(f)); continue; }
                if (k == "countrylist") { string n; int i = (int)LuaTable.ToNum(kv.Value, -1); if (m.Countries.TryGetValue(i, out n)) v = n; }
                if (k == "text" || k == "radiotext" || k == "comment" || k == "name")
                {
                    v = m.Localized(v); bool code = id == "a_do_script" || id == "c_predicate"; if (v.Length == 0) continue;
                    if (code || v.Length > 600) { TextView t = new TextView(); t.Title = q != null ? q.Name : id; t.Text = v; s.Text(label, v.Length > 300 ? v.Substring(0, 300) + " ..." : v, t); }
                    else s.Text(label, v, null);
                    continue;
                }
                if (k == "seconds" || k == "start_delay") v += " s";
                s.Add(label, v);
            }
        }

        static string Label(string k)
        {
            switch (k)
            {
                case "coalitionlist": return "Coalition"; case "countrylist": return "Country"; case "airdromelist": return "Airfield"; case "helipadlist": return "FARP";
                case "clearview": return "Clear view"; case "start_delay": return "Start delay"; case "zoneunit": return "Zone unit"; case "set_ai_task": case "ai_task": return "AI task of";
                case "unitType": return "Unit type"; case "radiotext": return "Name"; case "speedU": return "Speed"; case "flag2": return "Other flag"; case "object": return "Unit";
            }
            k = k.Trim('_').Replace('_', ' '); return k.Length == 0 ? k : char.ToUpperInvariant(k[0]) + k.Substring(1);
        }

        Card OfField(Field f)
        {
            Card c = new Card(); c.Title = f.Info.Name; c.Sub = "Airfield"; c.Side = f.Side; Section s = new Section("Airfield"); s.Add("Side", f.Side.ToString());
            foreach (Runway r in f.Info.Runways) s.Add("Runway " + r.Name, r.Exact ? N(Math.Sqrt((r.X1 - r.X2) * (r.X1 - r.X2) + (r.Z1 - r.Z2) * (r.Z1 - r.Z2))) + " m" : Deg(r.Heading));
            s.Add("Tower (MHz)", f.Info.Radio); s.Add("TACAN", f.Info.Tacan); s.Add("Airfield id", f.Info.Id > 0 ? f.Info.Id.ToString() : "");
            if (f.Raw != null)
            {
                s.Add("Dynamic slots", YesOnly(f.Raw.Bool("dynamicSpawn"))); s.Add("Hot start allowed", YesOnly(f.Raw.Bool("allowHotStart")));
                s.Add("Aircraft", f.Raw.Bool("unlimitedAircrafts") ? "unlimited" : "limited"); s.Add("Weapons", f.Raw.Bool("unlimitedMunitions") ? "unlimited" : "limited"); s.Add("Fuel", f.Raw.Bool("unlimitedFuel") ? "unlimited" : "limited");
            }
            c.Sections.Add(s); Position(c, f.Info.X, f.Info.Z);
            Section g = new Section("Groups starting here");
            foreach (Group x in m.Groups) if (x.Route.Count > 0 && x.Route[0].Raw.Int("airdromeId", -999) == f.Info.Id && g.Rows.Count < 200) g.Add(x.Side.ToString(), x.Name + "  ·  " + x.TypeSummary, x);
            AddTo(c, g); Used(c, f); return c;
        }

        // ---- mission

        Card OfMission()
        {
            LuaTable r = m.Raw; Card c = new Card(); string sortie = m.Localized(r.Str("sortie"));
            c.Title = sortie.Length > 0 ? sortie : System.IO.Path.GetFileNameWithoutExtension(m.FilePath); c.Sub = m.Theatre;
            Section s = new Section("Mission"); s.Add("File", System.IO.Path.GetFileName(m.FilePath)); s.Add("Map", m.Theatre);
            LuaTable d = r.Table("date"); if (d != null) s.Add("Date", d.Int("Year", 0).ToString("0000") + "-" + d.Int("Month", 0).ToString("00") + "-" + d.Int("Day", 0).ToString("00"));
            s.Add("Start time", Clock(r.Num("start_time", 0)));
            int units = 0; foreach (Group g in m.Groups) units += g.Units.Count;
            s.Add("Content", m.Groups.Count + " groups, " + units + " units, " + m.Triggers.Count + " triggers, " + m.Zones.Count + " zones");
            LuaTable req = r.Table("requiredModules");
            if (req != null) { List<string> n = new List<string>(); foreach (KeyValuePair<object, object> kv in req.Items) n.Add(LuaTable.Text(kv.Value)); s.Add("Required modules", string.Join(", ", n.ToArray())); }
            c.Sections.Add(s);
            if (m.Warnings.Count > 0) { Section w = new Section("Notes"); foreach (string t in m.Warnings) w.Text("", t, null); c.Sections.Add(w); }

            Section slots = new Section("Player slots"); SortedDictionary<string, int> cnt = new SortedDictionary<string, int>();
            foreach (Group g in m.Groups) foreach (Unit u in g.Units) if (u.Client || u.Player) { string k = g.Side + "\t" + u.TypeName; cnt[k] = (cnt.ContainsKey(k) ? cnt[k] : 0) + 1; }
            foreach (KeyValuePair<string, int> kv in cnt) slots.Add(kv.Key.Split('\t')[0], kv.Value + "x " + kv.Key.Split('\t')[1]); AddTo(c, slots);

            Weather(c, r.Table("weather"));
            foreach (string[] b in new string[][] { new string[] { "Situation", "descriptionText" }, new string[] { "Blue task", "descriptionBlueTask" }, new string[] { "Red task", "descriptionRedTask" }, new string[] { "Neutral task", "descriptionNeutralsTask" } })
                AddTo(c, new Section(b[0]).Text("", m.Localized(r.Str(b[1])).Trim(), null));
            LuaTable o = r.Table("forcedOptions");
            if (o != null) { Section fo = new Section("Forced options"); fo.ClosedAtFirst = true; foreach (KeyValuePair<object, object> kv in o.Items) fo.Add(kv.Key.ToString(), LuaTable.Text(kv.Value)); AddTo(c, fo); }
            return c;
        }

        void Weather(Card c, LuaTable w)
        {
            if (w == null) return; Section s = new Section("Weather"); LuaTable t = w.Table("season"), wind = w.Table("wind"), cl = w.Table("clouds"), fog = w.Table("fog"), vis = w.Table("visibility");
            if (t != null) s.Add("Temperature", t.Num("temperature", 0).ToString("0.#", Inv) + " °C");
            if (w.Has("qnh")) { double q = w.Num("qnh", 760); s.Add("QNH", (q / 25.4).ToString("0.00", Inv) + " inHg (" + (q * 1.333224).ToString("0", Inv) + " hPa)"); }
            if (wind != null) foreach (string[] k in new string[][] { new string[] { "Wind at ground", "atGround" }, new string[] { "Wind at 2000 m", "at2000" }, new string[] { "Wind at 8000 m", "at8000" } })
            {
                LuaTable a = wind.Table(k[1]); if (a == null) continue; double v = a.Num("speed", 0);
                s.Add(k[0], v < 0.05 ? "calm" : "from " + Deg(a.Num("dir", 0) + 180) + " with " + (v * 1.943844).ToString("0", Inv) + " kt");       // DCS stores where the wind blows to
            }
            if (cl != null) { s.Add("Clouds", cl.Str("preset").Length > 0 ? "preset " + cl.Str("preset") : "density " + cl.Str("density")); if (cl.Num("density", 0) > 0 || cl.Has("preset")) s.Add("Cloud base", Alt(cl.Num("base", 0))); }
            if (vis != null) s.Add("Visibility", Dist(vis.Num("distance", 0)));
            if (w.Bool("enable_fog") && fog != null) s.Add("Fog", "visibility " + N(fog.Num("visibility", 0)) + " m, " + N(fog.Num("thickness", 0)) + " m thick");
            if (w.Bool("enable_dust")) s.Add("Dust", "yes"); AddTo(c, s);
        }
    }
}
