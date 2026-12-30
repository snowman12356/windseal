using System.Runtime.InteropServices;
using System.Text;
namespace WwmTool;

// reads any .dds the graphics card understands (BC7 included) by letting it draw the picture
public static unsafe class Dds {
    [DllImport("d3d11")]
    static extern int D3D11CreateDevice(nint ad, int type, nint sw, uint flags, int* fl, uint nfl, uint sdk, out nint dev, out int got, out nint ctx);

    static readonly byte[] VS = { 68, 88, 66, 67, 74, 169, 159, 151, 54, 220, 19, 224, 235, 31, 234, 183, 192, 170, 154, 77, 1, 0, 0, 0, 124, 2, 0, 0, 5, 0, 0, 0,
        52, 0, 0, 0, 160, 0, 0, 0, 212, 0, 0, 0, 8, 1, 0, 0, 224, 1, 0, 0, 82, 68, 69, 70, 100, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 60, 0, 0, 0, 0, 5, 254,
        255, 0, 1, 0, 0, 60, 0, 0, 0, 82, 68, 49, 49, 60, 0, 0, 0, 24, 0, 0, 0, 32, 0, 0, 0, 40, 0, 0, 0, 36, 0, 0, 0, 12, 0, 0, 0, 0, 0, 0, 0, 77, 105, 99, 114,
        111, 115, 111, 102, 116, 32, 40, 82, 41, 32, 72, 76, 83, 76, 32, 83, 104, 97, 100, 101, 114, 32, 67, 111, 109, 112, 105, 108, 101, 114, 32, 49, 48, 46, 49,
        0, 73, 83, 71, 78, 44, 0, 0, 0, 1, 0, 0, 0, 8, 0, 0, 0, 32, 0, 0, 0, 0, 0, 0, 0, 6, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 1, 1, 0, 0, 83, 86, 95, 86, 101, 114,
        116, 101, 120, 73, 68, 0, 79, 83, 71, 78, 44, 0, 0, 0, 1, 0, 0, 0, 8, 0, 0, 0, 32, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 15, 0, 0, 0, 83,
        86, 95, 80, 111, 115, 105, 116, 105, 111, 110, 0, 83, 72, 69, 88, 208, 0, 0, 0, 80, 0, 1, 0, 52, 0, 0, 0, 106, 8, 0, 1, 96, 0, 0, 4, 18, 16, 16, 0, 0, 0, 0,
        0, 6, 0, 0, 0, 103, 0, 0, 4, 242, 32, 16, 0, 0, 0, 0, 0, 1, 0, 0, 0, 104, 0, 0, 2, 1, 0, 0, 0, 32, 0, 0, 10, 50, 0, 16, 0, 0, 0, 0, 0, 6, 16, 16, 0, 0, 0,
        0, 0, 2, 64, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 55, 0, 0, 15, 50, 0, 16, 0, 0, 0, 0, 0, 70, 0, 16, 0, 0, 0, 0, 0, 2, 64, 0, 0, 3, 0, 0,
        0, 253, 255, 255, 255, 0, 0, 0, 0, 0, 0, 0, 0, 2, 64, 0, 0, 255, 255, 255, 255, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 43, 0, 0, 5, 50, 32, 16, 0, 0, 0, 0, 0,
        70, 0, 16, 0, 0, 0, 0, 0, 54, 0, 0, 8, 194, 32, 16, 0, 0, 0, 0, 0, 2, 64, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 128, 63, 62, 0, 0, 1, 83, 84, 65,
        84, 148, 0, 0, 0, 5, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 },
        PS = { 68, 88, 66, 67, 82, 241, 73, 29, 123, 187, 47, 170, 90, 15, 45, 119, 90, 136, 220, 182, 1, 0, 0, 0, 108, 2, 0, 0, 5, 0, 0, 0, 52, 0, 0, 0, 196, 0, 0,
            0, 248, 0, 0, 0, 44, 1, 0, 0, 208, 1, 0, 0, 82, 68, 69, 70, 136, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 60, 0, 0, 0, 0, 5, 255, 255, 0, 1, 0, 0,
            94, 0, 0, 0, 82, 68, 49, 49, 60, 0, 0, 0, 24, 0, 0, 0, 32, 0, 0, 0, 40, 0, 0, 0, 36, 0, 0, 0, 12, 0, 0, 0, 0, 0, 0, 0, 92, 0, 0, 0, 2, 0, 0, 0, 5, 0, 0,
            0, 4, 0, 0, 0, 255, 255, 255, 255, 0, 0, 0, 0, 1, 0, 0, 0, 13, 0, 0, 0, 116, 0, 77, 105, 99, 114, 111, 115, 111, 102, 116, 32, 40, 82, 41, 32, 72, 76,
            83, 76, 32, 83, 104, 97, 100, 101, 114, 32, 67, 111, 109, 112, 105, 108, 101, 114, 32, 49, 48, 46, 49, 0, 171, 171, 73, 83, 71, 78, 44, 0, 0, 0, 1, 0,
            0, 0, 8, 0, 0, 0, 32, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 15, 3, 0, 0, 83, 86, 95, 80, 111, 115, 105, 116, 105, 111, 110, 0, 79,
            83, 71, 78, 44, 0, 0, 0, 1, 0, 0, 0, 8, 0, 0, 0, 32, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 15, 0, 0, 0, 83, 86, 95, 84, 97, 114, 103,
            101, 116, 0, 171, 171, 83, 72, 69, 88, 156, 0, 0, 0, 80, 0, 0, 0, 39, 0, 0, 0, 106, 8, 0, 1, 88, 24, 0, 4, 0, 112, 16, 0, 0, 0, 0, 0, 85, 85, 0, 0, 100,
            32, 0, 4, 50, 16, 16, 0, 0, 0, 0, 0, 1, 0, 0, 0, 101, 0, 0, 3, 242, 32, 16, 0, 0, 0, 0, 0, 104, 0, 0, 2, 1, 0, 0, 0, 27, 0, 0, 5, 50, 0, 16, 0, 0, 0, 0,
            0, 70, 16, 16, 0, 0, 0, 0, 0, 54, 0, 0, 8, 194, 0, 16, 0, 0, 0, 0, 0, 2, 64, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 45, 0, 0, 137, 194,
            0, 0, 128, 67, 85, 21, 0, 242, 32, 16, 0, 0, 0, 0, 0, 70, 14, 16, 0, 0, 0, 0, 0, 70, 126, 16, 0, 0, 0, 0, 0, 62, 0, 0, 1, 83, 84, 65, 84, 148, 0, 0, 0,
            4, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };

    [StructLayout(LayoutKind.Sequential)]
    struct T2 {
        public uint W, H, Mips, Arr;
        public int Fmt;
        public uint Count, Quality;
        public int Usage;
        public uint Bind, Cpu, Misc;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Sub {
        public nint P;
        public uint Row, Depth;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Vp {
        public float X, Y, W, H, A, B;
    }

    static nint V(nint o, int i) => ((nint*)*(nint*)o)[i];

    static void Ok(int hr, string what) {
        if (hr < 0)
            throw new UserError("The graphics card couldn't read this picture (" + what + ").");
    }

    static void Rel(nint o) {
        if (o != 0)
            ((delegate* unmanaged<nint, uint>)V(o, 2))(o);
    }

    // how many bits a dot takes in memory, 0 for a kind that can't be read here. The card copies that much whatever the file holds, so a wrong
    // number makes it read past the end of the file
    static int Bits(int fmt) =>
        fmt switch {
            >= 1 and <= 4 => 128,
            >= 5 and <= 8 => 96,
            >= 9 and <= 18 => 64,
            >= 23 and <= 43 or 67 or >= 87 and <= 93 => 32,
            >= 48 and <= 54 or >= 56 and <= 59 or 85 or 86 or 115 => 16,
            >= 60 and <= 65 => 8,
            _ => 0
        };

    public static byte[] Read(string f, out int w, out int h, out bool srgb) {
        var b = File.ReadAllBytes(f);
        if (b.Length < 128 || BitConverter.ToUInt32(b) != 0x20534444)
            throw new UserError(Path.GetFileName(f) + " isn't a DDS picture.");
        h = BitConverter.ToInt32(b, 12);
        w = BitConverter.ToInt32(b, 16);
        if (w < 1 || h < 1 || w > 16384 || h > 16384)
            throw new UserError(Path.GetFileName(f) + " has an odd size.");
        int o = 128, fmt;
        uint pf = BitConverter.ToUInt32(b, 80);
        var cc = Encoding.ASCII.GetString(b, 84, 4);
        if ((pf & 4) != 0) {
            if (cc == "DX10") {
                if (b.Length < 148)
                    throw new UserError(Path.GetFileName(f) + " is cut short.");
                fmt = BitConverter.ToInt32(b, 128);
                o = 148;
            } else
                fmt = cc switch {
                    "DXT1" => 71,
                    "DXT2" or "DXT3" => 74,
                    "DXT4" or "DXT5" => 77,
                    "ATI1" or "BC4U" => 80,
                    "ATI2" or "BC5U" => 83,
                    _ => throw new UserError("This DDS type (" + cc + ") isn't supported.")
                };
        } else if (BitConverter.ToInt32(b, 88) == 32)
            fmt = BitConverter.ToUInt32(b, 92) == 0xff ? 28 : 87;
        else
            throw new UserError("This DDS type isn't supported.");
        bool bc = fmt is >= 70 and <= 84 or >= 94 and <= 99;
        int bs = fmt is >= 70 and <= 72 or >= 79 and <= 81 ? 8 : 16;
        if (!bc && Bits(fmt) == 0)
            throw new UserError("This DDS type (format " + fmt + ") isn't supported.");
        int row = bc ? Math.Max(1, (w + 3) / 4) * bs : w * (Bits(fmt) / 8);
        long need = (long)row * (bc ? Math.Max(1, (h + 3) / 4) : h);
        if (b.Length < o + need)
            throw new UserError(Path.GetFileName(f) + " is cut short.");
        srgb = fmt is 29 or 72 or 75 or 78 or 91 or 93 or 99;
        int rf = srgb ? 29 : 28;
        nint dev = 0, ctx = 0, t = 0, srv = 0, rt = 0, rtv = 0, st = 0, vs = 0, ps = 0;
        // block formats need sizes in fours; a few tiny textures break that rule, so pad and crop
        int pw = bc ? (w + 3) & ~3 : w, ph = bc ? (h + 3) & ~3 : h;
        try {
            int hr = D3D11CreateDevice(0, 1, 0, 0, null, 0, 7, out dev, out _, out ctx);
            if (hr < 0)
                Ok(D3D11CreateDevice(0, 5, 0, 0, null, 0, 7, out dev, out _, out ctx), "start");
            fixed (byte* pb = b, pv = VS, pp = PS) {
                var d = new T2 { W = (uint)pw, H = (uint)ph, Mips = 1, Arr = 1, Fmt = fmt, Count = 1, Usage = 1, Bind = 8 };
                var sd = new Sub { P = (nint)(pb + o), Row = (uint)row };
                var mk = (delegate* unmanaged<nint, T2*, Sub*, nint*, int>)V(dev, 5);
                Ok(mk(dev, &d, &sd, &t), "format " + fmt);
                Ok(((delegate* unmanaged<nint, nint, void*, nint*, int>)V(dev, 7))(dev, t, null, &srv), "view");
                var r = d;
                r.Fmt = rf;
                r.Usage = 0;
                r.Bind = 32;
                Ok(mk(dev, &r, null, &rt), "target");
                Ok(((delegate* unmanaged<nint, nint, void*, nint*, int>)V(dev, 9))(dev, rt, null, &rtv), "target view");
                r.Bind = 0;
                r.Usage = 3;
                r.Cpu = 0x20000;
                Ok(mk(dev, &r, null, &st), "copy");
                Ok(((delegate* unmanaged<nint, void*, nint, nint, nint*, int>)V(dev, 12))(dev, pv, VS.Length, 0, &vs), "shader");
                Ok(((delegate* unmanaged<nint, void*, nint, nint, nint*, int>)V(dev, 15))(dev, pp, PS.Length, 0, &ps), "shader");
                var vp = new Vp { W = pw, H = ph, B = 1 };
                ((delegate* unmanaged<nint, uint, nint*, nint, void>)V(ctx, 33))(ctx, 1, &rtv, 0);
                ((delegate* unmanaged<nint, uint, Vp*, void>)V(ctx, 44))(ctx, 1, &vp);
                ((delegate* unmanaged<nint, int, void>)V(ctx, 24))(ctx, 4);
                ((delegate* unmanaged<nint, nint, nint, uint, void>)V(ctx, 11))(ctx, vs, 0, 0);
                ((delegate* unmanaged<nint, nint, nint, uint, void>)V(ctx, 9))(ctx, ps, 0, 0);
                ((delegate* unmanaged<nint, uint, uint, nint*, void>)V(ctx, 8))(ctx, 0, 1, &srv);
                ((delegate* unmanaged<nint, uint, uint, void>)V(ctx, 13))(ctx, 3, 0);
                ((delegate* unmanaged<nint, nint, nint, void>)V(ctx, 47))(ctx, st, rt);
                Sub m;
                Ok(((delegate* unmanaged<nint, nint, uint, int, uint, Sub*, int>)V(ctx, 14))(ctx, st, 0, 1, 0, &m), "read");
                var x = new byte[w * h * 4];
                for (int y = 0; y < h; y++)
                    Marshal.Copy(m.P + (nint)((long)y * m.Row), x, y * w * 4, w * 4);
                ((delegate* unmanaged<nint, nint, uint, void>)V(ctx, 15))(ctx, st, 0);
                return x;
            }
        } finally { foreach (var q in new[] { ps, vs, st, rtv, rt, srv, t, ctx, dev }) Rel(q); }
    }
}
