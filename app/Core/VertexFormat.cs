using System.Numerics;
namespace WwmTool;

public static class Fmt {
    public static int Size(int f) =>
        f switch {
            2 or 3 or 4 => 16,
            6 or 7 or 8 => 12,
            10 or 11 or 12 or 13 or 14 or 16 or 17 => 8,
            24 or 25 or 28 or 30 or 31 or 32 or 34 or 35 or 36 or 37 or 41 or 42 or 87 => 4,
            49 or 50 or 51 or 54 or 56 or 57 => 2,
            61 or 62 => 1,
            _ => throw new UserError("Vertex format " + f + " isn't supported yet.")
        };

    public static int Parts(int f) =>
        f switch {
            6 or 7 or 8 => 3,
            16 or 17 or 34 or 35 or 36 or 37 or 49 or 50 or 51 => 2,
            41 or 42 or 54 or 56 or 57 or 61 or 62 => 1,
            _ => 4
        };

    static float H(byte[] b, int o) => (float)BitConverter.ToHalf(b, o);
    static float S(int v, float m) => Math.Max(-1, v / m);

    public static Vector4 Read(byte[] b, int o, int f) {
        float F(int i) => BitConverter.ToSingle(b, o + 4 * i);
        ushort U(int i) => BitConverter.ToUInt16(b, o + 2 * i);
        short I(int i) => BitConverter.ToInt16(b, o + 2 * i);
        uint q = Size(f) >= 4 ? BitConverter.ToUInt32(b, o) : 0;
        return f switch {
            2 => new(F(0), F(1), F(2), F(3)),
            6 => new(F(0), F(1), F(2), 1),
            16 => new(F(0), F(1), 0, 0),
            41 => new(F(0), 0, 0, 0),
            10 => new(H(b, o), H(b, o + 2), H(b, o + 4), H(b, o + 6)),
            11 => new(U(0) / 65535f, U(1) / 65535f, U(2) / 65535f, U(3) / 65535f),
            12 => new(U(0), U(1), U(2), U(3)),
            13 => new(S(I(0), 32767), S(I(1), 32767), S(I(2), 32767), S(I(3), 32767)),
            24 => new((q & 1023) / 1023f, (q >> 10 & 1023) / 1023f, (q >> 20 & 1023) / 1023f, (q >> 30) / 3f),
            28 => new(b[o] / 255f, b[o + 1] / 255f, b[o + 2] / 255f, b[o + 3] / 255f),
            30 => new(b[o], b[o + 1], b[o + 2], b[o + 3]),
            31 => new(S((sbyte)b[o], 127), S((sbyte)b[o + 1], 127), S((sbyte)b[o + 2], 127), S((sbyte)b[o + 3], 127)),
            87 => new(b[o + 2] / 255f, b[o + 1] / 255f, b[o] / 255f, b[o + 3] / 255f),
            34 => new(H(b, o), H(b, o + 2), 0, 0),
            35 => new(U(0) / 65535f, U(1) / 65535f, 0, 0),
            37 => new(S(I(0), 32767), S(I(1), 32767), 0, 0),
            _ => throw new UserError("Vertex format " + f + " isn't supported yet.")
        };
    }

    public static void Write(byte[] b, int o, int f, Vector4 v) {
        void F(int i, float x) => BitConverter.TryWriteBytes(b.AsSpan(o + 4 * i), x);
        void U(int i, float x) => BitConverter.TryWriteBytes(b.AsSpan(o + 2 * i), (ushort)Math.Clamp(MathF.Round(x), 0, 65535));
        void I(int i, float x) => BitConverter.TryWriteBytes(b.AsSpan(o + 2 * i), (short)Math.Clamp(MathF.Round(x * 32767), -32767, 32767));
        void Hf(int i, float x) => BitConverter.TryWriteBytes(b.AsSpan(o + 2 * i), (Half)x);
        byte B(float x) => (byte)Math.Clamp(MathF.Round(x), 0, 255);
        var c = new[] { v.X, v.Y, v.Z, v.W };
        switch (f) {
            case 2:
                for (int i = 0; i < 4; i++)
                    F(i, c[i]);
                break;
            case 6:
                for (int i = 0; i < 3; i++)
                    F(i, c[i]);
                break;
            case 16:
                F(0, v.X);
                F(1, v.Y);
                break;
            case 41:
                F(0, v.X);
                break;
            case 10:
                for (int i = 0; i < 4; i++)
                    Hf(i, c[i]);
                break;
            case 11:
                for (int i = 0; i < 4; i++)
                    U(i, c[i] * 65535);
                break;
            case 12:
                for (int i = 0; i < 4; i++)
                    U(i, c[i]);
                break;
            case 13:
                for (int i = 0; i < 4; i++)
                    I(i, c[i]);
                break;
            case 24: {
                    uint q(float x, int m) => (uint)Math.Clamp(MathF.Round(x * m), 0, m);
                    BitConverter.TryWriteBytes(b.AsSpan(o), q(v.X, 1023) | q(v.Y, 1023) << 10 | q(v.Z, 1023) << 20 | q(v.W, 3) << 30);
                    break;
                }
            case 28:
                for (int i = 0; i < 4; i++)
                    b[o + i] = B(c[i] * 255);
                break;
            case 30:
                for (int i = 0; i < 4; i++)
                    b[o + i] = B(c[i]);
                break;
            case 31:
                for (int i = 0; i < 4; i++)
                    b[o + i] = (byte)(sbyte)Math.Clamp(MathF.Round(c[i] * 127), -127, 127);
                break;
            case 87:
                b[o] = B(v.Z * 255);
                b[o + 1] = B(v.Y * 255);
                b[o + 2] = B(v.X * 255);
                b[o + 3] = B(v.W * 255);
                break;
            case 34:
                Hf(0, v.X);
                Hf(1, v.Y);
                break;
            case 35:
                U(0, v.X * 65535);
                U(1, v.Y * 65535);
                break;
            case 37:
                I(0, v.X);
                I(1, v.Y);
                break;
            default:
                throw new UserError("Vertex format " + f + " isn't supported yet.");
        }
    }
}
