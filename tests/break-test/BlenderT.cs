using System.Diagnostics;
namespace WwmTool;

// Every installed Blender runs the script Windseal gives it, without a window and without its own settings, and Windseal reads back
// what comes out. No game is needed: the meshes are made up. A new Blender that behaves differently shows up here.
public static partial class Drive {
    static void Run_blender() {
        // newest by number, also when the text order says otherwise
        var fake = Path.Combine(Root, "foundation");
        if (Directory.Exists(fake))
            Mods.Delete(fake);
        foreach (var v in new[] { "4.0", "10.0", "5.3", "4.10", "4.2" }) {
            Directory.CreateDirectory(Path.Combine(fake, "Blender " + v));
            File.WriteAllText(Path.Combine(fake, "Blender " + v, "blender.exe"), "not Blender");
        }
        var order = string.Join(" ", Shapes.Blenders(fake).Select(x => Path.GetFileName(Path.GetDirectoryName(x))[8..]));
        T("the newest Blender comes first", order == "10.0 5.3 4.10 4.2 4.0", order);
        T("none installed is none found", Shapes.Blenders(Path.Combine(Root, "nowhere")).Count == 0);

        var installed = Shapes.Blenders();
        if (installed.Count == 0) {
            Note("skipped: Blender isn't installed");
            return;
        }
        var master = Path.Combine(Root, "blender");
        if (Directory.Exists(master))
            Mods.Delete(master);
        Directory.CreateDirectory(master);
        Settings.Home = master + "\\";
        Synthetic(master);
        const string one = "0a1b2c3d", two = "0badcafe";
        foreach (var id in new[] { one, two })
            Png(Path.Combine(master, id + "_t00.png"), 256, 256, Color.FromArgb(20, 40, 200));
        Shapes.Write(new Settings(), master);

        foreach (var exe in installed) {
            var v = Path.GetFileName(Path.GetDirectoryName(exe));
            var set = Path.Combine(Root, "blender " + v);
            if (Directory.Exists(set))
                Mods.Delete(set);
            Mods.CopyDir(master, set);

            // runs the script, then what a person would do; returns what Blender said
            string Do(string then, string before = "") {
                var py = Path.Combine(set, "open in blender.py");
                IniText.Write(py, before + Shapes.Script(set) + "\n" + "def part(i): return next(a for a in bpy.context.scene.objects if a.name.startswith('Part ') and i in a.name)\n" + then + "\n");
                var i = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (var a in new[] { "-b", "--factory-startup", "--python-exit-code", "3", "--python", py })
                    i.ArgumentList.Add(a);
                using var p = System.Diagnostics.Process.Start(i);
                var said = p.StandardError.ReadToEndAsync();
                var text = p.StandardOutput.ReadToEnd() + said.Result;
                p.WaitForExit();
                return "exit " + p.ExitCode + "\n" + text;
            }
            bool Clean(string said) => said.StartsWith("exit 0") && !said.Contains("Traceback") && !said.Contains("Warning");
            string Tail(string said) => said.Length > 250 ? said[..8] + "…" + said[^240..] : said;
            List<string> Changed() => Shapes.Changed(set, Shapes.Back(set)).Select(x => x.m.Id).OrderBy(x => x).ToList();
            void Works(string what, string said, params string[] ids) {
                T(v + ", " + what + ": Blender has nothing to say against it", Clean(said), Tail(said));
                var err = Err(() => {
                    var got = Changed();
                    if (!got.SequenceEqual(ids))
                        throw new Exception("changed: " + string.Join(" ", got));
                    var (n, _) = Shapes.Try(set, Shapes.Back(set));
                    if (n != ids.Length)
                        throw new Exception(n + " can be made");
                });
                T(v + ", " + what + ": Windseal reads it and can make the mod", err == null, err);
            }

            Works("sent as it was", Do("bpy.ops.wwm.send()"));
            Works("opened again and one part moved", Do("for x in part('" + one + "').data.vertices: x.co.x *= 1.02\nbpy.ops.wwm.send()"), one);
            // a model of your own, with weights copied and with its own
            var sphere = "o = part('" + two + "')\n"
                + "bpy.ops.mesh.primitive_uv_sphere_add(radius=0.2, location=o.matrix_world @ o.data.vertices[0].co)\n"
                + "bpy.ops.wwm.mine('EXEC_DEFAULT', part=o.name, weights_from='COPY')\n"
                + "assert all(any(g.weight > 0 for g in x.groups) for x in o.data.vertices), 'points without bones'\n"
                + "bpy.ops.wwm.send()";
            Works("a model swapped in", Do(sphere), one, two);
            var own = "o = part('" + one + "')\n"
                + "m = o.copy(); m.data = o.data.copy(); m.name = 'my own'; bpy.context.scene.collection.objects.link(m)\n"
                + "for x in m.data.vertices: x.co.z *= 1.03\n"
                + "bpy.ops.object.select_all(action='DESELECT'); m.select_set(True); bpy.context.view_layer.objects.active = m\n"
                + "bpy.ops.wwm.mine('EXEC_DEFAULT', part=o.name, weights_from='KEEP')\n"
                + "bpy.ops.wwm.send()";
            Works("a model swapped in with its own weights", Do(own), one, two);

            var picture = "o = part('" + one + "')\n"
                + "m = o.copy(); m.data = o.data.copy(); m.name = 'my own'; bpy.context.scene.collection.objects.link(m)\n"
                + "im = bpy.data.images.new('red', 64, 64, alpha=True); im.pixels.foreach_set([0.8, 0.1, 0.1, 1.0] * 4096)\n"
                + "mat = bpy.data.materials.new('mine')\n"
                + "if bpy.app.version < (5, 0, 0): mat.use_nodes = True\n"
                + "t = mat.node_tree.nodes.new('ShaderNodeTexImage'); t.image = im\n"
                + "s = next(x for x in mat.node_tree.nodes if x.type == 'BSDF_PRINCIPLED'); mat.node_tree.links.new(t.outputs['Color'], s.inputs['Base Color'])\n"
                + "m.data.materials.clear(); m.data.materials.append(mat)\n"
                + "bpy.ops.object.select_all(action='DESELECT'); m.select_set(True); bpy.context.view_layer.objects.active = m\n"
                + "bpy.ops.wwm.mine('EXEC_DEFAULT', part=o.name, weights_from='KEEP')\n"
                + "bpy.ops.wwm.send()";
            var said = Do(picture);
            T(v + ", a model with a picture: Blender has nothing to say against it", Clean(said), Tail(said));
            var png = Path.Combine(set, one + "_t00.png");
            using (var now = new Bitmap(png)) {
                var c = now.GetPixel(128, 128);
                T(v + ", its picture takes the old one's place, at the old size", now.Width == 256 && c.R > 150 && c.B < 90, now.Width + " wide, " + c);
            }
            T(v + ", and the old picture is kept", File.Exists(Path.Combine(set, one + "_t00.original.png")));

            said = Do("bpy.ops.mesh.primitive_cube_add()\nbpy.context.active_object.name = 'left over'\nbpy.ops.wwm.send()");
            T(v + ": a model left lying around is named when sending", said.Contains("delete \"left over\""), Tail(said));
            T(v + ": and Windseal does turn it down", Friendly(Err(() => Shapes.Changed(set, Shapes.Back(set)))));

            File.Delete(Shapes.Back(set));
            said = Do("bpy.ops.wwm.send()", "import addon_utils\naddon_utils.disable('io_scene_gltf2')\n");
            T(v + ": it works with the glTF add-on switched off", Clean(said) && File.Exists(Shapes.Back(set)), Tail(said));

            // something it can't open: it says what, and Blender carries on
            File.WriteAllText(Shapes.Back(set), "not a shape");
            said = Do("print('still here')");
            T(v + ": a file it can't open is explained", said.StartsWith("exit 0") && said.Contains("Traceback") && said.Contains("still here"), Tail(said));

            // a set grabbed from the game, if there's one to try: WWMTOOL_TEST_SET
            if (Mine("WWMTOOL_TEST_SET") is not { } grabbed)
                continue;
            var master2 = set;
            set = Path.Combine(Root, "grabbed " + v);
            if (Directory.Exists(set))
                Mods.Delete(set);
            Mods.CopyDir(grabbed, set);
            File.Delete(Shapes.Back(set));
            Works("a grabbed set sent as it was", Do("bpy.ops.wwm.send()"));
            var first = Shapes.Near(set)[0].Id;
            Works("a grabbed set, one part moved", Do("for x in part('" + first + "').data.vertices: x.co.x *= 1.02\nbpy.ops.wwm.send()"), first);
            set = master2;
        }
    }
}
