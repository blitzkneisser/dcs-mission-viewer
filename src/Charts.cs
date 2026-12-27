// The map picture: the raster charts of the user's own DCS installation (the "MAP" view of F10). They are only read.
//   <DCS>\Mods\terrains\<map>\RasterCharts\*.sup5   position of every tile (name, corners in DCS metres)
//   <DCS>\Mods\terrains\<map>\RasterCharts\**\*.zip the tiles, 1024 x 1024 DDS (DXT5) with smaller copies (mip levels)
// An overview of the whole map is made once per map and kept in cache\. Tiles are loaded in the background.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace MissionViewer
{
    public class Tile { public string Name; public double X0, Z0, X1, Z1; public int Res; }        // X = north, Z = east; Res = metres per pixel

    public static class Dds
    {
        public const int Size = 1024, Header = 128;

        // One mip level of a DXT5 picture as 32 bit pixels (transparent where the chart has none).
        public static int[] Decode(byte[] d, int mip)
        {
            if (d.Length < Header || d[84] != 'D' || d[85] != 'X' || d[86] != 'T' || d[87] != '5' || BitConverter.ToInt32(d, 12) != Size || BitConverter.ToInt32(d, 16) != Size)
                throw new InvalidDataException("unexpected picture format");
            int o = Header, s = Size; for (int i = 0; i < mip; i++) { o += (s / 4) * (s / 4) * 16; s /= 2; }
            if (d.Length < o + (s / 4) * (s / 4) * 16) throw new InvalidDataException("picture is too short");
            int[] px = new int[s * s]; int[] c = new int[4];
            for (int by = 0; by < s; by += 4)
                for (int bx = 0; bx < s; bx += 4, o += 16)
                {
                    int c0 = d[o + 8] | d[o + 9] << 8, c1 = d[o + 10] | d[o + 11] << 8;
                    int r0 = (c0 >> 11) * 255 / 31, g0 = (c0 >> 5 & 63) * 255 / 63, b0 = (c0 & 31) * 255 / 31, r1 = (c1 >> 11) * 255 / 31, g1 = (c1 >> 5 & 63) * 255 / 63, b1 = (c1 & 31) * 255 / 31;
                    unchecked
                    {
                        const int A = (int)0xFF000000;
                        c[0] = A | r0 << 16 | g0 << 8 | b0; c[1] = A | r1 << 16 | g1 << 8 | b1;
                        c[2] = A | (2 * r0 + r1) / 3 << 16 | (2 * g0 + g1) / 3 << 8 | (2 * b0 + b1) / 3; c[3] = A | (r0 + 2 * r1) / 3 << 16 | (g0 + 2 * g1) / 3 << 8 | (b0 + 2 * b1) / 3;
                    }
                    uint bits = BitConverter.ToUInt32(d, o + 12); int a0 = d[o], a1 = d[o + 1]; bool solid = a0 > 127 && a1 > 127 && a0 > a1;
                    ulong ab = solid ? 0 : BitConverter.ToUInt64(d, o) >> 16;
                    for (int y = 0; y < 4; y++)
                        for (int x = 0; x < 4; x++, bits >>= 2, ab >>= 3)
                        {
                            if (!solid)
                            {
                                int k = (int)(ab & 7), a = k == 0 ? a0 : k == 1 ? a1 : a0 > a1 ? ((8 - k) * a0 + (k - 1) * a1) / 7 : k == 6 ? 0 : k == 7 ? 255 : ((6 - k) * a0 + (k - 1) * a1) / 5;
                                if (a < 128) continue;
                            }
                            px[(by + y) * s + bx + x] = c[bits & 3];
                        }
                }
            return px;
        }

        public static Bitmap ToBitmap(int[] px, int w, int h)
        {
            Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            BitmapData l = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            Marshal.Copy(px, 0, l.Scan0, w * h); b.UnlockBits(l); return b;
        }
    }

    public class Charts : IBackground
    {
        const int Workers = 3; const long CacheLimit = 300L << 20;
        readonly string folder, cacheDir; readonly Action changed;
        readonly List<Tile> tiles = new List<Tile>(); readonly SortedDictionary<int, List<Tile>> layers = new SortedDictionary<int, List<Tile>>();
        Dictionary<string, KeyValuePair<string, string>> zipOf;              // tile name -> zip file, entry (upper and lower case can differ)
        readonly object gate = new object();
        List<KeyValuePair<Tile, int>> wanted = new List<KeyValuePair<Tile, int>>();
        readonly HashSet<string> busy = new HashSet<string>(), broken = new HashSet<string>();
        class Cached { public Bitmap Bmp; public long Used; }
        readonly Dictionary<string, Cached> cache = new Dictionary<string, Cached>(); long cacheBytes, clock;
        Bitmap overview; double ovX1, ovZ0, ovRes; volatile bool stop;
        volatile string status = "";
        public string Status { get { return status; } }
        public string Credit { get { return ""; } }
        public bool Ready { get { return tiles.Count > 0; } }

        // The terrain folder whose entry.lua has the id of the mission's map, or null.
        public static string FindTerrain(string dcs, string theatre)
        {
            try
            {
                string root = Path.Combine(dcs ?? "", "Mods", "terrains"); if (string.IsNullOrEmpty(dcs) || string.IsNullOrEmpty(theatre) || !Directory.Exists(root)) return null;
                foreach (string d in Directory.GetDirectories(root))
                {
                    string e = Path.Combine(d, "entry.lua"); if (!File.Exists(e)) continue;
                    Match m = Regex.Match(File.ReadAllText(e), "\\['id'\\]\\s*=\\s*\"([^\"]+)\"");
                    if (m.Success && string.Equals(m.Groups[1].Value, theatre, StringComparison.OrdinalIgnoreCase)) return d;
                }
            }
            catch { }
            return null;
        }

        // changed: called from a background thread when something new can be drawn.
        public Charts(string terrainFolder, string cacheFolder, Action onChange)
        {
            folder = Path.Combine(terrainFolder, "RasterCharts"); cacheDir = cacheFolder; changed = onChange;
            Thread t = new Thread(Start); t.IsBackground = true; t.Priority = ThreadPriority.BelowNormal; t.Start();
        }

        void Start()
        {
            try
            {
                status = "Loading the chart..."; changed();
                if (!Directory.Exists(folder)) { status = "This map has no charts."; changed(); return; }
                long stamp = 0; List<Tile> found = new List<Tile>();
                foreach (string f in Directory.GetFiles(folder, "*.sup5")) { byte[] b = File.ReadAllBytes(f); stamp += b.Length; found.AddRange(ReadPositions(b)); }
                Dictionary<string, KeyValuePair<string, string>> z = new Dictionary<string, KeyValuePair<string, string>>(StringComparer.OrdinalIgnoreCase);
                foreach (string f in Directory.GetFiles(folder, "*.zip", SearchOption.AllDirectories))
                    try { using (ZipArchive a = ZipFile.OpenRead(f)) foreach (ZipArchiveEntry e in a.Entries) z[e.Name] = new KeyValuePair<string, string>(f, e.FullName); } catch (Exception x) { Log.Write("chart " + f + ": " + x.Message); }
                lock (gate)
                {
                    foreach (Tile t in found)
                    {
                        if (!z.ContainsKey(t.Name)) continue;
                        tiles.Add(t); List<Tile> l; if (!layers.TryGetValue(t.Res, out l)) layers[t.Res] = l = new List<Tile>(); l.Add(t);
                    }
                    zipOf = z;
                }
                if (tiles.Count == 0) { status = "The charts of this map could not be read."; changed(); return; }
                for (int i = 0; i < Workers; i++) { Thread w = new Thread(Work); w.IsBackground = true; w.Priority = ThreadPriority.BelowNormal; w.Start(); }
                MakeOverview(stamp);
                status = ""; if (!stop) changed();
            }
            catch (Exception x) { Log.Write("charts: " + x); status = "The charts could not be read: " + x.Message; if (!stop) changed(); }
        }

        // Records in the .sup5 file: the corners (6 floats: x, 0, z of both) stand 214 bytes before the picture's name.
        public static List<Tile> ReadPositions(byte[] d)
        {
            const int Back = 214; List<Tile> r = new List<Tile>(); byte[] ext = Encoding.ASCII.GetBytes(".tif");
            for (int i = Back; i + 4 <= d.Length; i++)
            {
                if (d[i] != ext[0] || d[i + 1] != ext[1] || d[i + 2] != ext[2] || d[i + 3] != ext[3]) continue;
                int e = i + 4, a = i; while (a > 4 && i - a < 80 && d[a - 1] > 32 && d[a - 1] < 127) a--;
                while (a < i && BitConverter.ToInt32(d, a - 4) != e - a) a++;                                  // the length stands in front of the name
                if (a >= i || a < Back) continue;
                Tile t = new Tile(); t.Name = Encoding.ASCII.GetString(d, a, e - a) + ".dds"; int o = a - Back;
                t.X0 = BitConverter.ToSingle(d, o); t.Z0 = BitConverter.ToSingle(d, o + 8); t.X1 = BitConverter.ToSingle(d, o + 12); t.Z1 = BitConverter.ToSingle(d, o + 20);
                double w = t.X1 - t.X0, h = t.Z1 - t.Z0;
                if (!(w > 500) || !(w < 1e6) || Math.Abs(w - h) > 2 || Math.Abs(t.X0) > 1e7 || Math.Abs(t.Z0) > 1e7) continue;
                t.Res = Math.Max(1, (int)Math.Round(w / Dds.Size)); r.Add(t);
            }
            return r;
        }

        static byte[] ReadTile(Dictionary<string, ZipArchive> open, KeyValuePair<string, string> at)
        {
            ZipArchive a; if (!open.TryGetValue(at.Key, out a)) open[at.Key] = a = ZipFile.OpenRead(at.Key);
            ZipArchiveEntry e = a.GetEntry(at.Value); byte[] b = new byte[e.Length]; int n = 0, k;
            using (Stream s = e.Open()) while (n < b.Length && (k = s.Read(b, n, b.Length - n)) > 0) n += k;
            return b;
        }

        // ---- overview

        void MakeOverview(long stamp)
        {
            List<Tile> l = null; foreach (KeyValuePair<int, List<Tile>> kv in layers) l = kv.Value;                // the coarsest charts
            double x0 = double.MaxValue, z0 = double.MaxValue, x1 = double.MinValue, z1 = double.MinValue;
            foreach (Tile t in l) { x0 = Math.Min(x0, t.X0); z0 = Math.Min(z0, t.Z0); x1 = Math.Max(x1, t.X1); z1 = Math.Max(z1, t.Z1); }
            int step = 0; while (step < 6 && Math.Max(x1 - x0, z1 - z0) / (l[0].Res << step) > 3000) step++;
            double res = l[0].Res << step; int w = (int)Math.Ceiling((z1 - z0) / res), h = (int)Math.Ceiling((x1 - x0) / res), s = Dds.Size >> step;
            string file = Path.Combine(cacheDir, Path.GetFileName(Path.GetDirectoryName(folder)) + "_" + stamp + "_" + (int)res + ".png");
            try
            {
                if (File.Exists(file))
                {
                    Bitmap copy; using (Bitmap b = new Bitmap(file)) { if (b.Width != w || b.Height != h) throw new InvalidDataException(); copy = b.Clone(new Rectangle(0, 0, w, h), PixelFormat.Format32bppPArgb); }
                    Publish(copy, x1, z0, res); return;
                }
            }
            catch { }
            int[] px = new int[w * h]; int next = -1, done = 0, failed = 0; Thread[] th = new Thread[Math.Max(2, Math.Min(6, Environment.ProcessorCount / 2))];
            for (int i = 0; i < th.Length; i++)
            {
                th[i] = new Thread(delegate()
                {
                    Dictionary<string, ZipArchive> open = new Dictionary<string, ZipArchive>(); int k;
                    try
                    {
                        while (!stop && (k = Interlocked.Increment(ref next)) < l.Count)
                        {
                            Tile t = l[k];
                            try
                            {
                                int[] p = Dds.Decode(ReadTile(open, zipOf[t.Name]), step); int cx = (int)Math.Round((t.Z0 - z0) / res), cy = (int)Math.Round((x1 - t.X1) / res);
                                for (int y = 0; y < s; y++) if (cy + y >= 0 && cy + y < h) Array.Copy(p, y * s, px, (cy + y) * w + cx, Math.Max(0, Math.Min(s, w - cx)));
                            }
                            catch (Exception x) { Interlocked.Increment(ref failed); Log.Write("chart tile " + t.Name + ": " + x.Message); }
                            Interlocked.Increment(ref done);
                        }
                    }
                    finally { foreach (ZipArchive a in open.Values) a.Dispose(); }
                });
                th[i].IsBackground = true; th[i].Priority = ThreadPriority.BelowNormal; th[i].Start();
            }
            foreach (Thread t in th)
                while (!t.Join(700)) { if (stop) return; status = "Preparing the overview of this map, only once: " + 100 * done / l.Count + " %"; Publish(Dds.ToBitmap(px, w, h), x1, z0, res); changed(); }
            if (stop) return;
            Publish(Dds.ToBitmap(px, w, h), x1, z0, res);
            if (failed == 0) try { Directory.CreateDirectory(cacheDir); using (Bitmap b = Dds.ToBitmap(px, w, h)) { b.Save(file + ".tmp", ImageFormat.Png); } if (!File.Exists(file)) File.Move(file + ".tmp", file); } catch (Exception x) { Log.Write("chart cache: " + x.Message); }
        }

        void Publish(Bitmap b, double x1, double z0, double res)
        {
            lock (gate) { if (overview != null) overview.Dispose(); overview = b; ovX1 = x1; ovZ0 = z0; ovRes = res; if (stop) { b.Dispose(); overview = null; } }
        }

        // ---- tiles

        static string Key(Tile t, int mip) { return t.Name + "|" + mip; }

        void Work()
        {
            Dictionary<string, ZipArchive> open = new Dictionary<string, ZipArchive>();
            try
            {
                while (!stop)
                {
                    KeyValuePair<Tile, int> job; string key;
                    lock (gate)
                    {
                        while (!stop && wanted.Count == 0) Monitor.Wait(gate, 500);
                        if (stop) return;
                        job = wanted[0]; wanted.RemoveAt(0); key = Key(job.Key, job.Value); if (busy.Contains(key) || cache.ContainsKey(key)) continue; busy.Add(key);
                    }
                    Bitmap b = null; string error = null;
                    try { int s = Dds.Size >> job.Value; b = Dds.ToBitmap(Dds.Decode(ReadTile(open, zipOf[job.Key.Name]), job.Value), s, s); } catch (Exception x) { error = x.Message; }
                    lock (gate)
                    {
                        busy.Remove(key);
                        if (b == null) { broken.Add(key); Log.Write("chart tile " + job.Key.Name + ": " + error); }
                        else if (stop) b.Dispose();
                        else { Cached c = new Cached(); c.Bmp = b; c.Used = clock; cache[key] = c; cacheBytes += 4L * b.Width * b.Height; }
                    }
                    if (!stop) changed();
                }
            }
            finally { foreach (ZipArchive a in open.Values) a.Dispose(); }
        }

        // Draws the part x0..x1 / z0..z1 (DCS metres) so that x1/z0 is at 0,0; mpp = metres per screen pixel.
        public void Draw(Graphics g, double x0, double z0, double x1, double z1, double mpp)
        {
            lock (gate)
            {
                clock++; List<KeyValuePair<Tile, int>> want = new List<KeyValuePair<Tile, int>>();
                g.PixelOffsetMode = PixelOffsetMode.Half; g.CompositingQuality = CompositingQuality.HighSpeed; g.InterpolationMode = InterpolationMode.Bilinear;
                if (overview != null)
                {
                    // only the visible part: GDI+ gets slow and wrong with very large targets
                    double sx = (z0 - ovZ0) / ovRes, sy = (ovX1 - x1) / ovRes, sw = (z1 - z0) / ovRes, sh = (x1 - x0) / ovRes;
                    double l = Math.Max(0, sx), t = Math.Max(0, sy), r = Math.Min(overview.Width, sx + sw), b = Math.Min(overview.Height, sy + sh); double k = ovRes / mpp;
                    if (r > l && b > t) g.DrawImage(overview, new RectangleF((float)((l - sx) * k), (float)((t - sy) * k), (float)((r - l) * k), (float)((b - t) * k)), new RectangleF((float)l, (float)t, (float)(r - l), (float)(b - t)), GraphicsUnit.Pixel);
                }
                if (tiles.Count > 0 && (ovRes == 0 || mpp < ovRes * 0.7))
                {
                    List<int> res = new List<int>(layers.Keys); int pick = 0; for (int i = 0; i < res.Count; i++) if (res[i] <= mpp * 1.3) pick = i;
                    List<List<Tile>> draw = new List<List<Tile>>(); double view = (x1 - x0) * (z1 - z0);
                    for (int i = pick; i < res.Count; i++)                                  // coarser charts below, where the best one has gaps
                    {
                        List<Tile> v = new List<Tile>(); double area = 0;
                        foreach (Tile t in layers[res[i]])
                        {
                            double a = Math.Min(x1, t.X1) - Math.Max(x0, t.X0), b = Math.Min(z1, t.Z1) - Math.Max(z0, t.Z0);
                            if (a > 0 && b > 0) { v.Add(t); area += a * b; }
                        }
                        draw.Add(v); if (area > view * 0.995) break;
                    }
                    for (int i = draw.Count - 1; i >= 0; i--)
                        foreach (Tile t in draw[i])
                        {
                            int mip = 0; while (mip < 5 && (t.Res << (mip + 1)) <= mpp * 1.3) mip++;
                            string key = Key(t, mip); Cached c;
                            if (!cache.TryGetValue(key, out c))
                            {
                                if (!broken.Contains(key) && !busy.Contains(key)) { if (i == 0) want.Insert(0, new KeyValuePair<Tile, int>(t, mip)); else want.Add(new KeyValuePair<Tile, int>(t, mip)); }
                                for (int m = 0; m <= 5 && c == null; m++) cache.TryGetValue(Key(t, m), out c);        // another size for the moment
                                if (c == null) continue;
                            }
                            c.Used = clock;
                            float l = (float)Math.Floor((t.Z0 - z0) / mpp), top = (float)Math.Floor((x1 - t.X1) / mpp), r = (float)Math.Floor((t.Z1 - z0) / mpp), bot = (float)Math.Floor((x1 - t.X0) / mpp);
                            using (ImageAttributes at = new ImageAttributes())
                            {
                                at.SetWrapMode(WrapMode.TileFlipXY);                                    // no seams between tiles
                                g.DrawImage(c.Bmp, new Rectangle((int)l, (int)top, (int)(r - l), (int)(bot - top)), 0, 0, c.Bmp.Width, c.Bmp.Height, GraphicsUnit.Pixel, at);
                            }
                        }
                }
                wanted = want; if (want.Count > 0) Monitor.PulseAll(gate);
                if (cacheBytes > CacheLimit) Trim();
                g.PixelOffsetMode = PixelOffsetMode.Default;
            }
        }

        public bool Loading { get { lock (gate) return wanted.Count > 0 || busy.Count > 0; } }

        void Trim()
        {
            List<KeyValuePair<string, Cached>> l = new List<KeyValuePair<string, Cached>>(cache);
            l.Sort(delegate(KeyValuePair<string, Cached> a, KeyValuePair<string, Cached> b) { return a.Value.Used.CompareTo(b.Value.Used); });
            foreach (KeyValuePair<string, Cached> kv in l)
            {
                if (cacheBytes < CacheLimit * 3 / 4 || kv.Value.Used == clock) return;
                cacheBytes -= 4L * kv.Value.Bmp.Width * kv.Value.Bmp.Height; kv.Value.Bmp.Dispose(); cache.Remove(kv.Key);
            }
        }

        public void Dispose()
        {
            stop = true;
            lock (gate)
            {
                foreach (Cached c in cache.Values) c.Bmp.Dispose(); cache.Clear(); cacheBytes = 0; wanted.Clear();
                if (overview != null) { overview.Dispose(); overview = null; } Monitor.PulseAll(gate);
            }
        }
    }
}
