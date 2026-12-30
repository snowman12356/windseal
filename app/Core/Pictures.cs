using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace WwmTool;

public class Tex {
    public string Png, AlphaPng;
    public int Slot;
}

// What's known about a picture of a set, in the .json beside it. From the game: which mesh and slot it belongs to, and a tiny copy of it. From a
// mod: which file. What isn't there but asked for is an error, as in a damaged file
public sealed class PictureNote {
    readonly JsonElement e;

    PictureNote(JsonElement e) => this.e = e;

    public static PictureNote Of(string png) {
        using var j = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(png, ".json")));
        return new(j.RootElement.Clone());
    }

    public bool FromGame => e.TryGetProperty("slot", out _);
    public int Slot => e.GetProperty("slot").GetInt32();
    public string Mesh => e.TryGetProperty("mesh", out var q) && q.GetString() is { Length: 8 } id ? id : "";
    public int W => e.GetProperty("w").GetInt32();
    public int H => e.GetProperty("h").GetInt32();
    public bool Srgb => e.GetProperty("srgb").GetBoolean();
    public string File_ => e.GetProperty("file").GetString();
    public byte[] Look => e.TryGetProperty("look", out var l) && l.ValueKind == JsonValueKind.String ? l.GetBytesFromBase64() : null;
}

public static unsafe class TextureFile {
    public static string Hint(int t) =>
        t switch {
            0 => " (colour)",
            1 => " (material mix)",
            3 => " (bumps)",
            4 => " (skin profile)",
            5 => " (glow)",
            6 => " (fine detail)",
            7 => " (function map)",
            11 => " (makeup colour)",
            13 => " (makeup bumps)",
            _ => ""
        };

    // a picture as the loader writes it: 48 bytes about it, then the pixels as RGBA
    static bool IsTex(byte[] b, out int w, out int h) {
        w = h = 0;
        if (b.Length < 48 || Encoding.ASCII.GetString(b, 0, 7) != "WWMTEX1")
            return false;
        w = BitConverter.ToInt32(b, 8);
        h = BitConverter.ToInt32(b, 12);
        return w >= 1 && h >= 1 && b.Length == 48 + (long)w * h * 4;
    }

    static void Damaged(string file) => Log.Problem("Left out a picture from the game that's cut short or damaged: " + Path.GetFileName(file));

    // look: a tiny copy of the game's own picture, to know later which pictures were the same before one was edited
    static void Describe(string stem, string mesh, int slot, int w, int h, byte[] b, byte[] look = null) =>
        File.WriteAllText(stem + ".json",
            JsonSerializer.Serialize(new { mesh, slot, w, h, srgb = BitConverter.ToInt32(b, 44) != 0, fmt = BitConverter.ToInt32(b, 16), look }));

    static byte[] Tiny(byte[] b, int o, int w, int h) {
        const int k = 32;
        var r = new byte[k * k * 4];
        for (int y = 0; y < k; y++)
            for (int x = 0; x < k; x++) {
                int x0 = x * w / k, x1 = Math.Max(x0 + 1, (x + 1) * w / k), y0 = y * h / k, y1 = Math.Max(y0 + 1, (y + 1) * h / k);
                for (int c = 0; c < 4; c++) {
                    long sum = 0;
                    for (int j = y0; j < y1; j++)
                        for (int i = x0; i < x1; i++)
                            sum += b[o + ((long)j * w + i) * 4 + c];
                    r[(y * k + x) * 4 + c] = (byte)(sum / ((long)(x1 - x0) * (y1 - y0)));
                }
            }
        return r;
    }

    static bool HasAlpha(byte[] b, int start) {
        for (int i = start + 3; i < b.Length; i += 4)
            if (b[i] != 255)
                return true;
        return false;
    }

    // a copy in memory, so the file itself is never held open
    public static Bitmap Open(string f) {
        using var m = new MemoryStream(File.ReadAllBytes(f));
        using var i = new Bitmap(m);
        return new Bitmap(i);
    }

    public static List<Tex> Convert(string dir, string mesh = "", string to = null) {
        to ??= dir;
        Directory.CreateDirectory(to);
        var l = new List<Tex>();
        var seen = new HashSet<string>();
        foreach (var p in Directory.GetFiles(dir, "*.wwmtex").OrderBy(x => x)) {
            var b = File.ReadAllBytes(p);
            if (!IsTex(b, out int w, out int h)) {
                Damaged(p);
                continue;
            }
            int t = BitConverter.ToInt32(b, 20);
            var key = t + ":" + System.Convert.ToHexString(SHA256.HashData(b.AsSpan(48)));
            if (!seen.Add(key)) {
                File.Delete(p);
                continue;
            }
            var x = new Tex { Slot = t };
            int n = l.Count(q => q.Slot == t);
            var stem = Path.Combine(to, (mesh == "" ? "" : mesh + "_") + "t" + t.ToString("00") + (n > 0 ? "_" + (n + 1) : ""));
            x.Png = stem + ".png";
            bool alpha = HasAlpha(b, 48);
            Save(b, 48, w, h, x.Png, false);
            if (alpha) {
                x.AlphaPng = stem + "_alpha.png";
                Save(b, 48, w, h, x.AlphaPng, true);
            }
            Describe(stem, mesh, t, w, h, b, Tiny(b, 48, w, h));
            File.Delete(p);
            l.Add(x);
        }
        return l;
    }

    // the same, for the library: a picture that's already there is only pointed to, which also saves the time to write it
    public static int ConvertShared(string dir, string mesh, string shared, Action<string, string> link) {
        int n = 0;
        var seen = new HashSet<string>();
        var slots = new Dictionary<int, int>();
        foreach (var p in Directory.GetFiles(dir, "*.wwmtex").OrderBy(x => x)) {
            var b = File.ReadAllBytes(p);
            File.Delete(p);
            if (!IsTex(b, out int w, out int h)) {
                Damaged(p);
                continue;
            }
            int t = BitConverter.ToInt32(b, 20);
            var hash = w + "x" + h + "_" + System.Convert.ToHexString(SHA256.HashData(b.AsSpan(48)))[..32];
            if (!seen.Add(t + hash))
                continue;
            int k = slots[t] = slots.GetValueOrDefault(t) + 1;
            var stem = Path.Combine(dir, mesh + "_t" + t.ToString("00") + (k > 1 ? "_" + k : ""));
            string a = Path.Combine(shared, hash + ".png"), q = Path.Combine(shared, hash + "_alpha.png");
            bool alpha = HasAlpha(b, 48);
            void Once(string f, bool al) {
                if (File.Exists(f))
                    return;
                Save(b, 48, w, h, f + ".new", al);
                File.Move(f + ".new", f, true);
            }
            Once(a, false);
            link(a, stem + ".png");
            if (alpha) {
                Once(q, true);
                link(q, stem + "_alpha.png");
            }
            Describe(stem, mesh, t, w, h, b);
            n++;
        }
        return n;
    }

    // someone's own picture for a w x h slot: kept as it is when the shape matches, otherwise stretched to fit
    public static void Fit(string from, string png, int w, int h) {
        using var i = Picture(from);
        bool same = Math.Abs((double)i.Width / i.Height - (double)w / h) < .01 && i.Width <= 4096 && i.Height <= 4096;
        using var r = Resize(i, same ? i.Width : w, same ? i.Height : h);
        r.Save(png, ImageFormat.Png);
    }

    static void Save(byte[] b, int o, int w, int h, string p, bool alpha) {
        using var bm = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        var d = bm.LockBits(new(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        fixed (byte* s0 = b)
            for (int y = 0; y < h; y++) {
                byte* s = s0 + o + (long)y * w * 4, q = (byte*)d.Scan0 + (long)y * d.Stride;
                for (int x = 0; x < w; x++, s += 4, q += 3)
                    if (alpha)
                        q[0] = q[1] = q[2] = s[3];
                    else {
                        q[0] = s[2];
                        q[1] = s[1];
                        q[2] = s[0];
                    }
            }
        bm.UnlockBits(d);
        bm.Save(p, ImageFormat.Png);
    }

    static Bitmap Resize(Bitmap b, int w, int h) {
        var r = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(r);
        using var x = new ImageAttributes();
        x.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        g.DrawImage(b, new Rectangle(0, 0, w, h), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel, x);
        return r;
    }

    static byte[] Read(string p, out int w, out int h, int tw = 0, int th = 0) {
        using var i0 = Picture(p);
        using var i = tw > 0 && (i0.Width != tw || i0.Height != th) ? Resize(i0, tw, th) : (Bitmap)i0.Clone();
        w = i.Width;
        h = i.Height;
        var r = new byte[w * h * 4];
        var d = i.LockBits(new(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        fixed (byte* q0 = r)
            for (int y = 0; y < h; y++) {
                byte* s = (byte*)d.Scan0 + (long)y * d.Stride, q = q0 + (long)y * w * 4;
                for (int x = 0; x < w; x++, s += 4, q += 4) {
                    q[0] = s[2];
                    q[1] = s[1];
                    q[2] = s[0];
                    q[3] = s[3];
                }
            }
        i.UnlockBits(d);
        return r;
    }

    static Bitmap Picture(string p) {
        try {
            return new Bitmap(p);
        } catch (Exception e) when (e is ArgumentException or OutOfMemoryException or ExternalException) {
            throw new UserError(Path.GetFileName(p)
            + " can't be read as a picture. Save it again as a normal .png.", e);
        }
    }

    // PNG (plus the separate alpha picture, if the texture had one) → uncompressed DDS with a full mip chain
    public static void ToDds(string png, string alphaPng, bool srgb, string dds, bool ownAlpha = false) {
        var a = Read(png, out int w, out int h);
        if (alphaPng != null && File.Exists(alphaPng)) {
            var m = Read(alphaPng, out _, out _, w, h);
            for (int i = 0; i < a.Length; i += 4)
                a[i + 3] = m[i];
        } else if (!ownAlpha)
            for (int i = 3; i < a.Length; i += 4)
                a[i] = 255;
        SafeFile.Make(dds, to => WriteDds(to, a, w, h, srgb));
    }

    static void WriteDds(Stream to, byte[] a, int w, int h, bool srgb) {
        int mips = 1 + (int)Math.Floor(Math.Log2(Math.Max(w, h)));
        using var f = new BinaryWriter(to);
        f.Write(0x20534444);
        f.Write(124);
        f.Write(0x2100F);
        f.Write(h);
        f.Write(w);
        f.Write(w * 4);
        f.Write(0);
        f.Write(mips);
        f.Write(new byte[44]);
        f.Write(32);
        f.Write(4);
        f.Write(Encoding.ASCII.GetBytes("DX10"));
        f.Write(new byte[20]);
        f.Write(0x401008);
        f.Write(new byte[16]);
        f.Write(srgb ? 29 : 28);
        f.Write(3);
        f.Write(0);
        f.Write(1);
        f.Write(0);
        for (int k = 0; ; k++) {
            f.Write(a);
            if (k == mips - 1)
                break;
            int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2);
            var c = new byte[nw * nh * 4];
            int ow = w, oh = h;
            var src = a;
            Parallel.For(0, nh,
                y => {
                    for (int x = 0; x < nw; x++)
                        for (int q = 0; q < 4; q++) {
                            int x0 = Math.Min(2 * x, ow - 1), x1 = Math.Min(2 * x + 1, ow - 1),
                        y0 = Math.Min(2 * y, oh - 1),
                        y1 = Math.Min(2 * y + 1, oh - 1);
                            c[(y * nw + x) * 4
                                + q] = (byte)((src[(y0 * ow + x0) * 4 + q] + src[(y0 * ow + x1) * 4 + q] + src[(y1 * ow + x0) * 4 + q] + src[(y1 * ow + x1) * 4 + q]
                                + 2) / 4);
                        }
                });
            a = c;
            w = nw;
            h = nh;
        }
    }

    // the same for two pictures only when every pixel is; null for a picture that's nearly one colour, since that says nothing
    public static string Look(Bitmap b) {
        var p = new byte[b.Width * b.Height * 3];
        var d = b.LockBits(new(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        for (int y = 0; y < b.Height; y++)
            Marshal.Copy(d.Scan0 + y * d.Stride, p, y * b.Width * 3, b.Width * 3);
        b.UnlockBits(d);
        double spread = 0;
        for (int c = 0; c < 3; c++) {
            double sum = 0, sq = 0;
            for (int i = c; i < p.Length; i += 3) {
                sum += p[i];
                sq += p[i] * p[i];
            }
            double n = p.Length / 3, mid = sum / n;
            spread += Math.Sqrt(Math.Max(0, sq / n - mid * mid)) / 3;
        }
        return spread < 8 ? null : b.Width + "x" + b.Height + System.Convert.ToHexString(SHA256.HashData(p));
    }

    public static Bitmap Small(string f) {
        var b = File.ReadAllBytes(f);
        if (!IsTex(b, out int w, out int h))
            return null;
        var p = Path.GetTempFileName();
        try {
            Save(b, 48, w, h, p, false);
            return Open(p);
        } finally { File.Delete(p); }
    }

    public static void DdsToPng(string f, string png, string file) {
        var b = Dds.Read(f, out int w, out int h, out bool srgb);
        bool alpha = HasAlpha(b, 0);
        if (alpha && File.Exists(png[..^4] + "_alpha.png"))
            throw new UserError(Path.GetFileName(png)[..^4] + "_alpha.png already exists. Move it away first.");
        Save(b, 0, w, h, png, false);
        if (alpha)
            Save(b, 0, w, h, png[..^4] + "_alpha.png", true);
        if (file != null)
            File.WriteAllText(Path.ChangeExtension(png, ".json"), JsonSerializer.Serialize(new { file, w, h, srgb }));
    }
}
