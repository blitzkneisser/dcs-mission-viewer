// Built-in tables (data\*.tsv, made by tools\make_data.py) and the map projections of the DCS terrains.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace MissionViewer
{
    public class TypeInfo { public string Id, Name, Class; public double AirRange, Detection; }

    public class Predicate { public string Id, Name; public string[] Fields; }      // Fields = null: not known, show all

    public class Runway { public string Name; public bool Exact; public double X1, Z1, X2, Z2, Heading; }

    public class Airfield
    {
        public int Id; public string Name, Radio, Tacan; public double X, Z;
        public List<Runway> Runways = new List<Runway>();
    }

    public static class Data
    {
        static readonly Dictionary<string, TypeInfo> types = new Dictionary<string, TypeInfo>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string> weapons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, Predicate> predicates = new Dictionary<string, Predicate>();
        static readonly Dictionary<string, List<Airfield>> airfields = new Dictionary<string, List<Airfield>>();
        static readonly Dictionary<string, Projection> projections = new Dictionary<string, Projection>();

        static Data()
        {
            foreach (string[] f in Rows("types.tsv", 5))
            {
                TypeInfo t = new TypeInfo(); t.Id = f[0]; t.Name = f[1]; t.Class = f[2]; t.AirRange = D(f[3]); t.Detection = D(f[4]);
                types[t.Id] = t;
            }
            foreach (string[] f in Rows("weapons.tsv", 2)) weapons[f[0]] = f[1];
            foreach (string[] f in Rows("predicates.tsv", 3))
            {
                Predicate q = new Predicate(); q.Id = f[0]; q.Name = f[1];
                q.Fields = f[2] == "*" ? null : f[2].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                predicates[q.Id] = q;
            }
            foreach (string[] f in Rows("airfields.tsv", 5))
            {
                if (f[0] == "T") { projections[f[1]] = new Projection(D(f[2]), D(f[3]), D(f[4])); airfields[f[1]] = new List<Airfield>(); continue; }
                Airfield a = new Airfield(); a.Id = (int)D(f[2]); a.Name = f[3]; a.X = D(f[4]); a.Z = D(f[5]); a.Radio = f[6]; a.Tacan = f[7];
                foreach (string r in f[8].Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] v = r.Split(','); Runway w = new Runway(); w.Name = v[0].Replace('/', '-');
                    if (v.Length == 5)
                    {
                        w.Exact = true; w.X1 = D(v[1]); w.Z1 = D(v[2]); w.X2 = D(v[3]); w.Z2 = D(v[4]);
                        w.Heading = (Math.Atan2(w.Z2 - w.Z1, w.X2 - w.X1) * 180 / Math.PI + 360) % 360;
                    }
                    else w.Heading = D(v[1]);
                    a.Runways.Add(w);
                }
                airfields[f[1]].Add(a);
            }
        }

        static double D(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }

        static IEnumerable<string[]> Rows(string name, int columns)
        {
            using (Stream s = typeof(Data).Assembly.GetManifestResourceStream(name))
            using (StreamReader r = new StreamReader(s, Encoding.UTF8))
            {
                string l;
                while ((l = r.ReadLine()) != null) { string[] f = l.Split('\t'); if (f.Length >= columns) yield return f; }
            }
        }

        public static TypeInfo Type(string id) { TypeInfo t; return id != null && types.TryGetValue(id, out t) ? t : null; }
        public static string TypeName(string id) { TypeInfo t = Type(id); return t == null ? id : t.Name; }
        public static string Weapon(string clsid) { string n; return clsid != null && weapons.TryGetValue(clsid, out n) ? n : clsid; }
        public static Predicate Predicate(string id) { Predicate q; return id != null && predicates.TryGetValue(id, out q) ? q : null; }

        static string Key(string theatre) { return theatre == "SinaiMap" ? "Sinai" : theatre ?? ""; }
        public static List<Airfield> Airfields(string theatre) { List<Airfield> l; return airfields.TryGetValue(Key(theatre), out l) ? l : new List<Airfield>(); }
        public static Projection Projection(string theatre) { Projection q; return projections.TryGetValue(Key(theatre), out q) ? q : null; }
    }

    // Transverse Mercator on WGS84 (Krueger series). DCS: x = north, z = east, in metres.
    public class Projection
    {
        readonly double lon0, falseEast, falseNorth;
        public Projection(double meridian, double fe, double fn) { lon0 = meridian; falseEast = fe; falseNorth = fn; }

        public double Meridian { get { return lon0; } }

        const double A = 6378137.0, F = 1 / 298.257223563, K0 = 0.9996, N = F / (2 - F), Rad = Math.PI / 180;
        const double R = A / (1 + N) * (1 + N * N / 4 + N * N * N * N / 64);
        static readonly double E = Math.Sqrt(F * (2 - F));
        static readonly double[] Al = { N / 2 - 2 * N * N / 3 + 5 * N * N * N / 16, 13 * N * N / 48 - 3 * N * N * N / 5, 61 * N * N * N / 240 };
        static readonly double[] Be = { N / 2 - 2 * N * N / 3 + 37 * N * N * N / 96, N * N / 48 + N * N * N / 15, 17 * N * N * N / 480 };
        static double Atanh(double v) { return 0.5 * Math.Log((1 + v) / (1 - v)); }

        static void Forward(double lat, double lon, double lon0, out double east, out double north)
        {
            double f = lat * Rad, l = (lon - lon0) * Rad;
            double t = Math.Sinh(Atanh(Math.Sin(f)) - E * Atanh(E * Math.Sin(f)));
            double xi = Math.Atan2(t, Math.Cos(l)), eta = Atanh(Math.Sin(l) / Math.Sqrt(1 + t * t)); east = eta; north = xi;
            for (int j = 1; j <= 3; j++)
            {
                east += Al[j - 1] * Math.Cos(2 * j * xi) * Math.Sinh(2 * j * eta);
                north += Al[j - 1] * Math.Sin(2 * j * xi) * Math.Cosh(2 * j * eta);
            }
            east *= K0 * R; north *= K0 * R;
        }

        public void ToGeo(double x, double z, out double lat, out double lon)
        {
            double xi = (x - falseNorth) / (K0 * R), eta = (z - falseEast) / (K0 * R), a = xi, e = eta;
            for (int j = 1; j <= 3; j++)
            {
                a -= Be[j - 1] * Math.Sin(2 * j * xi) * Math.Cosh(2 * j * eta);
                e -= Be[j - 1] * Math.Cos(2 * j * xi) * Math.Sinh(2 * j * eta);
            }
            double tc = Math.Sin(a) / Math.Sqrt(Math.Sinh(e) * Math.Sinh(e) + Math.Cos(a) * Math.Cos(a)), t = tc;
            for (int i = 0; i < 6; i++)
            {
                double s = Math.Sinh(E * Atanh(E * t / Math.Sqrt(1 + t * t)));
                double ti = t * Math.Sqrt(1 + s * s) - s * Math.Sqrt(1 + t * t);
                t += (tc - ti) / Math.Sqrt(1 + ti * ti) * (1 + (1 - E * E) * t * t) / ((1 - E * E) * Math.Sqrt(1 + t * t));
            }
            lat = Math.Atan(t) / Rad; lon = lon0 + Math.Atan2(Math.Sinh(e), Math.Cos(a)) / Rad;
        }
        public void FromGeo(double lat, double lon, out double x, out double z)
        {
            double e, n; Forward(lat, lon, lon0, out e, out n); x = n + falseNorth; z = e + falseEast;
        }

        static string Angle(double v, char pos, char neg, int width)
        {
            char c = v < 0 ? neg : pos; v = Math.Abs(v);
            int d = (int)v; double m = Math.Round((v - d) * 60, 3); if (m >= 60) { m = 0; d++; }
            return c + " " + d.ToString(new string('0', width)) + "°" + m.ToString("00.000", CultureInfo.InvariantCulture) + "'";
        }
        public string LatLon(double x, double z)          // degrees and decimal minutes, as most DCS cockpits want them
        {
            double lat, lon; ToGeo(x, z, out lat, out lon); return Angle(lat, 'N', 'S', 2) + "  " + Angle(lon, 'E', 'W', 3);
        }

        public string Mgrs(double x, double z)
        {
            double lat, lon; ToGeo(x, z, out lat, out lon);
            int zone = (int)Math.Floor((lon + 180) / 6) + 1; double e, n; Forward(lat, lon, zone * 6 - 183, out e, out n);
            e += 500000.01; n += 0.01; if (lat < 0) n += 1e7;      // 1 cm: a rounding error must not cost a metre
            int k = (int)(e / 100000); if (k < 1 || k > 8 || lat < -80 || lat > 84) return "";
            string col = new string[] { "ABCDEFGH", "JKLMNPQR", "STUVWXYZ" }[(zone - 1) % 3];
            char band = "CDEFGHJKLMNPQRSTUVWXX"[(int)((lat + 80) / 8)];
            char row = "ABCDEFGHJKLMNPQRSTUV"[((int)(n / 100000) + (zone % 2 == 0 ? 5 : 0)) % 20];
            return zone.ToString("00") + band + " " + col[k - 1] + row + " " + ((int)(e % 100000)).ToString("00000") + " " + ((int)(n % 100000)).ToString("00000");
        }
    }
}
