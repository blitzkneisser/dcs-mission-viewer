// Background maps from the internet: OpenStreetMap, OpenTopoMap and Sentinel-2 cloudless. Used only when the user picks one.
// Their web mercator pictures are laid over the DCS projection piece by piece. Rules of the servers that this file keeps:
// own User-Agent, no bulk download (only what is on the screen), local cache of 7 days, credit visible on the map.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Threading;

namespace MissionViewer
{
    // What the map view needs from a background; made by Charts (DCS) and OnlineMap.
    public interface IBackground : IDisposable
    {
        string Status { get; }              // message for the bar at the bottom, "" when all is well
        string Credit { get; }              // shown on the map, required by the licences
        bool Ready { get; }
        bool Loading { get; }
        void Draw(Graphics g, double x0, double z0, double x1, double z1, double mpp);
    }

    public class OnlineSource
    {
        public string Id, Name, Url, Credit; public int MaxZoom;
        static OnlineSource Make(string id, string name, string url, int max, string credit) { OnlineSource s = new OnlineSource(); s.Id = id; s.Name = name; s.Url = url; s.MaxZoom = max; s.Credit = credit; return s; }
        public static readonly OnlineSource[] All = {
            Make("osm", "OpenStreetMap", "https://tile.openstreetmap.org/{z}/{x}/{y}.png", 17, "© OpenStreetMap contributors"),
            Make("topo", "OpenTopoMap", "https://a.tile.opentopomap.org/{z}/{x}/{y}.png", 15, "Map data: © OpenStreetMap contributors, SRTM | Map style: © OpenTopoMap (CC-BY-SA)"),
            // the 2016 mosaic is the one under CC BY 4.0; newer ones are for non-commercial use only
            Make("sat", "Satellite", "https://tiles.maps.eox.at/wmts/1.0.0/s2cloudless_3857/default/g/{z}/{y}/{x}.jpg", 14, "EOxCloudless cloudless.eox.at by EOX IT Services GmbH (contains modified Copernicus Sentinel data 2016), CC BY 4.0") };
        public static OnlineSource Find(string id) { foreach (OnlineSource s in All) if (s.Id == id) return s; return null; }
    }

    public class OnlineMap : IBackground
    {
        const int Workers = 2, MaxTiles = 120, MemoryLimit = 400; static readonly TimeSpan KeepFor = TimeSpan.FromDays(7);
        struct Key { public int Z, X, Y; public Key(int z, int x, int y) { Z = z; X = x; Y = y; } }
        class Cached { public Bitmap Bmp; public long Used; }

        readonly OnlineSource source; readonly Projection proj; readonly string dir; readonly Action changed; readonly object gate = new object();
        readonly Dictionary<Key, Cached> cache = new Dictionary<Key, Cached>(); readonly HashSet<Key> busy = new HashSet<Key>(); readonly Dictionary<Key, DateTime> failed = new Dictionary<Key, DateTime>();
        List<Key> wanted = new List<Key>(); long clock; volatile bool stop; volatile string status = "";

        public string Status { get { return status; } }
        public string Credit { get { return source.Credit; } }
        public bool Ready { get { return true; } }
        public bool Loading { get { lock (gate) return wanted.Count > 0 || busy.Count > 0; } }

        public OnlineMap(OnlineSource s, Projection p, string cacheFolder, Action onChange)
        {
            source = s; proj = p; changed = onChange; dir = Path.Combine(cacheFolder, "online", s.Id);
            for (int i = 0; i < Workers; i++) { Thread t = new Thread(Work); t.IsBackground = true; t.Priority = ThreadPriority.BelowNormal; t.Start(i == 0); }
        }

        // ---- web mercator

        public static double TileX(double lon, int z) { return (lon + 180) / 360 * (1 << z); }
        public static double TileY(double lat, int z) { double r = lat * Math.PI / 180; return (1 - Math.Log(Math.Tan(r) + 1 / Math.Cos(r)) / Math.PI) / 2 * (1 << z); }
        public static double Lon(double x, int z) { return x / (1 << z) * 360 - 180; }
        public static double Lat(double y, int z) { return Math.Atan(Math.Sinh(Math.PI * (1 - 2 * y / (1 << z)))) * 180 / Math.PI; }

        // Tiles that cover the view, or null when it reaches too far from the map's meridian.
        bool Range(double x0, double z0, double x1, double z1, int z, out int ax, out int ay, out int bx, out int by)
        {
            double u0 = double.MaxValue, v0 = double.MaxValue, u1 = double.MinValue, v1 = double.MinValue; ax = ay = bx = by = 0; const int N = 6; int good = 0;
            for (int i = 0; i <= N; i++) for (int k = 0; k <= N; k++)
            {
                double lat, lon; proj.ToGeo(x0 + (x1 - x0) * i / N, z0 + (z1 - z0) * k / N, out lat, out lon);
                if (double.IsNaN(lat) || double.IsNaN(lon) || Math.Abs(lat) > 84 || Math.Abs(lon - proj.Meridian) > 40) continue;
                double u = TileX(lon, z), v = TileY(lat, z); u0 = Math.Min(u0, u); u1 = Math.Max(u1, u); v0 = Math.Min(v0, v); v1 = Math.Max(v1, v); good++;
            }
            if (good < 4) return false; int max = (1 << z) - 1;
            ax = Math.Max(0, (int)Math.Floor(u0 - 0.02)); ay = Math.Max(0, (int)Math.Floor(v0 - 0.02)); bx = Math.Min(max, (int)Math.Floor(u1 + 0.02)); by = Math.Min(max, (int)Math.Floor(v1 + 0.02)); return bx >= ax && by >= ay;
        }

        // ---- drawing

        public void Draw(Graphics g, double x0, double z0, double x1, double z1, double mpp)
        {
            double lat, lon; proj.ToGeo((x0 + x1) / 2, (z0 + z1) / 2, out lat, out lon); if (double.IsNaN(lat) || Math.Abs(lat) > 84) return;
            int z = (int)Math.Round(Math.Log(156543.03 * Math.Cos(lat * Math.PI / 180) / mpp, 2) + 0.2); z = Math.Max(3, Math.Min(source.MaxZoom, z));
            int ax, ay, bx, by; while (true) { if (!Range(x0, z0, x1, z1, z, out ax, out ay, out bx, out by)) return; if ((bx - ax + 1) * (by - ay + 1) <= MaxTiles || z <= 3) break; z--; }
            lock (gate)
            {
                clock++; List<Key> want = new List<Key>(); InterpolationMode im = g.InterpolationMode; PixelOffsetMode po = g.PixelOffsetMode; g.InterpolationMode = InterpolationMode.Bilinear; g.PixelOffsetMode = PixelOffsetMode.Half;
                using (ImageAttributes at = new ImageAttributes())
                {
                    at.SetWrapMode(WrapMode.TileFlipXY);
                    for (int y = ay; y <= by; y++) for (int x = ax; x <= bx; x++)
                    {
                        Key k = new Key(z, x, y); Cached c; int up = 0; DateTime t;
                        if (!cache.TryGetValue(k, out c))
                        {
                            if (!busy.Contains(k) && !(failed.TryGetValue(k, out t) && DateTime.UtcNow - t < TimeSpan.FromSeconds(60))) want.Add(k);
                            while (c == null && up < 6 && z - up > 0) { up++; cache.TryGetValue(new Key(z - up, x >> up, y >> up), out c); }        // a coarser picture for the moment
                            if (c == null) continue;
                        }
                        c.Used = clock; DrawTile(g, at, c.Bmp, k, up, x1, z0, mpp);
                    }
                }
                g.InterpolationMode = im; g.PixelOffsetMode = po;
                double mx = (ax + bx) / 2.0, my = (ay + by) / 2.0; want.Sort(delegate(Key a, Key b) { return (Math.Abs(a.X - mx) + Math.Abs(a.Y - my)).CompareTo(Math.Abs(b.X - mx) + Math.Abs(b.Y - my)); });
                wanted = want; if (want.Count > 0) Monitor.PulseAll(gate);
                if (cache.Count > MemoryLimit) Trim();
            }
        }

        // The two projections are turned and bent against each other, so a tile is drawn as one or more parallelograms.
        void DrawTile(Graphics g, ImageAttributes at, Bitmap b, Key k, int up, double x1, double z0, double mpp)
        {
            int n = k.Z < 6 ? 8 : k.Z < 8 ? 4 : k.Z < 10 ? 2 : 1; PointF[,] p = new PointF[n + 1, n + 1];
            for (int i = 0; i <= n; i++) for (int j = 0; j <= n; j++)
            {
                double x, z, lon = Lon(k.X + (double)i / n, k.Z); if (Math.Abs(lon - proj.Meridian) > 60) return; proj.FromGeo(Lat(k.Y + (double)j / n, k.Z), lon, out x, out z);
                double u = (z - z0) / mpp, v = (x1 - x) / mpp; if (!(Math.Abs(u) < 60000 && Math.Abs(v) < 60000)) return; p[i, j] = new PointF((float)u, (float)v);
            }
            double part = 1.0 / (1 << up), ox = (k.X & ((1 << up) - 1)) * part * b.Width, oy = (k.Y & ((1 << up) - 1)) * part * b.Height, s = part * b.Width / n;
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++)
            {
                PointF a = p[i, j], r = p[i + 1, j], d = p[i, j + 1]; float ux = r.X - a.X, uy = r.Y - a.Y, vx = d.X - a.X, vy = d.Y - a.Y, lu = (float)Math.Sqrt(ux * ux + uy * uy), lv = (float)Math.Sqrt(vx * vx + vy * vy); if (lu < 0.5f || lv < 0.5f) continue;
                float eu = 0.6f / lu, ev = 0.6f / lv;                                        // a little larger, against seams
                a = new PointF(a.X - ux * eu - vx * ev, a.Y - uy * eu - vy * ev); r = new PointF(a.X + ux * (1 + 2 * eu), a.Y + uy * (1 + 2 * eu)); d = new PointF(a.X + vx * (1 + 2 * ev), a.Y + vy * (1 + 2 * ev));
                g.DrawImage(b, new PointF[] { a, r, d }, new RectangleF((float)(ox + i * s), (float)(oy + j * s), (float)s, (float)s), GraphicsUnit.Pixel, at);
            }
        }

        void Trim()
        {
            List<KeyValuePair<Key, Cached>> l = new List<KeyValuePair<Key, Cached>>(cache); l.Sort(delegate(KeyValuePair<Key, Cached> a, KeyValuePair<Key, Cached> b) { return a.Value.Used.CompareTo(b.Value.Used); });
            foreach (KeyValuePair<Key, Cached> kv in l) { if (cache.Count <= MemoryLimit * 3 / 4 || kv.Value.Used == clock) return; kv.Value.Bmp.Dispose(); cache.Remove(kv.Key); }
        }

        // ---- loading

        string FileOf(Key k) { return Path.Combine(dir, k.Z.ToString(), k.X.ToString(), k.Y + Path.GetExtension(source.Url)); }

        static Bitmap Picture(byte[] d) { using (MemoryStream m = new MemoryStream(d)) using (Image i = Image.FromStream(m)) { Bitmap b = new Bitmap(i.Width, i.Height, PixelFormat.Format32bppPArgb); using (Graphics g = Graphics.FromImage(b)) g.DrawImage(i, 0, 0, i.Width, i.Height); return b; } }

        static byte[] Download(string url)
        {
            string agent = Http.UserAgent;                      // first: this also switches TLS on, which a request takes over when it is made
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url); r.UserAgent = agent; r.Timeout = r.ReadWriteTimeout = 15000;
            using (WebResponse a = r.GetResponse()) using (Stream s = a.GetResponseStream()) { MemoryStream m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); }
        }

        Bitmap Load(Key k)
        {
            string f = FileOf(k); bool have = File.Exists(f);
            if (have && DateTime.UtcNow - File.GetLastWriteTimeUtc(f) < KeepFor) try { return Picture(File.ReadAllBytes(f)); } catch { have = false; }
            byte[] d;
            try { d = Download(source.Url.Replace("{z}", k.Z.ToString()).Replace("{x}", k.X.ToString()).Replace("{y}", k.Y.ToString())); }
            catch { if (have) return Picture(File.ReadAllBytes(f)); throw; }                 // offline: better an old picture than none
            Bitmap b = Picture(d);
            try { Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllBytes(f, d); } catch (Exception x) { Log.Write("map cache: " + x.Message); }
            return b;
        }

        void Work(object first)
        {
            if ((bool)first) CleanUp();
            while (!stop)
            {
                Key k;
                lock (gate)
                {
                    while (!stop && wanted.Count == 0) Monitor.Wait(gate, 500);
                    if (stop) return; k = wanted[0]; wanted.RemoveAt(0); if (busy.Contains(k) || cache.ContainsKey(k)) continue; busy.Add(k);
                }
                Bitmap b = null; string error = null; try { b = Load(k); } catch (Exception x) { error = x.Message; }
                lock (gate)
                {
                    busy.Remove(k);
                    if (b == null) { if (status.Length == 0) Log.Write(source.Name + " " + k.Z + "/" + k.X + "/" + k.Y + ": " + error); failed[k] = DateTime.UtcNow; status = source.Name + " cannot be loaded right now"; }
                    else if (stop) b.Dispose();
                    else { Cached c = new Cached(); c.Bmp = b; c.Used = clock; cache[k] = c; failed.Remove(k); status = ""; }
                }
                if (!stop) changed();
            }
        }

        void CleanUp()
        {
            try { if (Directory.Exists(dir)) foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) { if (stop) return; if (DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > TimeSpan.FromDays(60)) File.Delete(f); } }
            catch (Exception x) { Log.Write("map cache: " + x.Message); }
        }

        public void Dispose() { stop = true; lock (gate) { foreach (Cached c in cache.Values) c.Bmp.Dispose(); cache.Clear(); wanted.Clear(); Monitor.PulseAll(gate); } }
    }
}
