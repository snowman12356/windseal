using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
namespace WwmTool;

// The way out: a .glb for Blender
public partial class GameMesh {
    // ---------- out: one .glb with every mesh, its skeleton as named bones, and its colour picture
    public static void ToGlb(string file, List<(GameMesh m, string name, string png)> all) {
        var bin = new MemoryStream();
        var views = new List<object>();
        var acc = new List<object>();
        var meshes = new List<object>();
        var nodes = new List<object>();
        var skins = new List<object>();
        var mats = new List<object>();
        var texs = new List<object>();
        var imgs = new List<object>();
        var top = new List<int>();
        int View(byte[] b, int target) {
            while (bin.Length % 4 != 0)
                bin.WriteByte(0);
            int o = (int)bin.Length;
            bin.Write(b);
            views.Add(target == 0 ? new {
                buffer = 0, byteOffset = o, byteLength = b.Length
            } : new {
                buffer = 0, byteOffset = o, byteLength = b.Length, target
            });
            return views.Count - 1;
        }
        int Floats(float[] f, string type, bool box = false) {
            int k = type switch {
                "VEC2" => 2,
                "VEC3" => 3,
                "MAT4" => 16,
                _ => 4
            };
            var v = View(MemoryMarshal.AsBytes(f.AsSpan()).ToArray(), type == "MAT4" ? 0 : 34962);
            if (box) {
                var lo = Enumerable.Repeat(float.MaxValue, k).ToArray();
                var hi = Enumerable.Repeat(float.MinValue, k).ToArray();
                for (int i = 0; i < f.Length; i++) {
                    lo[i % k] = Math.Min(lo[i % k], f[i]);
                    hi[i % k] = Math.Max(hi[i % k], f[i]);
                }
                acc.Add(new {
                    bufferView = v, componentType = 5126, count = f.Length / k, type, min = lo, max = hi
                });
            } else
                acc.Add(new {
                    bufferView = v, componentType = 5126, count = f.Length / k, type
                });
            return acc.Count - 1;
        }
        foreach (var (m, name, png) in all) {
            int n = m.Count;
            var P = new float[n * 3];
            for (int i = 0; i < n; i++) {
                var p = m.Pos(i);
                (P[3 * i], P[3 * i + 1], P[3 * i + 2]) = (p.X, p.Y, p.Z);
            }
            var at = new Dictionary<string, int> { ["POSITION"] = Floats(P, "VEC3", true) };
            var ne = m.El("NORMAL");
            if (ne != null) {
                var f = new float[n * 3];
                for (int i = 0; i < n; i++) {
                    var d = N(m.Dir(ne, i));
                    (f[3 * i], f[3 * i + 1], f[3 * i + 2]) = (d.X, d.Y, d.Z);
                }
                at["NORMAL"] = Floats(f, "VEC3");
            }
            for (int u = 0; u < 2; u++)
                if (m.El("TEXCOORD", u) != null) {
                    var f = new float[n * 2];
                    for (int i = 0; i < n; i++) {
                        var d = m.Uv(i, u);
                        (f[2 * i], f[2 * i + 1]) = (d.X, d.Y);
                    }
                    at["TEXCOORD_" + u] = Floats(f, "VEC2");
                }
            int skin = -1;
            if (m.Skinned) {
                var J = new ushort[n * 4];
                var W = new float[n * 4];
                var sum = new Dictionary<int, (Vector3 p, float w)>();
                for (int i = 0; i < n; i++) {
                    var (j, w) = m.Skin(i);
                    float t = w.Sum();
                    if (t <= 0) {
                        w = new[] { 1f, 0, 0, 0 };
                        t = 1;
                    }
                    for (int k = 0; k < 4; k++) {
                        W[4 * i + k] = w[k] / t;
                        J[4 * i + k] = (ushort)(w[k] > 0 ? j[k] : 0);
                        if (w[k] > 0) {
                            var o = sum.GetValueOrDefault(j[k]);
                            sum[j[k]] = (o.p + m.Pos(i) * w[k], o.w + w[k]);
                        }
                    }
                }
                int nb = sum.Keys.Max() + 1;
                at["JOINTS_0"] = Acc(View(MemoryMarshal.AsBytes(J.AsSpan()).ToArray(), 34962), 5123, n, "VEC4");
                at["WEIGHTS_0"] = Floats(W, "VEC4");
                int root = nodes.Count;
                var kids = Enumerable.Range(root + 1, nb).ToArray();
                nodes.Add(new {
                    name = m.Id + "_bones", children = kids
                });
                var ibm = new float[nb * 16];
                for (int b = 0; b < nb; b++) {
                    var c = sum.TryGetValue(b, out var q) ? q.p / q.w : Vector3.Zero;
                    nodes.Add(new {
                        name = m.Id + "_bone_" + b.ToString("000"), translation = new[] { c.X, c.Y, c.Z }
                    });
                    int z = 16 * b;
                    ibm[z] = ibm[z + 5] = ibm[z + 10] = ibm[z + 15] = 1;
                    (ibm[z + 12], ibm[z + 13], ibm[z + 14]) = (-c.X, -c.Y, -c.Z);
                }
                top.Add(root);
                skins.Add(new {
                    name = m.Id, joints = kids, inverseBindMatrices = Floats(ibm, "MAT4"), skeleton = root
                });
                skin = skins.Count - 1;
            }
            int Acc(int v, int ct, int cn, string type) {
                acc.Add(new {
                    bufferView = v, componentType = ct, count = cn, type
                });
                return acc.Count - 1;
            }
            bool flip = m.Flip();
            int tex = -1;
            if (png != null) {
                imgs.Add(new {
                    bufferView = View(File.ReadAllBytes(png), 0), mimeType = "image/png", name = Path.GetFileNameWithoutExtension(png)
                });
                texs.Add(new {
                    source = imgs.Count - 1
                });
                tex = texs.Count - 1;
            }
            var prims = new List<object>();
            for (int k = 0; k < m.Ranges.Count; k++) {
                var r = m.Ranges[k];
                var ix = new List<uint>();
                for (int i = r.First; i + 2 < r.First + r.Count; i += 3) {
                    uint a = m.Index[i], b = m.Index[i + 1], c = m.Index[i + 2];
                    if (a == b || b == c || a == c || a >= n || b >= n || c >= n)
                        continue;
                    ix.Add(a);
                    ix.Add(flip ? c : b);
                    ix.Add(flip ? b : c);
                }
                if (ix.Count == 0)
                    continue;
                mats.Add(tex >= 0 ? new {
                    name = m.Id + "_part" + k, doubleSided = true, pbrMetallicRoughness = (object)new {
                        baseColorTexture = new {
                            index = tex
                        }, metallicFactor = 0.0, roughnessFactor = 0.8
                    }
                } : new {
                    name = m.Id + "_part" + k, doubleSided = true, pbrMetallicRoughness = (object)new {
                        metallicFactor = 0.0, roughnessFactor = 0.8
                    }
                });
                prims.Add(new {
                    attributes = at, indices = Acc(View(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(ix)).ToArray(), 34963), 5125, ix.Count, "SCALAR"),
                    material = mats.Count - 1
                });
            }
            if (prims.Count == 0)
                continue;
            meshes.Add(new {
                name = m.Id + (name == m.Id ? "" : " " + name), primitives = prims
            });
            nodes.Add(skin >= 0 ? new {
                name = m.Id + (name == m.Id ? "" : " " + name), mesh = meshes.Count - 1, skin
            } : new {
                name = m.Id + (name == m.Id ? "" : " " + name), mesh = meshes.Count - 1
            });
            top.Add(nodes.Count - 1);
        }
        if (meshes.Count == 0)
            throw new Exception("There was nothing to put in the file.");
        while (bin.Length % 4 != 0)
            bin.WriteByte(0);
        var g = new Dictionary<string, object> {
            ["asset"] = new { version = "2.0", generator = "Windseal" }, ["scene"] = 0, ["scenes"] = new[] { new { nodes = top } }, ["nodes"] = nodes,
            ["meshes"] = meshes, ["materials"] = mats, ["accessors"] = acc, ["bufferViews"] = views, ["buffers"] = new[] { new { byteLength = bin.Length } }
        };
        if (skins.Count > 0)
            g["skins"] = skins;
        if (imgs.Count > 0) {
            g["images"] = imgs;
            g["textures"] = texs;
        }
        var js = JsonSerializer.SerializeToUtf8Bytes(g);
        SafeFile.Make(file, to => WriteGlb(to, js, bin.ToArray()));
    }

    static void WriteGlb(Stream to, byte[] js, byte[] bin) {
        int pad = (4 - js.Length % 4) % 4;
        using var w2 = new BinaryWriter(to);
        w2.Write(0x46546C67);
        w2.Write(2);
        w2.Write((uint)(12 + 8 + js.Length + pad + 8 + bin.Length));
        w2.Write(js.Length + pad);
        w2.Write(0x4E4F534A);
        w2.Write(js);
        w2.Write(Encoding.ASCII.GetBytes(new string(' ', pad)));
        w2.Write((int)bin.Length);
        w2.Write(0x004E4942);
        w2.Write(bin);
    }
}
