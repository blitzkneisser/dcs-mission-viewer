// Reader for the Lua tables in a .miz (mission, dictionary, mapResource, warehouses, options). It only reads data:
// nothing is executed. LuaTable keeps every key in file order, also those the viewer does not know, so that a later
// version can write a changed mission back without losing anything.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MissionViewer
{
    public class LuaTable
    {
        public readonly List<KeyValuePair<object, object>> Items = new List<KeyValuePair<object, object>>();   // key: string or double
        Dictionary<object, int> index;

        public void Add(object key, object value)
        {
            if (value == null) return;                      // [1] = nil is the same as no entry
            if (index == null && Items.Count >= 12) { index = new Dictionary<object, int>(); for (int i = 0; i < Items.Count; i++) index[Items[i].Key] = i; }
            int at = Find(key);
            if (at >= 0) { Items[at] = new KeyValuePair<object, object>(key, value); return; }     // like Lua: the last one wins
            if (index != null) index[key] = Items.Count;
            Items.Add(new KeyValuePair<object, object>(key, value));
        }

        int Find(object key)
        {
            if (index != null) { int i; return index.TryGetValue(key, out i) ? i : -1; }
            for (int i = 0; i < Items.Count; i++) if (Items[i].Key.Equals(key)) return i;
            return -1;
        }

        public int Count { get { return Items.Count; } }
        public object this[string key] { get { int i = Find(key); return i < 0 ? null : Items[i].Value; } }
        public object this[int key] { get { int i = Find((double)key); return i < 0 ? null : Items[i].Value; } }
        public bool Has(string key) { return Find(key) >= 0; }

        public LuaTable Table(string key) { return this[key] as LuaTable; }
        public string Str(string key) { return Text(this[key]); }
        public double Num(string key, double def) { return ToNum(this[key], def); }
        public int Int(string key, int def) { double d = ToNum(this[key], def); return d > int.MaxValue || d < int.MinValue || double.IsNaN(d) ? def : (int)d; }
        public bool Bool(string key) { object v = this[key]; return v is bool && (bool)v; }

        // Tables under the numeric keys, in key order (files often list [2] before [1]).
        public List<LuaTable> List()
        {
            List<KeyValuePair<double, LuaTable>> l = new List<KeyValuePair<double, LuaTable>>();
            foreach (KeyValuePair<object, object> kv in Items)
                if (kv.Key is double && kv.Value is LuaTable) l.Add(new KeyValuePair<double, LuaTable>((double)kv.Key, (LuaTable)kv.Value));
            l.Sort(delegate(KeyValuePair<double, LuaTable> a, KeyValuePair<double, LuaTable> b) { return a.Key.CompareTo(b.Key); });
            List<LuaTable> r = new List<LuaTable>(l.Count);
            foreach (KeyValuePair<double, LuaTable> kv in l) r.Add(kv.Value);
            return r;
        }
        public List<LuaTable> List(string key) { LuaTable t = Table(key); return t == null ? new List<LuaTable>() : t.List(); }

        public static double ToNum(object v, double def)
        {
            if (v is double) return (double)v;
            double d; string s = v as string;
            return s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : def;
        }

        public static string Text(object v)
        {
            if (v == null) return "";
            if (v is double) return ((double)v).ToString("0.######", CultureInfo.InvariantCulture);
            if (v is bool) return (bool)v ? "yes" : "no";
            LuaTable t = v as LuaTable;
            if (t == null) return v.ToString();
            StringBuilder sb = new StringBuilder("{");
            foreach (KeyValuePair<object, object> kv in t.Items)
            {
                if (sb.Length > 200) { sb.Append(" ..."); break; }
                if (sb.Length > 1) sb.Append(", ");
                if (kv.Key is string) sb.Append(kv.Key).Append(" = ");
                sb.Append(Text(kv.Value));
            }
            return sb.Append("}").ToString();
        }
    }

    public class LuaException : Exception { public LuaException(string m) : base(m) { } }

    public class LuaReader
    {
        readonly string s; int p;
        LuaReader(string text) { s = text; }

        // Reads "name = value ..." and returns the global values in one table.
        public static LuaTable Parse(string text)
        {
            LuaReader r = new LuaReader(text);
            if (r.s.Length > 0 && r.s[0] == '\uFEFF') r.p = 1;
            LuaTable globals = new LuaTable();
            while (true)
            {
                r.Space();
                if (r.p >= r.s.Length) return globals;
                if (r.s[r.p] == ';') { r.p++; continue; }
                string name = r.Name();
                if (name == "local") { r.Space(); name = r.Name(); }
                if (name == "return") { globals.Add("return", r.Value(0)); return globals; }
                r.Expect('=');
                globals.Add(name, r.Value(0));
            }
        }
        // The table that a file such as "mission" or "dictionary" defines.
        public static LuaTable ParseTable(string text, string name)
        {
            LuaTable g = Parse(text), t = g.Table(name);
            if (t != null) return t;
            foreach (KeyValuePair<object, object> kv in g.Items) if (kv.Value is LuaTable) return (LuaTable)kv.Value;
            throw new LuaException("No table \"" + name + "\" found.");
        }

        Exception Error(string what)
        {
            int line = 1; for (int i = 0; i < p && i < s.Length; i++) if (s[i] == '\n') line++;
            return new LuaException(what + " in line " + line);
        }

        void Space()
        {
            while (p < s.Length)
            {
                char c = s[p];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') p++;
                else if (c == '-' && p + 1 < s.Length && s[p + 1] == '-')
                {
                    p += 2;
                    if (p < s.Length && s[p] == '[' && LongLevel() >= 0) LongString();
                    else while (p < s.Length && s[p] != '\n') p++;
                }
                else return;
            }
        }

        void Expect(char c) { Space(); if (p >= s.Length || s[p] != c) throw Error("'" + c + "' expected"); p++; }

        static bool NameChar(char c) { return c == '_' || (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c > 127; }
        string Name()
        {
            int a = p; while (p < s.Length && NameChar(s[p])) p++;
            if (p == a) throw Error("Unexpected character '" + (p < s.Length ? s[p].ToString() : "end of file") + "'");
            return s.Substring(a, p - a);
        }

        object Value(int depth)
        {
            if (depth > 200) throw Error("Tables nested too deeply");
            Space();
            if (p >= s.Length) throw Error("Unexpected end of file");
            char c = s[p];
            if (c == '{') return Table(depth);
            if (c == '"' || c == '\'') return Quoted();
            if (c == '[' && LongLevel() >= 0) return LongString();
            if (c == '-' || c == '+' || c == '.' || (c >= '0' && c <= '9')) return Number();
            string n = Name();
            switch (n)
            {
                case "true": return true;
                case "false": return false;
                case "nil": return null;
                case "nan": return double.NaN;
                case "inf": return double.PositiveInfinity;
            }
            if (n == "_") { Expect('('); object v = Value(depth + 1); Expect(')'); return v; }      // _("translated text")
            throw Error("Unexpected word '" + n + "'");
        }

        LuaTable Table(int depth)
        {
            LuaTable t = new LuaTable(); int next = 1; p++;
            while (true)
            {
                Space();
                if (p >= s.Length) throw Error("'}' expected");
                char c = s[p];
                if (c == '}') { p++; return t; }
                if (c == ',' || c == ';') { p++; continue; }
                if (c == '[' && LongLevel() < 0)
                {
                    p++; object key = Value(depth + 1); Expect(']'); Expect('=');
                    if (key is bool || key is LuaTable || key == null) key = LuaTable.Text(key);
                    t.Add(key, Value(depth + 1)); continue;
                }
                if (c == '_' || char.IsLetter(c))
                {
                    int a = p; string n = Name(); Space();
                    if (p < s.Length && s[p] == '=' && !(p + 1 < s.Length && s[p + 1] == '=')) { p++; t.Add(n, Value(depth + 1)); continue; }
                    p = a;
                }
                t.Add((double)next++, Value(depth + 1));
            }
        }

        object Number()
        {
            int a = p; bool neg = false;
            while (p < s.Length && (s[p] == '-' || s[p] == '+')) { if (s[p] == '-') neg = !neg; p++; Space(); }
            int d = p;
            if (p + 1 < s.Length && s[p] == '0' && (s[p + 1] == 'x' || s[p + 1] == 'X'))
            {
                p += 2; double h = 0; int n = 0;
                while (p < s.Length && Uri.IsHexDigit(s[p])) { h = h * 16 + Convert.ToInt32(s[p].ToString(), 16); p++; n++; }
                if (n == 0) throw Error("Bad number");
                return neg ? -h : h;
            }
            if (p < s.Length && char.IsLetter(s[p]))
            {
                string w = Name();                                          // -nan, -inf, -nan(ind)
                if (p < s.Length && s[p] == '(') { while (p < s.Length && s[p] != ')') p++; p++; }
                if (w == "inf") return neg ? double.NegativeInfinity : double.PositiveInfinity;
                if (w == "nan") return double.NaN;
                throw Error("Bad number");
            }
            while (p < s.Length && ((s[p] >= '0' && s[p] <= '9') || s[p] == '.' || s[p] == 'e' || s[p] == 'E' || s[p] == '#' ||
                   ((s[p] == '-' || s[p] == '+') && (s[p - 1] == 'e' || s[p - 1] == 'E')))) p++;
            string t = s.Substring(d, p - d); double v;
            if (t.IndexOf('#') >= 0) { while (p < s.Length && NameChar(s[p])) p++; return double.NaN; }     // -1.#IND of old Windows versions
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) { p = a; throw Error("Bad number"); }
            return neg ? -v : v;
        }

        string Quoted()
        {
            char q = s[p++]; int a = p;
            while (p < s.Length && s[p] != q && s[p] != '\\') p++;
            if (p < s.Length && s[p] == q) return s.Substring(a, p++ - a);         // no escapes: the usual case
            StringBuilder sb = new StringBuilder(s, a, p - a, Math.Max(64, 2 * (p - a)));
            List<byte> raw = new List<byte>();                                     // \208\145: UTF-8 written as bytes
            while (true)
            {
                if (p >= s.Length) throw Error("Text without end");
                char c = s[p++];
                if (c == '\\' && p < s.Length && s[p] >= '0' && s[p] <= '9')
                {
                    int v = 0; for (int i = 0; i < 3 && p < s.Length && s[p] >= '0' && s[p] <= '9'; i++) v = v * 10 + s[p++] - '0';
                    raw.Add((byte)v); continue;
                }
                if (raw.Count > 0) { sb.Append(Encoding.UTF8.GetString(raw.ToArray())); raw.Clear(); }
                if (c == q) return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (p >= s.Length) throw Error("Text without end");
                c = s[p++];
                switch (c)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'a': case 'b': case 'f': case 'v': break;
                    case '\r': sb.Append('\n'); if (p < s.Length && s[p] == '\n') p++; break;
                    default: sb.Append(c); break;                                  // \" \\ \' and backslash + line end
                }
            }
        }

        int LongLevel()
        {
            int i = p + 1; while (i < s.Length && s[i] == '=') i++;
            return i < s.Length && s[i] == '[' ? i - p - 1 : -1;
        }
        string LongString()
        {
            int level = LongLevel(); p += level + 2;
            if (p < s.Length && s[p] == '\r') p++;
            if (p < s.Length && s[p] == '\n') p++;
            string end = "]" + new string('=', level) + "]"; int e = s.IndexOf(end, p, StringComparison.Ordinal);
            if (e < 0) throw Error("Text without end");
            string t = s.Substring(p, e - p); p = e + end.Length; return t;
        }
    }
}
