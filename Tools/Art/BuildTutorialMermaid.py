"""Build the original, rigged tutorial mermaid and actual model-review renders.

Run in Blender background mode. Nothing is installed in the playable Unity scene.
The two colourways share geometry, rig, UV layout, and the six-second idle clip.
Hair glints in the review scene are an original small effect, not an Asset Store pack.
"""
import argparse
import json
import math
import sys
from pathlib import Path

import bpy
import bmesh
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'ArtSource' / 'TutorialMermaid'
REVIEW = ROOT / 'artifacts' / 'tutorial-mermaid'
for folder in (SOURCE, REVIEW):
    folder.mkdir(parents=True, exist_ok=True)
parser = argparse.ArgumentParser()
parser.add_argument('--video', action='store_true')
parser.add_argument('--draft', action='store_true')
args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else [])

bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)
scene = bpy.context.scene
scene.render.fps = 24
scene.frame_start, scene.frame_end = 1, 145

PALETTES = {
    'Amethyst': [
        ('C4846C', 'FFE0B0'),  # warm skin
        ('243D80', '6578C8'),  # bodice
        ('35459B', '9986DC'),  # muscular tail
        ('6655C2', 'FFF2FF'),  # upper fin
        ('617AC4', 'E6ECFF'),  # lower fin
        ('873D25', 'DC8750'),  # copper hair
        ('9C482A', 'EDAB68'),  # lighter hair plane
        ('C09650', 'F8DC97'),  # small gold accents
    ],
    'Lagoon': [
        ('C4846C', 'FFE0B0'),
        ('13576C', '4D9B9A'),
        ('197A93', '86D9C9'),
        ('4AA9B9', 'E2F8EC'),
        ('258FAD', 'CEF0EA'),
        ('B67C32', 'F1CC75'),
        ('C08B40', 'FFE3A1'),
        ('C09650', 'F8DC97'),
    ],
}

def rgb(value):
    return tuple(int(value[i:i + 2], 16) / 255 for i in (0, 2, 4))

def atlas(name):
    width, height = 256, 64
    pixels = []
    for y in range(height):
        lo, hi = [rgb(v) for v in PALETTES[name][min(7, y // 8)]]
        for x in range(width):
            t = x / (width - 1)
            pixels.extend([lo[k] * (1 - t) + hi[k] * t for k in range(3)] + [1])
    img = bpy.data.images.new(name + '_GradientAtlas', width=width, height=height)
    img.pixels.foreach_set(pixels)
    img.filepath_raw = str(SOURCE / (name + '_GradientAtlas.png'))
    img.file_format = 'PNG'
    img.save()
    return img

atlases = {name: atlas(name) for name in PALETTES}
material = bpy.data.materials.new('Mermaid_SemiMatte_Gradient')
material.use_nodes = True
bsdf = material.node_tree.nodes.get('Principled BSDF')
bsdf.inputs['Roughness'].default_value = .73
bsdf.inputs['Specular IOR Level'].default_value = .25
tex = material.node_tree.nodes.new('ShaderNodeTexImage')
tex.image = atlases['Amethyst']
material.node_tree.links.new(tex.outputs['Color'], bsdf.inputs['Base Color'])

vertices, faces, uvs, weights = [], [], [], []
parts = {}

def vertex(co, band, gradient, weight):
    vertices.append(tuple(co))
    uvs.append((.02 + .96 * max(0, min(1, gradient)), (band + .5) / 8))
    weights.append(weight)
    return len(vertices) - 1

def blend(first, second, amount):
    return {k: v for k, v in ((first, 1 - amount), (second, amount)) if v > .00001}

def curve_midpoint(points, index):
    """One Catmull-Rom midpoint, to soften silhouettes without subdivision surfaces."""
    p0 = Vector(points[max(0, index - 1)])
    p1 = Vector(points[index])
    p2 = Vector(points[index + 1])
    p3 = Vector(points[min(len(points) - 1, index + 2)])
    t = .5
    return .5 * (2 * p1 + (-p0 + p2) * t + (2*p0 - 5*p1 + 4*p2 - p3) * t*t + (-p0 + 3*p1 - 3*p2 + p3) * t*t*t)

def sweep(name, rings, count=10, band=0, gradients=None):
    """Closed elliptical section following a curve in the X/Z silhouette plane."""
    begin = len(vertices)
    for i, (co, width, depth, weight) in enumerate(rings):
        center = Vector(co)
        before = Vector(rings[max(0, i - 1)][0])
        after = Vector(rings[min(len(rings) - 1, i + 1)][0])
        tangent = (after - before).normalized()
        sideways = tangent.cross(Vector((0, 1, 0))).normalized()
        if sideways.length < .5:
            sideways = Vector((1, 0, 0))
        normal = sideways.cross(tangent).normalized()
        for j in range(count):
            angle = math.tau * j / count
            pos = center + sideways * (width * math.cos(angle)) + normal * (depth * math.sin(angle))
            g = gradients[i] if gradients else .45 + .12 * math.cos(angle)
            vertex(pos, band, g, weight)
    for i in range(len(rings) - 1):
        for j in range(count):
            a = begin + i * count + j
            b = begin + i * count + (j + 1) % count
            faces.append((a, b, b + count, a + count))
    faces.append(tuple(begin + j for j in reversed(range(count))))
    end = begin + (len(rings) - 1) * count
    faces.append(tuple(end + j for j in range(count)))
    parts[name] = [begin, len(vertices)]

# Small head, narrow waist, simple bodice. Back is +Y; there are no facial features.
sweep('BodyAndTail', [
    ((0, 0, 1.29), .065, .048, {'Spine': 1}),
    ((0, 0, 1.235), .182, .072, {'Spine': 1}),
    ((0, 0, 1.13), .156, .083, {'Spine': 1}),
    ((0, .006, 1.00), .105, .060, blend('Spine', 'Root', .3)),
    ((-.012, .008, .88), .124, .078, blend('Spine', 'Root', .8)),
    ((0, 0, .775), .164, .091, {'Root': 1}),
    ((.027, .018, .625), .148, .087, blend('Root', 'Tail.01', .55)),
    ((.065, .036, .445), .112, .071, blend('Tail.01', 'Tail.02', .25)),
    ((.134, .055, .275), .085, .054, blend('Tail.01', 'Tail.02', .85)),
    ((.236, .075, .105), .055, .037, blend('Tail.02', 'Tail.03', .6)),
    ((.34, .08, -.095), .032, .024, {'Tail.03': 1}),
], count=12, band=2, gradients=[.08, .12, .14, .18, .22, .22, .28, .37, .44, .52, .61])
# Remap upper torso to the darker swimsuit band, preserving one material.
for i in range(6 * 12):
    uvs[i] = (uvs[i][0], 1.5 / 8)
sweep('Neck', [((0, 0, 1.27), .049, .041, {'Spine': 1}),
               ((0, 0, 1.37), .043, .037, {'Head': 1})], band=0)
sweep('Head', [((0, -.004, 1.33), .026, .028, {'Head': 1}),
               ((0, -.003, 1.38), .076, .068, {'Head': 1}),
               ((0, 0, 1.46), .102, .086, {'Head': 1}),
               ((0, 0, 1.53), .081, .071, {'Head': 1}),
               ((0, 0, 1.565), .018, .017, {'Head': 1})], count=12, band=0)

# Readable, gently asymmetric demonstration pose with simplified small hands.
arm_paths = {
    'L': [(-.142, 0, 1.205), (-.285, .006, 1.13), (-.43, -.018, 1.16), (-.55, -.035, 1.27)],
    'R': [(.142, 0, 1.205), (.28, .006, 1.08), (.41, -.016, 1.015), (.56, -.025, .99)],
}
for side, points in arm_paths.items():
    upper, fore, hand = 'UpperArm.' + side, 'Forearm.' + side, 'Hand.' + side
    sweep('Arm.' + side, [
        (points[0], .052, .047, {upper: 1}),
        (tuple(Vector(points[0]).lerp(Vector(points[1]), .55)), .041, .038, {upper: 1}),
        (points[1], .032, .030, blend(upper, fore, .5)),
        (points[2], .028, .027, {fore: 1}),
        (points[3], .019, .018, {hand: 1}),
    ], count=8, band=0, gradients=[.62, .62, .57, .66, .7])
    direction = (Vector(points[3]) - Vector(points[2])).normalized()
    sidevec = direction.cross(Vector((0, 1, 0))).normalized()
    palm = Vector(points[3]) + direction * .042
    sweep('Palm.' + side, [(points[3], .019, .014, {hand: 1}),
                           (palm, .027, .012, {hand: 1}),
                           (palm + direction * .027, .022, .009, {hand: 1})], count=6, band=0)
    for finger in range(3):
        origin = palm + sidevec * ((finger - 1) * .018) + direction * .018
        length = [.033, .047, .038][finger]
        sweep('Finger.%s.%d' % (side, finger), [
            (origin, .008, .007, {hand: 1}),
            (origin + direction * length + sidevec * ((finger - 1) * .008), .003, .003, {hand: 1})
        ], count=5, band=0)
    sweep('Thumb.' + side, [(palm - direction * .018 - sidevec * .017, .011, .008, {hand: 1}),
                           (palm - sidevec * .047, .004, .004, {hand: 1})], count=5, band=0)

# Broad, overlapping locks with smooth normals; low-poly does not mean flat-shaded.
sweep('HairCap', [((0, .019, 1.365), .049, .051, {'Head': 1}),
                  ((-.006, .018, 1.41), .100, .085, {'Head': 1}),
                  ((-.01, .012, 1.48), .117, .100, {'Head': 1}),
                  ((-.006, .008, 1.55), .096, .081, {'Head': 1}),
                  ((0, .006, 1.59), .032, .032, {'Head': 1})], count=16, band=5,
      gradients=[.12, .25, .39, .55, .73])
hair_paths = [
    [(0, .065, 1.54), (.15, .09, 1.52), (.30, .095, 1.55), (.46, .085, 1.51), (.58, .055, 1.46)],
    [(0, .10, 1.48), (.15, .13, 1.40), (.34, .13, 1.42), (.50, .11, 1.35), (.64, .07, 1.30)],
    [(-.035, .08, 1.43), (.10, .15, 1.30), (.29, .14, 1.27), (.43, .12, 1.20), (.52, .07, 1.10)],
    [(0, .035, 1.57), (.13, .055, 1.61), (.28, .06, 1.61), (.43, .045, 1.58), (.56, .02, 1.58)],
    [(0, .12, 1.51), (.13, .18, 1.46), (.28, .20, 1.49), (.44, .18, 1.43), (.56, .14, 1.41)],
    [(-.05, .09, 1.45), (.03, .17, 1.31), (.17, .19, 1.21), (.30, .18, 1.18), (.43, .14, 1.17)],
    [(-.085, .025, 1.49), (-.08, .09, 1.35), (-.01, .15, 1.24), (.12, .16, 1.17), (.24, .14, 1.10)],
]
hair_widths = [1.0, 1.0, .9, .65, .72, .76, .65]
for n, path in enumerate(hair_paths):
    a, b = 'Hair.%d.01' % n, 'Hair.%d.02' % n
    rings = [
        (path[0], .050, .033, blend('Head', a, .45)),
        (path[1], .070, .029, {a: 1}),
        (path[2], .064, .024, blend(a, b, .55)),
        (path[3], .038, .014, {b: 1}),
        (path[4], .002, .002, {b: 1}),
    ]
    expanded, gradients = [], []
    values = [.27, .39, .52, .67, .78]
    for i, ring in enumerate(rings):
        expanded.append(ring)
        gradients.append(values[i])
        if i < len(rings) - 1:
            nxt = rings[i + 1]
            w = {k: (ring[3].get(k, 0) + nxt[3].get(k, 0)) * .5 for k in ring[3].keys() | nxt[3].keys()}
            # Roots blend only Head/first bone; the second joint starts farther down.
            expanded.append((curve_midpoint(path, i), (ring[1] + nxt[1]) * .5, (ring[2] + nxt[2]) * .5, w))
            gradients.append((values[i] + values[i + 1]) * .5)
    expanded = [(p, w * hair_widths[n], d, weight) for p, w, d, weight in expanded]
    sweep('HairLock.%d' % n, expanded, count=8, band=6 if n in (1, 3, 5) else 5, gradients=gradients)

def fin(name, path, widths, band):
    """Closed thin folded fin: front/back shells, no single-sided disappearing faces."""
    detailed_path, detailed_widths = [], []
    for i in range(len(path)):
        detailed_path.append(path[i])
        detailed_widths.append(widths[i])
        if i < len(path) - 1:
            detailed_path.append(curve_midpoint(path, i))
            detailed_widths.append((widths[i] + widths[i + 1]) * .5)
    path, widths = detailed_path, detailed_widths
    start = len(vertices)
    columns = 7
    rows = len(path)
    for shell in (-1, 1):
        for i, pos in enumerate(path):
            t = i / (rows - 1)
            tangent = (Vector(path[min(rows - 1, i + 1)]) - Vector(path[max(0, i - 1)])).normalized()
            across = tangent.cross(Vector((0, 1, 0))).normalized()
            for j in range(columns):
                s = j / (columns - 1) * 2 - 1
                v = Vector(pos) + across * (widths[i] * s)
                v.y += math.sin(s * math.pi * 1.8 + t * 2.4) * .025 * math.sin(math.pi * t) + shell * .0025
                weight = blend('Tail.03', name + '.01', min(1, t * 4)) if t < .3 else blend(name + '.01', name + '.02', min(1, (t - .3) / .5))
                vertex(v, band, .08 + .86 * t + .08 * math.cos(s * math.pi * 2), weight)
    layer = rows * columns
    for shell in range(2):
        for i in range(rows - 1):
            for j in range(columns - 1):
                a = start + shell * layer + i * columns + j
                faces.append((a, a + 1, a + 1 + columns, a + columns))
    for i in range(rows - 1):
        for j in (0, columns - 1):
            a = start + i * columns + j
            faces.append((a, a + columns, a + columns + layer, a + layer))
    for i in (0, rows - 1):
        for j in range(columns - 1):
            a = start + i * columns + j
            faces.append((a, a + 1, a + 1 + layer, a + layer))
    parts[name] = [start, len(vertices)]

fin_paths = {
    'Fin.Upper': [(.34, .08, -.095), (.50, .09, -.12), (.68, .10, -.16), (.86, .09, -.25), (.98, .07, -.39), (1.02, .045, -.52), (1.17, .02, -.57)],
    'Fin.Lower': [(.34, .075, -.095), (.38, .045, -.25), (.42, .02, -.42), (.51, -.015, -.57), (.66, -.035, -.68), (.83, -.04, -.70), (.99, -.02, -.67)],
}
fin('Fin.Upper', fin_paths['Fin.Upper'], [.025, .10, .20, .25, .18, .06, .002], 3)
fin('Fin.Lower', fin_paths['Fin.Lower'], [.025, .075, .13, .14, .10, .045, .002], 4)

mesh = bpy.data.meshes.new('TutorialMermaid_Mesh')
mesh.from_pydata(vertices, [], faces)
mesh.update()
uv = mesh.uv_layers.new(name='GradientAtlasUV')
for p in mesh.polygons:
    for loop in p.loop_indices:
        uv.data[loop].uv = uvs[mesh.loops[loop].vertex_index]
bm = bmesh.new()
bm.from_mesh(mesh)
bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
bm.to_mesh(mesh)
bm.free()
body = bpy.data.objects.new('TutorialMermaid', mesh)
scene.collection.objects.link(body)
body.data.materials.append(material)
for p in mesh.polygons:
    p.use_smooth = True

arm = bpy.data.armatures.new('TutorialMermaid_Skeleton')
rig = bpy.data.objects.new('TutorialMermaid_Rig', arm)
scene.collection.objects.link(rig)
bpy.context.view_layer.objects.active = rig
rig.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')

def bone(name, head, tail, parent=None):
    b = arm.edit_bones.new(name)
    b.head, b.tail = head, tail
    if parent:
        b.parent = arm.edit_bones[parent]

bone('Root', (0, 0, .775), (0, 0, .92))
bone('Spine', (0, 0, .88), (0, 0, 1.29), 'Root')
bone('Head', (0, 0, 1.29), (0, 0, 1.55), 'Spine')
bone('Tail.01', (0, 0, .775), (.065, .036, .445), 'Root')
bone('Tail.02', (.065, .036, .445), (.236, .075, .105), 'Tail.01')
bone('Tail.03', (.236, .075, .105), (.34, .08, -.095), 'Tail.02')
for side, path in arm_paths.items():
    bone('UpperArm.' + side, path[0], path[1], 'Spine')
    bone('Forearm.' + side, path[1], path[3], 'UpperArm.' + side)
    bone('Hand.' + side, path[3], Vector(path[3]) + (Vector(path[3]) - Vector(path[2])).normalized() * .09, 'Forearm.' + side)
for i, path in enumerate(hair_paths):
    bone('Hair.%d.01' % i, path[0], path[2], 'Head')
    bone('Hair.%d.02' % i, path[2], path[4], 'Hair.%d.01' % i)
for name, path in fin_paths.items():
    bone(name + '.01', path[0], path[3], 'Tail.03')
    bone(name + '.02', path[3], path[-1], name + '.01')
bpy.ops.object.mode_set(mode='OBJECT')
for b in arm.bones:
    group = body.vertex_groups.new(name=b.name)
    for i, w in enumerate(weights):
        if w.get(b.name, 0) > 0:
            group.add([i], w[b.name], 'REPLACE')
body.parent = rig
mod = body.modifiers.new('Lightweight tail and hair skeleton', 'ARMATURE')
mod.object = rig
rig.show_in_front = True

def pose(name, x=0, y=0, z=0):
    p = rig.pose.bones[name]
    p.rotation_mode = 'QUATERNION'
    rest = p.bone.matrix_local.to_3x3()
    world = Matrix.Rotation(math.radians(x), 3, 'X') @ Matrix.Rotation(math.radians(y), 3, 'Y') @ Matrix.Rotation(math.radians(z), 3, 'Z')
    p.rotation_quaternion = (rest.inverted() @ world @ rest).to_quaternion()

for frame in range(1, 146, 4):
    phase = (frame - 1) / 144 * math.tau
    pose('Root', y=math.sin(phase) * 1.4)
    pose('Spine', x=math.sin(phase + .4) * 1.5, y=math.sin(phase + .5) * 1.2)
    pose('Head', y=math.sin(phase - .5) * 1.4)
    for i, strength in enumerate((2.5, 4.5, 6)):
        pose('Tail.%02d' % (i + 1), x=math.sin(phase - i * .55) * strength, y=math.sin(phase - i * .6) * strength * .6)
    for i in range(len(hair_paths)):
        pose('Hair.%d.01' % i, x=math.sin(phase - .5 - i * .25) * 3, y=math.sin(phase - .5 - i * .3) * 4)
        pose('Hair.%d.02' % i, x=math.sin(phase - 1.1 - i * .25) * 5, y=math.sin(phase - 1.2 - i * .3) * 7)
    for i, name in enumerate(fin_paths):
        pose(name + '.01', x=math.sin(phase - 1.1 + i * .4) * 7, y=math.sin(phase - 1.4 + i * .4) * 4)
        pose(name + '.02', x=math.sin(phase - 1.9 + i * .4) * 10, y=math.sin(phase - 2.1 + i * .4) * 7)
    for side, offset in [('L', 0), ('R', 1.4)]:
        pose('UpperArm.' + side, x=math.sin(phase + offset) * 2, y=math.sin(phase + offset) * 2)
        pose('Forearm.' + side, y=math.sin(phase + offset - .5) * 3)
        pose('Hand.' + side, y=math.sin(phase + offset - 1) * 3)
    root = rig.pose.bones['Root']
    # Root local Y corresponds to world Z; a tiny buoyant bob, with no forward drift.
    root.location.y = math.sin(phase) * .018
    root.keyframe_insert('location', frame=frame)
    for p in rig.pose.bones:
        p.keyframe_insert('rotation_quaternion', frame=frame, group=p.name)
rig.animation_data.action.name = 'Mermaid_Float_HairAndTail_6s'
scene.frame_set(1)
bpy.context.view_layer.update()
mesh.calc_loop_triangles()
triangles = len(mesh.loop_triangles)
assert triangles <= 4000, triangles
assert all(abs(sum(w.values()) - 1) < .0001 for w in weights)
assert all(len(w) <= 2 for w in weights)
assert all(k in arm.bones for w in weights for k in w)
assert len(body.data.materials) == 1

# Export only the actual rig and model. Review lighting and sparkles stay out of FBX.
bpy.ops.object.select_all(action='DESELECT')
body.select_set(True)
rig.select_set(True)
bpy.context.view_layer.objects.active = rig
bpy.ops.export_scene.fbx(filepath=str(SOURCE / 'TutorialMermaid.fbx'), use_selection=True,
    object_types={'ARMATURE', 'MESH'}, axis_forward='-Z', axis_up='Y', add_leaf_bones=False,
    bake_anim=True, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False,
    bake_anim_simplify_factor=0, path_mode='RELATIVE')
bpy.ops.export_scene.gltf(filepath=str(SOURCE / 'TutorialMermaid.glb'), use_selection=True,
    export_format='GLB', export_animations=True)

# Actual model review, with original very sparse hair glints as a separate collection.
review_collection = bpy.data.collections.new('REVIEW_ONLY_Lights_Backdrop_HairGlints')
scene.collection.children.link(review_collection)

def review_object(obj):
    for c in list(obj.users_collection):
        c.objects.unlink(obj)
    review_collection.objects.link(obj)
    return obj

world = bpy.data.worlds.new('Deep teal studio')
world.use_nodes = True
world.node_tree.nodes['Background'].inputs[0].default_value = (.022, .065, .09, 1)
world.node_tree.nodes['Background'].inputs[1].default_value = .55
scene.world = world

def area(name, where, power, size, color):
    light = bpy.data.lights.new(name, 'AREA')
    light.energy, light.size, light.color = power, size, color
    obj = bpy.data.objects.new(name, light)
    review_collection.objects.link(obj)
    obj.location = where
    obj.rotation_euler = (Vector((.1, 0, .6)) - obj.location).to_track_quat('-Z', 'Y').to_euler()

area('Warm broad key', (-2.5, 3.5, 4), 240, 4, (1, .88, .76))
area('Cool silhouette rim', (1.7, -1.8, 2.2), 320, 3, (.52, .82, 1))
area('Soft front fill', (2.5, 3, .2), 110, 3, (.62, .83, 1))
area('Fin gradient fill', (0, 4, -1.0), 95, 3, (1, .93, 1))

background = bpy.data.materials.new('Review radial underwater halo')
background.use_nodes = True
nodes = background.node_tree.nodes
nodes.clear()
out = nodes.new('ShaderNodeOutputMaterial')
em = nodes.new('ShaderNodeEmission')
coord = nodes.new('ShaderNodeTexCoord')
distance = nodes.new('ShaderNodeVectorMath')
distance.operation = 'DISTANCE'
distance.inputs[1].default_value = (.5, .5, 0)
ramp = nodes.new('ShaderNodeValToRGB')
ramp.color_ramp.elements[0].position = .05
ramp.color_ramp.elements[0].color = (.008, .09, .13, 1)
ramp.color_ramp.elements[1].position = .57
ramp.color_ramp.elements[1].color = (.0015, .008, .021, 1)
background.node_tree.links.new(coord.outputs['UV'], distance.inputs[0])
background.node_tree.links.new(distance.outputs['Value'], ramp.inputs[0])
background.node_tree.links.new(ramp.outputs['Color'], em.inputs[0])
background.node_tree.links.new(em.outputs[0], out.inputs[0])
bpy.ops.mesh.primitive_plane_add(size=4.6, location=(0, -2, .4), rotation=(math.pi / 2, 0, 0))
backdrop = review_object(bpy.context.object)
backdrop.name = 'Review_Backdrop'
backdrop.data.materials.append(background)

glow = bpy.data.materials.new('Review_HairGlints_SoftGold')
glow.use_nodes = True
g = glow.node_tree.nodes.get('Principled BSDF')
g.inputs['Base Color'].default_value = (1, .82, .45, 1)
g.inputs['Emission Color'].default_value = (1, .81, .43, 1)
g.inputs['Emission Strength'].default_value = 2.0
glints = []
for i in range(5):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=1, radius=1)
    star = review_object(bpy.context.object)
    star.name = 'Review_HairGlint_%d' % i
    star.data.materials.append(glow)
    glints.append(star)
for frame in range(1, 146):
    scene.frame_set(frame)
    bpy.context.view_layer.update()
    for i, star in enumerate(glints):
        cycle = ((frame - 1) / 144 + i / 5) % 1
        bone_index = i % len(hair_paths)
        tip = rig.matrix_world @ rig.pose.bones['Hair.%d.02' % bone_index].tail
        star.location = tip + Vector((.025 + cycle * .18, .02 + math.sin(cycle * math.tau + i) * .035, cycle * .12))
        size = .0055 * math.sin(cycle * math.pi) ** 2
        star.scale = (size * .65, size * .65, size * 1.5)
        star.keyframe_insert('location', frame=frame)
        star.keyframe_insert('scale', frame=frame)

cam = bpy.data.cameras.new('ModelReviewCamera')
camera = bpy.data.objects.new('ModelReviewCamera', cam)
review_collection.objects.link(camera)
scene.camera = camera
camera.data.type = 'ORTHO'
camera.data.ortho_scale = 3.35
scene.render.engine = 'CYCLES'
scene.render.use_persistent_data = True
try:
    cycles_prefs = bpy.context.preferences.addons['cycles'].preferences
    cycles_prefs.compute_device_type = 'OPTIX'
    cycles_prefs.get_devices()
    gpu_devices = [device for device in cycles_prefs.devices if device.type == 'OPTIX']
    if gpu_devices:
        for device in cycles_prefs.devices:
            device.use = device.type == 'OPTIX'
        scene.cycles.device = 'GPU'
except (RuntimeError, TypeError):
    pass  # The authoring tool is also usable on a CPU-only computer.
scene.cycles.samples = 24 if args.draft else 40
scene.cycles.use_denoising = True
scene.render.resolution_x = 1400
scene.render.resolution_y = 1400
scene.render.resolution_percentage = 65 if args.draft else 100
scene.render.image_settings.file_format = 'PNG'
scene.view_settings.view_transform = 'AgX'
scene.render.film_transparent = False

def view(position=(0, 7, 2.0), target=(.1, 0, .36)):
    camera.location = position
    camera.rotation_euler = (Vector(target) - camera.location).to_track_quat('-Z', 'Y').to_euler()

def render(name):
    scene.render.filepath = str(REVIEW / (name + '.png'))
    bpy.ops.render.render(write_still=True)

view((.1, 7, 1.4))
scene.frame_set(25)
render('Mermaid_Amethyst_Back')
tex.image = atlases['Lagoon']
render('Mermaid_Lagoon_Back')
tex.image = atlases['Amethyst']
view((-2.5, 6, 1.9))
render('Mermaid_Amethyst_ThreeQuarter')

# Save an immediately useful, animated review scene (not an empty export-only file).
view((.1, 7, 1.4))
scene.frame_set(1)
for img in atlases.values():
    img.filepath = '//' + Path(img.filepath_raw).name
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / 'TutorialMermaid.blend'))
report = {
    'vertices': len(vertices), 'triangles': triangles, 'bones': len(arm.bones),
    'skinned_meshes': 1, 'materials': 1, 'max_bone_weights': 2,
    'atlas_size_per_colourway': '256 x 64, opaque',
    'animation': 'Mermaid_Float_HairAndTail_6s: 6 seconds, 24 fps, cyclic',
    'hair': '7 overlapping smooth-shaded locks, 2 bones per lock; 5 separate preview-only glints',
    'physics': 'No cloth, dynamic bones, colliders, or real-time simulation',
    'scope': 'Model review only; not installed in Unity or the tutorial',
    'effects': 'Original minimal hair-glint preview only; requested Asset Store VFX packs not imported',
    'pending': 'Art review, Unity material/import, demonstration gestures, headset validation',
}
(REVIEW / 'metrics.json').write_text(json.dumps(report, indent=2), encoding='utf-8')
(SOURCE / 'README.txt').write_text(
    'Original Tutorial Mermaid - model review\n\n'
    'Open TutorialMermaid.blend, play the timeline (frames 1-145).\n'
    'Amethyst and Lagoon share one mesh/rig/UV atlas. Swap the atlas image to change colourway.\n'
    'FBX and GLB contain only the model, skeleton and six-second float animation.\n'
    'The review-only collection contains lights, backdrop, camera and five animated hair glints.\n'
    'No downloaded models or third-party effects are included.\n'
    'Not yet imported into Unity; proportions and material must be validated in headset.\n\n'
    + json.dumps(report, indent=2) + '\n', encoding='utf-8')

if args.video:
    frames = REVIEW / 'frames'
    frames.mkdir(exist_ok=True)
    scene.render.resolution_x, scene.render.resolution_y = 800, 800
    scene.render.resolution_percentage = 100
    scene.cycles.samples = 12
    scene.render.threads_mode = 'FIXED'
    scene.render.threads = 12
    scene.frame_start, scene.frame_end = 1, 144
    scene.render.filepath = str(frames / 'frame_')
    bpy.ops.render.render(animation=True)
print('TUTORIAL_MERMAID_RESULT ' + json.dumps(report))
