using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;
namespace WwmTool;

// Small pictures of things: the thing itself with its colours on, not just its flat texture
public static class Thumbs {
    public static Color Back = Color.Black;   // the window sets its own
    const int Px = 192;

    public static Bitmap Flat(string png) {
        var b = new Bitmap(Px, Px, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(b);
        g.Clear(Back);
        if (png == null)
            return b;
        using var i = new Bitmap(png);
        float k = Math.Min((float)Px / i.Width, (float)Px / i.Height);
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.DrawImage(i, (Px - i.Width * k) / 2, (Px - i.Height * k) / 2, i.Width * k, i.Height * k);
        return b;
    }

    // one triangle with its picture on, or grey without one, where nothing nearer is. Returns how many dots it drew; ids notes whose they are
    internal static int Fill(Vector3 A, Vector3 B, Vector3 C, Vector2 ua, Vector2 ub, Vector2 uc, byte[] tex, int tw, int th, float lit, int w, int h, float[] depth, byte[] rgb,
        int[] ids = null, int id = 0) {
        float area = (B.X - A.X) * (C.Y - A.Y) - (C.X - A.X) * (B.Y - A.Y);
        int hit = 0, x0 = Math.Max(0, (int)Math.Min(A.X, Math.Min(B.X, C.X))), x1 = Math.Min(w - 1, (int)Math.Max(A.X, Math.Max(B.X, C.X)) + 1),
            y0 = Math.Max(0, (int)Math.Min(A.Y, Math.Min(B.Y, C.Y))), y1 = Math.Min(h - 1, (int)Math.Max(A.Y, Math.Max(B.Y, C.Y)) + 1);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++) {
                float fx = x + .5f, fy = y + .5f, wa = ((B.X - fx) * (C.Y - fy) - (C.X - fx) * (B.Y - fy)) / area,
                    wb = ((C.X - fx) * (A.Y - fy) - (A.X - fx) * (C.Y - fy)) / area, wc = 1 - wa - wb;
                if (wa < 0 || wb < 0 || wc < 0)
                    continue;
                float z = wa * A.Z + wb * B.Z + wc * C.Z;
                int at = y * w + x;
                if (z <= depth[at])
                    continue;
                depth[at] = z;
                hit++;
                if (ids != null)
                    ids[at] = id;
                float cr = 176, cg = 170, cb = 158;
                if (tex != null) {
                    var t = ua * wa + ub * wb + uc * wc;
                    if (float.IsFinite(t.X) && float.IsFinite(t.Y)) {
                        int tx = (int)((t.X - MathF.Floor(t.X)) * tw) % tw, ty = (int)((t.Y - MathF.Floor(t.Y)) * th) % th, q = (ty * tw + tx) * 3;
                        cb = tex[q];
                        cg = tex[q + 1];
                        cr = tex[q + 2];
                    }
                }
                rgb[3 * at] = (byte)Math.Min(255, cb * lit);
                rgb[3 * at + 1] = (byte)Math.Min(255, cg * lit);
                rgb[3 * at + 2] = (byte)Math.Min(255, cr * lit);
            }
        return hit;
    }

    public static Bitmap Render(GameMesh m, string png) {
        if (m == null)
            return null;
        int n = m.Count;
        var p = new Vector3[n];
        var turn = Matrix4x4.CreateRotationY(.45f) * Matrix4x4.CreateRotationX(.22f);
        var used = new HashSet<uint>();
        foreach (var r in m.Ranges)
            for (int i = r.First; i < r.First + r.Count; i++)
                if (m.Index[i] < n)
                    used.Add(m.Index[i]);
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        foreach (var i in used) {
            p[i] = Vector3.Transform(m.Pos((int)i), turn);
            if (!float.IsFinite(p[i].LengthSquared())) {
                p[i] = default;
                continue;
            }
            lo = Vector3.Min(lo, p[i]);
            hi = Vector3.Max(hi, p[i]);
        }
        float size = Math.Max(hi.X - lo.X, hi.Y - lo.Y);
        if (used.Count < 3 || !(size > 1e-6f))
            return null;
        float k = (Px - 12) / size;
        var mid = (lo + hi) / 2;
        int tw = 0, th = 0;
        byte[] tex = png == null ? null : Pixels(png, out tw, out th);
        bool uv = tex != null && m.El("TEXCOORD") != null;
        var depth = new float[Px * Px];
        Array.Fill(depth, float.MinValue);
        var o = new byte[Px * Px * 3];
        for (int i = 0; i < Px * Px; i++) {
            o[3 * i] = Back.B;
            o[3 * i + 1] = Back.G;
            o[3 * i + 2] = Back.R;
        }
        var light = Vector3.Normalize(new(.35f, .55f, 1));
        int hit = 0;
        foreach (var r in m.Ranges)
            for (int i = r.First; i + 2 < r.First + r.Count; i += 3) {
                uint a = m.Index[i], b = m.Index[i + 1], c = m.Index[i + 2];
                if (a >= n || b >= n || c >= n || a == b || b == c || a == c)
                    continue;
                Vector3 S(uint v) => new((p[v].X - mid.X) * k + Px / 2f, Px / 2f - (p[v].Y - mid.Y) * k, p[v].Z);
                Vector3 A = S(a), B = S(b), C = S(c);
                float area = (B.X - A.X) * (C.Y - A.Y) - (C.X - A.X) * (B.Y - A.Y);
                if (Math.Abs(area) < 1e-9f)
                    continue;
                var no = Vector3.Cross(p[b] - p[a], p[c] - p[a]);
                float len = no.Length();
                float lit = len > 0 ? .38f + .72f * Math.Abs(Vector3.Dot(no / len, light)) : .6f;
                Vector2 ua = default, ub = default, uc = default;
                if (uv) {
                    ua = m.Uv((int)a, 0);
                    ub = m.Uv((int)b, 0);
                    uc = m.Uv((int)c, 0);
                }
                hit += Fill(A, B, C, ua, ub, uc, uv ? tex : null, tw, th, lit, Px, Px, depth, o);
            }
        if (hit < 12)
            return null;
        var bm = new Bitmap(Px, Px, PixelFormat.Format24bppRgb);
        var d = bm.LockBits(new(0, 0, Px, Px), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        for (int y = 0; y < Px; y++)
            Marshal.Copy(o, y * Px * 3, d.Scan0 + y * d.Stride, Px * 3);
        bm.UnlockBits(d);
        return bm;
    }

    internal static byte[] Pixels(string png, out int w, out int h) {
        using var i = new Bitmap(png);
        float k = Math.Min(1, 512f / Math.Max(i.Width, i.Height));
        w = Math.Max(1, (int)(i.Width * k));
        h = Math.Max(1, (int)(i.Height * k));
        using var b = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(b)) {
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.DrawImage(i, 0, 0, w, h);
        }
        var d = b.LockBits(new(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        var o = new byte[w * h * 3];
        for (int y = 0; y < h; y++)
            Marshal.Copy(d.Scan0 + y * d.Stride, o, y * w * 3, w * 3);
        b.UnlockBits(d);
        return o;
    }
}
