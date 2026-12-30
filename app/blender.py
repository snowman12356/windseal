# Windseal's Blender script. Copyright (c) 2026 snowman12356. GPL-3.0-or-later: https://www.gnu.org/licenses/gpl-3.0.html
import addon_utils, array, bpy, glob, os, re, shutil, traceback
OUT = @OUT@
SRC = @SRC@
def nodes_of(mat):
    # every material has nodes from Blender 5.0, and asking whether it does is on the way out there
    return mat.node_tree.nodes if mat and mat.node_tree and (bpy.app.version >= (5, 0, 0) or mat.use_nodes) else []
# swap a part for the person's own model: it takes the part's ID, and the tool gives its points the nearest original bones
def picture_of(objs):
    for a in objs:
        for mat in a.data.materials:
            shader = next((x for x in nodes_of(mat) if x.type == 'BSDF_PRINCIPLED'), None)
            links = shader.inputs['Base Color'].links if shader else []
            if links and links[0].from_node.type == 'TEX_IMAGE' and links[0].from_node.image and links[0].from_node.image.size[0]: return links[0].from_node.image
    return None
class WWM_OT_mine(bpy.types.Operator):
    bl_idname = 'wwm.mine'; bl_label = 'Swap in my model'; bl_description = 'Replace this part with the model you have selected'; bl_options = {'UNDO'}
    part: bpy.props.StringProperty()
    weights_from: bpy.props.EnumProperty(name='Weights', items=[('KEEP', 'Keep my weights', 'Use the weighting your model already has on the original bone names'), ('COPY', 'Copy from original', 'Each point takes the bones of the nearest original point')])
    def mine_and_target(self, context):
        return bpy.data.objects.get(self.part), [a for a in context.selected_objects if a.type == 'MESH' and not part_id(a)]
    def invoke(self, context, event):
        target, mine = self.mine_and_target(context)
        if not target or not mine: return self.execute(context)
        self.weights_from = 'KEEP' if self.weighted(target, mine) else 'COPY'
        return context.window_manager.invoke_props_dialog(self, width=360)
    def weighted(self, target, mine):
        names = {g.name for g in target.vertex_groups}
        return sum(1 for a in mine for v in a.data.vertices if any(g.weight > 0 and a.vertex_groups[g.group].name in names for g in v.groups))
    def draw(self, context):
        target, mine = self.mine_and_target(context); c = self.layout.column()
        if not target or not mine: return
        total = sum(len(a.data.vertices) for a in mine); have = self.weighted(target, mine)
        c.label(text='%d of %d points are weighted to the original bones' % (have, total)); c.prop(self, 'weights_from', expand=True)
        if self.weights_from == 'KEEP' and have < total: c.label(text='The rest are copied from the original')
    def execute(self, context):
        import bmesh
        if context.object and context.object.mode != 'OBJECT': bpy.ops.object.mode_set(mode='OBJECT')
        target, mine = self.mine_and_target(context)
        if not target or not mine:
            self.report({'ERROR'}, 'Click your own model first, then press the button'); return {'CANCELLED'}
        mat = target.data.materials[0]; layers = [l.name for l in target.data.uv_layers]; picture = picture_of(mine)
        from mathutils.kdtree import KDTree
        bones = [g.name for g in target.vertex_groups]
        weights = [[(g.group, g.weight) for g in v.groups if g.weight > 0] for v in target.data.vertices]
        near = KDTree(len(weights))
        for v, w in zip(target.data.vertices, weights):
            if w: near.insert(v.co, v.index)
        near.balance()
        graph = context.evaluated_depsgraph_get()
        shaped = [(a, a.matrix_world.copy(), bpy.data.meshes.new_from_object(a.evaluated_get(graph))) for a in mine]
        for a, world, mesh in shaped:
            a.modifiers.clear(); a.parent = None; a.data = mesh
            own = [[(a.vertex_groups[g.group].name, g.weight) for g in v.groups if g.weight > 0 and a.vertex_groups[g.group].name in bones] for v in mesh.vertices] if self.weights_from == 'KEEP' else []
            a.vertex_groups.clear()
            move = target.matrix_world.inverted() @ world; mesh.transform(move)
            if move.determinant() < 0: mesh.flip_normals()
            a.matrix_world = target.matrix_world
            groups = [a.vertex_groups.new(name=n) for n in bones]
            for v in mesh.vertices:
                if own and own[v.index]:
                    for name, w in own[v.index]: groups[bones.index(name)].add([v.index], w, 'REPLACE')
                    continue
                hit = near.find(v.co)[1]
                if hit is not None:
                    for g, w in weights[hit]: groups[g].add([v.index], w, 'REPLACE')
            uv = [0.0] * (len(mesh.loops) * 2)
            if mesh.uv_layers.active: mesh.uv_layers.active.data.foreach_get('uv', uv)
            while mesh.uv_layers: mesh.uv_layers.remove(mesh.uv_layers[0])
            for name in layers: mesh.uv_layers.new(name=name).data.foreach_set('uv', uv)
            mesh.materials.clear(); mesh.materials.append(mat)
            for face in mesh.polygons: face.material_index = 0
        old = bmesh.new(); old.from_mesh(target.data); bmesh.ops.delete(old, geom=list(old.verts), context='VERTS'); old.to_mesh(target.data); old.free()
        bpy.ops.object.select_all(action='DESELECT')
        for a in mine: a.select_set(True)
        target.select_set(True); context.view_layer.objects.active = target; bpy.ops.object.join()
        if picture:
            target['wwm_picture'] = picture.name
            for node in nodes_of(mat):
                if node.type == 'TEX_IMAGE': node.image = picture
        self.report({'INFO'}, 'Swapped in. Press Send to Windseal' + ('' if picture else '. No colour picture found on your model, so change it in the tool'))
        return {'FINISHED'}
# your model's colour picture goes in the part's place, at the original size; the original is kept beside it
def send_pictures(folder):
    for a in bpy.data.objects:
        image = bpy.data.images.get(a.get('wwm_picture', '')) if a.type == 'MESH' else None
        if not image: continue
        for stem in (part_id(a) + '_t00', 't00'):
            # in the folder itself, or sorted into 1 close and so on
            found = [f for sub in ('', '1 close', os.path.join('*', '1 close')) for f in glob.glob(os.path.join(glob.escape(folder), sub, stem + '.png'))]
            if not found: continue
            png = found[0]; where = os.path.dirname(png)
            keep = os.path.join(where, stem + '.original.png')
            if not os.path.exists(keep): shutil.copy2(png, keep)
            alpha = os.path.join(where, stem + '_alpha.png')
            if os.path.exists(alpha): os.replace(alpha, os.path.join(where, stem + '.original_alpha.png'))
            size = bpy.data.images.load(keep); wide, high = size.size; bpy.data.images.remove(size)
            w0, h0 = image.size; pixels = array.array('f', [0.0]) * (w0 * h0 * 4); image.pixels.foreach_get(pixels); out = bpy.data.images.new('wwm out', w0, h0, alpha=True); out.pixels.foreach_set(pixels); out.scale(wide, high); out.filepath_raw = png; out.file_format = 'PNG'; out.save(); bpy.data.images.remove(out)
            break
def send(path=OUT):
    if bpy.context.object and bpy.context.object.mode != 'OBJECT': bpy.ops.object.mode_set(mode='OBJECT')
    want = dict(filepath=path + '.tmp.glb', export_format='GLB', export_yup=True, export_apply=False, export_normals=True, export_tangents=False, export_texcoords=True, export_skins=True, export_all_influences=False, export_animations=False, export_morph=False, export_materials='EXPORT', export_image_format='AUTO', export_rest_position_armature=True, export_def_bones=False, use_selection=False)
    have = bpy.ops.export_scene.gltf.get_rna_type().properties.keys()
    bpy.ops.export_scene.gltf(**{k: v for k, v in want.items() if k in have})
    os.replace(path + '.tmp.glb', path)
    send_pictures(os.path.dirname(path))
def strays():
    return [a.name for a in bpy.data.objects if a.type == 'MESH' and not part_id(a) and not a.name.startswith('Icosphere')
            and not any(m and re.search(r'[0-9a-f]{8}_part[0-9]', m.name) for m in a.data.materials)]
class WWM_OT_send(bpy.types.Operator):
    bl_idname = 'wwm.send'; bl_label = 'Send to Windseal'; bl_description = 'Save this shape for the mod tool. Go back to the tool to finish the mod'
    def execute(self, context):
        try: send()
        except Exception as e: self.report({'ERROR'}, str(e)); return {'CANCELLED'}
        extra = strays()
        if extra: self.report({'WARNING'}, 'Sent, but Windseal will not take it: delete "%s", or use Swap in my model on it, then send again' % extra[0])
        else: self.report({'INFO'}, 'Sent. Go back to Windseal')
        return {'FINISHED'}
class WWM_PT_panel(bpy.types.Panel):
    bl_label = 'Windseal'; bl_space_type = 'VIEW_3D'; bl_region_type = 'UI'; bl_category = 'WWM'
    def draw(self, context):
        c = self.layout.column(); c.scale_y = 1.6; c.operator('wwm.send', icon='EXPORT'); c = self.layout.column()
        for a in sorted([a for a in context.scene.objects if a.type == 'MESH' and a.name.startswith('Part ')], key=lambda a: a.name): c.label(text=a.name, icon='RADIOBUT_ON' if a == context.active_object else 'RADIOBUT_OFF'); c.operator('wwm.mine', icon='FILE_REFRESH').part = a.name
        c.separator()
        for t in ('1. Click a part, press Tab', '2. Drag a box around a spot', '3. Press S, roll the wheel,', '    click when it looks right', '4. Press the button above', '', 'Your own outfit or body:', 'File > Import it, move it', 'into place, click it, then', 'press Swap in my model.', '', 'Do not rename parts.'): c.label(text=t)
def button(self, context): self.layout.operator('wwm.send', icon='EXPORT')
def failed(why):
    def draw(self, context):
        for t in ('Blender could not set up the shape.', why[:120], 'Tools, Blender, in Windseal can pick another version.'): self.layout.label(text=t)
    def show():
        w = bpy.context.window_manager.windows
        if w:
            with bpy.context.temp_override(window=w[0]): bpy.context.window_manager.popup_menu(draw, title='Windseal', icon='ERROR')
    if not bpy.app.background: bpy.app.timers.register(show, first_interval=1.0)
try:
    # some people switch Blender's glTF add-on off, and nothing here works without it
    addon_utils.enable('io_scene_gltf2')
    for k in (WWM_OT_send, WWM_OT_mine, WWM_PT_panel): bpy.utils.register_class(k)
    bpy.types.VIEW3D_MT_editor_menus.append(button)   # beside the menus: at the header's end it gets cut off
    for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)
    bpy.ops.import_scene.gltf(filepath=SRC, merge_vertices=False)
    for a in bpy.data.objects:
        if a.type == 'ARMATURE': a.show_in_front = False; a.hide_set(True)
    def part_id(a):
        m = re.search(r'(?<![0-9a-f])[0-9a-f]{8}(?![0-9a-f])', a.name); return m.group(0) if m else ''
    meshes = sorted([a for a in bpy.context.scene.objects if a.type == 'MESH' and a.visible_get() and part_id(a)], key=part_id)
    for n, a in enumerate(meshes):
        if not a.name.startswith('Part '): a.name = 'Part %d - %s' % (n + 1, a.name)
        for mat in a.data.materials:
            for node in nodes_of(mat):
                if node.type == 'TEX_IMAGE': mat.node_tree.nodes.active = node
    if meshes: bpy.context.scene.tool_settings.use_proportional_edit = True
    for area in (bpy.context.screen.areas if bpy.context.screen else []):
        if area.type != 'VIEW_3D': continue
        space = area.spaces.active; space.show_region_ui = True; space.shading.show_xray = True; space.shading.xray_alpha = 0.85; space.shading.color_type = 'TEXTURE'
        region = next(r for r in area.regions if r.type == 'WINDOW')
        with bpy.context.temp_override(area=area, region=region): bpy.ops.view3d.view_all()
    ms = [o for o in bpy.data.objects if o.type == 'MESH' and o.name[:8] != 'Icospher']
    for o in bpy.data.objects: o.select_set(o in ms)
    if ms: bpy.context.view_layer.objects.active = ms[0]
    def look():
        for w in bpy.context.window_manager.windows:
            for a in w.screen.areas:
                if a.type == 'VIEW_3D':
                    a.spaces[0].shading.type = 'SOLID'; a.spaces[0].shading.color_type = 'TEXTURE'; a.spaces[0].show_region_ui = True
                    for g in a.regions:
                        if g.type == 'WINDOW':
                            with bpy.context.temp_override(window=w, area=a, region=g): bpy.ops.view3d.view_selected()
    # the side panel on its WWM tab, where Blender lets it be chosen (not 4.0). Not before the panel has been drawn once
    def tab(tries=[0]):
        tries[0] += 1
        done = True
        for w in bpy.context.window_manager.windows:
            for a in w.screen.areas:
                for g in (a.regions if a.type == 'VIEW_3D' else []):
                    if g.type != 'UI' or not hasattr(g, 'active_panel_category'): continue
                    try: g.active_panel_category = 'WWM'
                    except Exception: done = False
        return None if done or tries[0] >= 20 else 0.5
    if not bpy.app.background:
        bpy.app.timers.register(look, first_interval=0.5)
        bpy.app.timers.register(tab, first_interval=1.0)
except Exception as e:
    traceback.print_exc()
    failed('%s: %s' % (type(e).__name__, e))
