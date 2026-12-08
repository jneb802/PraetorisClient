# Builds the PraetorisClient #206 build camera machine ("The Lens").
# Run: Blender --background --factory-startup --python build_sight_engine.py
import bpy, bmesh, math, os
from mathutils import Matrix, Vector

OUT = os.path.dirname(os.path.abspath(__file__))
PI = math.pi
T = Matrix.Translation
def Rx(d): return Matrix.Rotation(math.radians(d), 4, 'X')
def Ry(d): return Matrix.Rotation(math.radians(d), 4, 'Y')
def Rz(d): return Matrix.Rotation(math.radians(d), 4, 'Z')

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.unit_settings.system = 'METRIC'; scene.unit_settings.scale_length = 1.0

MATS = {  # name: (colour, metallic, roughness, emission strength)
    'blackmarble': ((0.02, 0.023, 0.03), 0.0, 0.45, 0),
    'stone_grey':  ((0.20, 0.23, 0.27), 0.0, 0.9, 0),
    'copper':      ((0.62, 0.30, 0.12), 0.7, 0.5, 0),
    'brass':       ((0.66, 0.47, 0.16), 0.7, 0.45, 0),
    'iron_dvergr': ((0.045, 0.075, 0.055), 0.6, 0.55, 0),
    'wood_dvergr': ((0.10, 0.058, 0.028), 0.0, 0.8, 0),
    'socket_dark': ((0.008, 0.008, 0.01), 0.0, 0.9, 0),
    'eye_glow':    ((0.26, 0.51, 1.0), 0.0, 0.4, 1.3),   # greydwarfeyemat emission, normalised
    'lens_glass':  ((0.26, 0.51, 1.0), 0.0, 0.2, 1.0),
    'core_glow':   ((1.0, 0.22, 0.02), 0.0, 0.4, 1.5),
}
def make_mat(name):
    c, met, rough, em = MATS[name]
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = m.node_tree.nodes['Principled BSDF']
    b.inputs['Base Color'].default_value = (*c, 1)
    b.inputs['Metallic'].default_value = met
    b.inputs['Roughness'].default_value = rough
    if em:
        b.inputs['Emission Color'].default_value = (*c, 1)
        b.inputs['Emission Strength'].default_value = em
    if not em:                      # blocky colour variation, for renders only
        nt = m.node_tree; tc = nt.nodes.new('ShaderNodeTexCoord'); sn = nt.nodes.new('ShaderNodeVectorMath')
        sn.operation = 'SNAP'; sn.inputs[1].default_value = (0.045, 0.045, 0.045)
        wn = nt.nodes.new('ShaderNodeTexWhiteNoise'); wn.noise_dimensions = '3D'
        mr = nt.nodes.new('ShaderNodeMapRange'); mr.inputs[3].default_value = 0.85; mr.inputs[4].default_value = 1.12
        mx = nt.nodes.new('ShaderNodeVectorMath'); mx.operation = 'SCALE'; mx.inputs[0].default_value = c
        nt.links.new(tc.outputs['Object'], sn.inputs[0]); nt.links.new(sn.outputs[0], wn.inputs['Vector'])
        nt.links.new(wn.outputs['Value'], mr.inputs[0]); nt.links.new(mr.outputs[0], mx.inputs['Scale'])
        nt.links.new(mx.outputs[0], b.inputs['Base Color'])
    m.diffuse_color = (*c, 1)
    return m
for n in MATS: make_mat(n)

# Vanilla atlas textures: UV boxes (u0, v0, u1, v1) that hold texture. The rest of each texture is
# empty (white in stone_mat, black in DvergrTownPieces_Mat), so a 1 m tile projection showed white
# blocks on the stone base and black patches on the timber in game.
ATLAS = {
    'stone_grey':  (0.02, 0.02, 0.71, 0.39),   # lower-left stone area of stone.png
    'wood_dvergr': (0.01, 0.01, 0.46, 0.99),   # left plank strip of DvergrTownPieces_d.png, grain along v
}
ATLAS_SCALE = 0.5                               # UV units per metre inside the box
def fit_atlas(f, uv, box):
    """Give the face UVs inside the box. The face is projected on its own plane with its longest
    edge along v (the wood grain), at ATLAS_SCALE or smaller if the face is large.
    Each face gets its own offset, so neighbouring parts show different texture."""
    u0, v0, u1, v1 = box
    e = max(f.edges, key=lambda e: e.calc_length())
    t = (e.verts[1].co - e.verts[0].co).normalized(); n = f.normal; bt = n.cross(t).normalized()
    us = [l.vert.co.dot(bt) for l in f.loops]; vs = [l.vert.co.dot(t) for l in f.loops]
    w, h = max(us) - min(us), max(vs) - min(vs)
    s = min(ATLAS_SCALE, (u1 - u0) / max(w, 1e-6), (v1 - v0) / max(h, 1e-6))
    c = f.calc_center_median()
    seed = math.sin(c.x * 12.9898 + c.y * 78.233 + c.z * 37.719) * 43758.5453
    ru, rv = seed % 1.0, (seed * 7.13) % 1.0
    ou = u0 + ru * ((u1 - u0) - w * s); ov = v0 + rv * ((v1 - v0) - h * s)
    for l, pu, pv in zip(f.loops, us, vs):
        l[uv].uv = (ou + (pu - min(us)) * s, ov + (pv - min(vs)) * s)

class Part:
    def __init__(self, name):
        self.name = name; self.bm = bmesh.new(); self.mats = []
    def mi(self, mat):
        if mat not in self.mats: self.mats.append(mat)
        return self.mats.index(mat)
    def lathe(self, n, prof, M, mat, apothem=True):
        """Revolve a closed counter-clockwise (r, z) profile in n flat sides."""
        bm = self.bm; k = 1 / math.cos(PI / n) if apothem else 1.0
        rings = []
        for r, z in prof:
            if r < 1e-6:
                rings.append([bm.verts.new(M @ Vector((0, 0, z)))] * n)
            else:
                rings.append([bm.verts.new(M @ Vector((r * k * math.cos(PI / n + i * 2 * PI / n),
                                                        r * k * math.sin(PI / n + i * 2 * PI / n), z)))
                              for i in range(n)])
        faces = []
        for j in range(len(prof)):
            a, b = rings[j], rings[(j + 1) % len(prof)]
            for i in range(n):
                vs = []
                for v in (a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]):
                    if v not in vs: vs.append(v)
                if len(vs) >= 3: faces.append(bm.faces.new(vs))
        for f in faces: f.material_index = self.mi(mat)
        bmesh.ops.recalc_face_normals(bm, faces=faces)
    def box(self, size, M, mat):
        r = bmesh.ops.create_cube(self.bm, size=1.0, matrix=M @ Matrix.Diagonal((*size, 1)))
        fs = {f for v in r['verts'] for f in v.link_faces}
        for f in fs: f.material_index = self.mi(mat)
    def beam(self, p0, p1, w, t, mat, out=None):
        """Box from p0 to p1. w = width, t = thickness along 'out'."""
        p0, p1 = Vector(p0), Vector(p1); d = p1 - p0; L = d.length; z = d.normalized()
        o = Vector(out) if out else Vector((0, -1, 0))
        x = o.cross(z).normalized(); y = z.cross(x)
        M = Matrix((x, y, z)).transposed().to_4x4(); M.translation = (p0 + p1) / 2
        self.box((w, t, L), M, mat)
    def finish(self, pivot=(0, 0, 0)):
        bm = self.bm
        uv = bm.loops.layers.uv.new('UVMap')
        for f in bm.faces:           # box projection, 1 m = 1 UV tile
            n = f.normal; ax = max(range(3), key=lambda i: abs(n[i]))
            u, v = [(1, 2), (0, 2), (0, 1)][ax]
            for l in f.loops: l[uv].uv = (l.vert.co[u], l.vert.co[v])
            box = ATLAS.get(self.mats[f.material_index])
            if box: fit_atlas(f, uv, box)
        bmesh.ops.triangulate(bm, faces=bm.faces[:])   # keeps the UVs of each face
        bmesh.ops.translate(bm, verts=bm.verts[:], vec=-Vector(pivot))
        me = bpy.data.meshes.new(self.name); bm.to_mesh(me); bm.free()
        for m in self.mats: me.materials.append(bpy.data.materials[m])
        ob = bpy.data.objects.new(self.name, me); ob.location = pivot
        export.objects.link(ob); return ob

export = bpy.data.collections.new('Export'); scene.collection.children.link(export)
I = Matrix.Identity(4)
def bolt(p, pos, out, s=0.03, mat='brass'):
    o = Vector(out).normalized(); pos = Vector(pos)
    p.beam(pos, pos + o * s * 0.6, s, s, mat, out=(0, 0, 1) if abs(o.z) < 0.9 else (0, 1, 0))

# ---------------------------------------------------------------- body (static)
b = Part('SM_SightEngine_Body')
# stone ring: 12 separate blocks around a stone core, one bolt per block
b.lathe(12, [(0, 0), (0.70, 0), (0.70, 0.17), (0, 0.17)], I, 'stone_grey')
for i in range(12):
    a = 15 + i * 30
    M = Rz(a) @ T((0.755, 0, 0.10))
    b.box((0.19, 0.39, 0.20), M, 'stone_grey')
    bolt(b, (Rz(a) @ Vector((0.85, 0, 0.10))), Rz(a) @ Vector((1, 0, 0)), 0.035)
# copper rim
b.lathe(12, [(0, 0.17), (0.78, 0.17), (0.78, 0.25), (0.72, 0.31), (0, 0.31)], I, 'copper')
# black marble body, faceted and tapered, with a low bulge
b.lathe(8, [(0, 0.30), (0.58, 0.30), (0.61, 0.55), (0.29, 1.25), (0, 1.25)], I, 'blackmarble')
# copper collar and iron neck
b.lathe(8, [(0, 1.22), (0.41, 1.22), (0.41, 1.29), (0.25, 1.36), (0, 1.36)], I, 'copper')
b.lathe(8, [(0, 1.36), (0.20, 1.36), (0.13, 1.50), (0, 1.50)], I, 'iron_dvergr')
# timber frame: a beam on each diagonal face, bolts at both ends
for a in (45, 135, 225, 315):
    R = Rz(a); o = R @ Vector((1, 0, 0.45))
    p0 = R @ Vector((0.70, 0, 0.30)); p1 = R @ Vector((0.38, 0, 1.24))
    b.beam(p0, p1, 0.10, 0.08, 'wood_dvergr', out=o)
    for f in (0.08, 0.92):
        bolt(b, p0.lerp(p1, f) + o.normalized() * 0.04, o)
# X braces on the left and right faces
for a in (0, 180):
    R = Rz(a); o = R @ Vector((1, 0, 0.45))
    for s in (1, -1):
        b.beam(R @ Vector((0.665, 0.20 * s, 0.36)), R @ Vector((0.40, -0.11 * s, 1.14)), 0.06, 0.05, 'wood_dvergr', out=o)
    b.beam(R @ Vector((0.56, -0.24, 0.78)), R @ Vector((0.56, 0.24, 0.78)), 0.06, 0.05, 'wood_dvergr', out=o)
    bolt(b, R @ Vector((0.585, 0.045, 0.79)), o)
# copper exhaust stack on the back, with bands and a pipe into the body
C = T((0, 0.56, 0))
b.lathe(8, [(0, 0.28), (0.13, 0.28), (0.13, 0.62), (0.155, 0.62), (0.155, 0.69), (0.13, 0.69),
            (0.13, 1.02), (0.155, 1.02), (0.155, 1.09), (0.10, 1.09), (0.10, 1.34), (0.125, 1.34),
            (0.125, 1.42), (0.07, 1.42), (0.07, 1.36), (0, 1.36)], C, 'copper')
b.lathe(8, [(0, 1.355), (0.07, 1.355), (0.07, 1.365), (0, 1.365)], C, 'socket_dark')
b.beam((0, 0.50, 1.16), (0, 0.26, 1.16), 0.09, 0.09, 'copper', out=(0, 0, 1))
# core panel on the front face, tilted with the body
SLOPE = math.degrees(math.atan((0.61 - 0.29) / 0.70))
P = T((0, -0.463, 0.99)) @ Rx(-SLOPE)
b.box((0.80, 0.10, 0.28), P, 'iron_dvergr')
b.box((0.86, 0.07, 0.035), P @ T((0, -0.03, 0.155)), 'copper')
b.box((0.86, 0.07, 0.035), P @ T((0, -0.03, -0.155)), 'copper')
SLOT_X = (-0.25, 0.0, 0.25)
for x in SLOT_X:
    S = P @ T((x, -0.05, 0)) @ Rx(90)
    b.lathe(8, [(0.07, 0), (0.105, 0), (0.105, 0.035), (0.07, 0.035)], S, 'copper')
    b.lathe(8, [(0, 0), (0.07, 0), (0.07, 0.006), (0, 0.006)], S, 'socket_dark')
for x in (-0.37, -0.125, 0.125, 0.37):
    for z in (-0.10, 0.10):
        bolt(b, P @ Vector((x, -0.05, z)), P.to_3x3() @ Vector((0, -1, 0)), 0.03)
# yoke: cross bar, two arms with copper caps, cog on the right arm
b.box((0.92, 0.14, 0.09), T((0, 0, 1.52)), 'iron_dvergr')
LENS = Vector((0, 0, 1.87))
for s in (1, -1):
    b.box((0.08, 0.14, 0.50), T((0.42 * s, 0, 1.725)), 'iron_dvergr')
    b.lathe(4, [(0, 1.975), (0.06, 1.975), (0.06, 2.01), (0, 2.10)], T((0.42 * s, 0, 0)), 'copper')
    b.beam((0.42 * s, 0, 1.52), (0.20 * s, 0, 1.38), 0.05, 0.08, 'iron_dvergr', out=(0, -1, 0))
    bolt(b, (0.42 * s, -0.07, 1.52), (0, -1, 0))
G = T(LENS + Vector((0.46, 0, 0))) @ Ry(90)
b.lathe(8, [(0, 0), (0.11, 0), (0.11, 0.04), (0.04, 0.04), (0.04, 0.07), (0, 0.07)], G, 'iron_dvergr')
for i in range(8):
    b.box((0.05, 0.05, 0.04), G @ Rz(22.5 + i * 45) @ T((0.125, 0, 0.02)), 'iron_dvergr')
body = b.finish()

# ---------------------------------------------------------------- lens (turning part)
l = Part('SM_SightEngine_Lens')
L = T(LENS) @ Rx(90)            # lathe +Z points to the front (-Y)
l.lathe(8, [(0.21, -0.12), (0.28, -0.12), (0.28, 0.08), (0.31, 0.08), (0.31, 0.13), (0.21, 0.13)], L, 'brass')
l.lathe(8, [(0, -0.10), (0.21, -0.08), (0.21, 0.07), (0, 0.11)], L, 'lens_glass')
for s in (1, -1):
    l.beam(LENS + Vector((0.27 * s, 0, 0)), LENS + Vector((0.385 * s, 0, 0)), 0.07, 0.07, 'iron_dvergr', out=(0, -1, 0))
lens = l.finish(LENS)

# ---------------------------------------------------------------- fuel input (hopper)
HP = Vector((0, -0.72, 0.55))
H = T(HP) @ Rx(35)
h = Part('SM_SightEngine_FuelInput')
h.lathe(4, [(0, -0.27), (0.08, -0.27), (0.21, -0.04), (0.21, 0.0), (0.17, 0.0), (0.17, -0.03), (0.07, -0.20), (0, -0.20)], H, 'copper')
HR = T(HP) @ Rx(35)
for s in (1, -1):               # wood frame round the opening, as on the Autosorter hopper
    h.box((0.52, 0.06, 0.06), HR @ T((0, 0.23 * s, -0.01)), 'wood_dvergr')
    h.box((0.06, 0.40, 0.06), HR @ T((0.23 * s, 0, -0.01)), 'wood_dvergr')
    for t in (1, -1):
        bolt(h, HR @ Vector((0.23 * s, 0.23 * t, 0.02)), HR.to_3x3() @ Vector((0, 0, 1)), 0.035)
hopper = h.finish(HP)
g = Part('SM_SightEngine_FuelGlow')
g.lathe(4, [(0, -0.125), (0.115, -0.125), (0.115, -0.115), (0, -0.115)], H, 'eye_glow')
for x, y, r in ((-0.05, 0.03, 0.04), (0.05, 0.05, 0.035), (0.02, -0.06, 0.045)):
    g.lathe(6, [(0, -r), (r, 0), (0, r)], HR @ T((x, y, -0.10)), 'eye_glow')
glow = g.finish(HP)

# ---------------------------------------------------------------- cores, one per slot
cores = []
for i, x in enumerate(SLOT_X, 1):
    S = P @ T((x, -0.05, 0)) @ Rx(90)
    c = Part('SM_SightEngine_Core_%d' % i)
    c.lathe(6, [(0, 0.0), (0.062, 0.012), (0.045, 0.06), (0, 0.085)], S, 'core_glow')
    ob = c.finish(S.translation); cores.append(ob)
    e = bpy.data.objects.new('CoreSlot_%d' % i, None); e.empty_display_size = 0.08
    e.matrix_world = P @ T((x, -0.05, 0)); export.objects.link(e)

# ---------------------------------------------------------------- mount points
for name, pos in (('Mount_RadiusEffect', LENS), ('Mount_GroundRing', (0, 0, 0.02)), ('Mount_FuelEffect', HP)):
    e = bpy.data.objects.new(name, None); e.empty_display_size = 0.15; e.location = pos; export.objects.link(e)

bpy.context.view_layer.update()
# ---------------------------------------------------------------- report, save, export
tot = 0; lines = []
for ob in export.objects:
    if ob.type == 'MESH':
        n = len(ob.data.polygons); tot += n
        lines.append('%s tris=%d mats=%s origin=%s' % (ob.name, n, [m.name for m in ob.data.materials], tuple(round(v, 3) for v in ob.location)))
    else:
        lines.append('%s EMPTY pos=%s rotX=%.1f' % (ob.name, tuple(round(v, 3) for v in ob.matrix_world.translation), math.degrees(ob.matrix_world.to_euler().x)))
mn = Vector((9, 9, 9)); mx = -mn
for ob in export.objects:
    if ob.type == 'MESH':
        for v in ob.data.vertices:
            w = ob.matrix_world @ v.co
            mn = Vector(map(min, mn, w)); mx = Vector(map(max, mx, w))
lines.append('TOTAL tris=%d bounds min=%s max=%s' % (tot, tuple(round(v, 3) for v in mn), tuple(round(v, 3) for v in mx)))
open(os.path.join(OUT, 'report.txt'), 'w').write('\n'.join(lines)); print('\n'.join(lines))

# render rig (not exported)
rc = bpy.data.collections.new('Render'); scene.collection.children.link(rc)
bpy.ops.mesh.primitive_plane_add(size=30); gp = bpy.context.object
gm = bpy.data.materials.new('render_ground'); gm.use_nodes = True
gm.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.30, 0.29, 0.26, 1)
gp.data.materials.append(gm)
bpy.ops.object.light_add(type='SUN', rotation=(math.radians(50), 0, math.radians(-35))); sun = bpy.context.object
sun.data.energy = 3.5; sun.data.angle = 0.05
w = bpy.data.worlds.new('w'); scene.world = w; w.use_nodes = True
w.node_tree.nodes['Background'].inputs[0].default_value = (0.55, 0.65, 0.8, 1)
w.node_tree.nodes['Background'].inputs[1].default_value = 0.6
cam = bpy.data.objects.new('Cam', bpy.data.cameras.new('Cam')); scene.collection.objects.link(cam); scene.camera = cam
cam.data.lens = 50
for o in (gp, sun):
    for c in o.users_collection: c.objects.unlink(o)
    rc.objects.link(o)
scene.render.engine = 'BLENDER_EEVEE'
scene.render.resolution_x = 1000; scene.render.resolution_y = 1000
scene.view_settings.view_transform = 'Standard'
def shot(name, az, el, dist=4.6, target=(0, 0, 1.05)):
    t = Vector(target); a = math.radians(az); e = math.radians(el)
    cam.location = t + Vector((dist * math.cos(e) * math.sin(a), -dist * math.cos(e) * math.cos(a), dist * math.sin(e)))
    cam.rotation_euler = (t - cam.location).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = os.path.join(OUT, 'renders', name + '.png'); bpy.ops.render.render(write_still=True)
if os.environ.get('NO_RENDER') != '1':
    shot('front', 0, 8); shot('side', 90, 8); shot('back', 180, 8)
    shot('threequarter', -35, 28); shot('threequarter_back', 145, 28); shot('top', 0, 89.9, 5.0)
    # empty state: no fuel, no cores
    for o in cores + [glow]: o.hide_render = True
    shot('threequarter_empty', -35, 28)
    for o in cores + [glow]: o.hide_render = False

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, 'SightEngine.blend'))
bpy.ops.object.select_all(action='DESELECT')
for ob in export.objects: ob.select_set(True)
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, 'SightEngine.fbx'), use_selection=True, global_scale=1.0,
    apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', bake_space_transform=True,
    object_types={'MESH', 'EMPTY'}, use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False,
    bake_anim=False, path_mode='STRIP')
