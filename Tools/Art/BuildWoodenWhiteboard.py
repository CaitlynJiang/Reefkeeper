"""Author an editable floor-standing wooden whiteboard. No downloaded dependencies.

Run: blender --background --python Tools/Art/BuildWoodenWhiteboard.py
Outputs editable .blend, Unity FBX, topology report, and studio previews.
All dimensions are metres; Blender front is -Y and height is +Z.
"""
from pathlib import Path
import bpy
import json
import math
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "ArtSource/Whiteboard"
MESHES = ROOT / "Reefkeeper/Assets/Reefkeeper/Meshes/Whiteboard"
PREVIEWS = ROOT / "artifacts/whiteboard-2026-11-29"
for directory in (SOURCE, MESHES, PREVIEWS):
    directory.mkdir(parents=True, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.unit_settings.system = 'METRIC'
scene.unit_settings.scale_length = 1

# Linear colour values sampled from our existing MC_5_StandRack material manifest.
PALETTE = {
    "Whiteboard_WoodHoney": (0.5271151, 0.2307401, 0.0843762, 1),
    "Whiteboard_WoodShade": (0.2961383, 0.1169707, 0.0466651, 1),
    "Whiteboard_Surface": (0.89, 0.89, 0.82, 1),
}

def material(name, rgba):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = rgba
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get('Principled BSDF')
    bsdf.inputs['Base Color'].default_value = rgba
    bsdf.inputs['Roughness'].default_value = 0.76
    return mat

mats = {name: material(name, color) for name, color in PALETTE.items()}
wood = mats['Whiteboard_WoodHoney']
shade = mats['Whiteboard_WoodShade']
white = mats['Whiteboard_Surface']

def empty(name, parent=None):
    obj = bpy.data.objects.new(name, None)
    scene.collection.objects.link(obj)
    obj.parent = parent
    obj.empty_display_size = 0.06
    return obj

root = empty('WoodenWhiteboard')
board = empty('Board', root)
board.location.z = .85  # Keep the 900x580mm panel, raise its bottom to 1.07m.
stand = empty('Stand', root)
parts = []

def box(name, pos, size, mat, parent, bevel=0.004):
    bpy.ops.mesh.primitive_cube_add(size=1, location=pos)
    obj = bpy.context.object
    obj.name = name
    obj.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    obj.data.materials.append(mat)
    if bevel:
        mod = obj.modifiers.new('Soft edges - one segment', 'BEVEL')
        mod.width = bevel
        mod.segments = 1
        bpy.ops.object.modifier_apply(modifier=mod.name)
    obj.parent = parent
    parts.append(obj)
    return obj

def beam(name, a, b, width, depth, mat, parent):
    a, b = Vector(a), Vector(b)
    obj = box(name, (a+b)/2, (width, depth, (b-a).length), mat, parent)
    obj.rotation_euler = (b-a).to_track_quat('Z', 'Y').to_euler()
    return obj

def join(objects, name, parent):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.object.join()
    joined = bpy.context.object
    joined.name = name
    joined.parent = parent
    # Centre origin simplifies moving/rotating groups in the Unity Inspector.
    bpy.ops.object.origin_set(type='ORIGIN_GEOMETRY', center='BOUNDS')
    # A joined pair must not retain the first slanted leg's axes: that creates
    # extremely loose renderer bounds after Unity transforms its local AABB.
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return joined

# 900 x 580 mm board. Frame is shallow and bevelled, with real edge thickness.
# Panel front is inset from the frame face; frame rails meet at square butt joints.
frame = [
    box('Top rail', (0, 0, .779), (.90, .048, .042), wood, board),
    box('Bottom rail', (0, 0, .241), (.90, .048, .042), wood, board),
    box('Left stile', (-.429, 0, .510), (.042, .048, .496), wood, board),
    box('Right stile', (.429, 0, .510), (.042, .048, .496), wood, board),
]
join(frame, 'WoodFrame', board)
box('PanelBacking', (0, .003, .510), (.818, .020, .498), white, board, .0015)

# The artwork face is its own 0..1 UV quad: future printed diagrams can be
# assigned to this material without text on the back or UV edits.
mesh = bpy.data.meshes.new('ArtworkFace')
mesh.from_pydata([(-.405,-.0075,.265), (.405,-.0075,.265),
                 (.405,-.0075,.755), (-.405,-.0075,.755)], [], [(0,1,2,3)])
mesh.update()
uv = mesh.uv_layers.new(name='ArtworkUV')
for loop, coord in zip(uv.data, [(0,0),(1,0),(1,1),(0,1)]):
    loop.uv = coord
face = bpy.data.objects.new('ArtworkFace', mesh)
scene.collection.objects.link(face)
face.data.materials.append(white)
face.parent = board
parts.append(face)
box('Tray', (0, -.033, .218), (.56, .105, .025), wood, board, .004)

# Long floor-standing tripod. Keep each leg separate for uneven seabed placement.
# The rails connect behind the panel; no support crosses the writing face.
beam('LeftLeg', (-.34,-.16,.022), (-.12,.12,1.53), .043, .047, shade, stand)
beam('RightLeg', (.34,-.16,.022), (.12,.12,1.53), .043, .047, shade, stand)
beam('RearLeg', (0,.38,.022), (0,.12,1.53), .045, .047, shade, stand)
braces = [
    beam('Lower crossbar', (-.285,-.09,.40), (.285,-.09,.40), .030, .032, shade, stand),
    beam('Rear brace', (0,-.09,.40), (0,.315,.40), .028, .030, shade, stand),
    box('Lower mounting rail', (0,.055,1.085), (.40,.080,.035), shade, stand, .003),
    box('Upper mounting rail', (0,.084,1.475), (.32,.140,.035), shade, stand, .003),
]
join(braces, 'Braces', stand)

root['Dimensions'] = '0.90m wide x 1.65m high; floor origin at feet'
root['Artwork'] = 'Blank ArtworkFace quad, full 0..1 UVs; no text or decals included'
board['Authoring'] = 'Edit Board scale for board proportions; Stand is independent'
stand['Authoring'] = 'LeftLeg, RightLeg, RearLeg and Braces are separate editable objects'

models = [obj for obj in root.children_recursive if obj.type == 'MESH']
bpy.context.view_layer.update()
lowest = min((obj.matrix_world @ vertex.co).z for obj in models for vertex in obj.data.vertices)
board.location.z -= lowest
stand.location.z -= lowest
bpy.context.view_layer.update()
world_corners = [obj.matrix_world @ vertex.co for obj in models for vertex in obj.data.vertices]
stand_corners = [obj.matrix_world @ vertex.co for obj in stand.children_recursive if obj.type == 'MESH' for vertex in obj.data.vertices]
counts = {}
for obj in models:
    obj.data.calc_loop_triangles()
    counts[obj.name] = len(obj.data.loop_triangles)
    assert all(len(poly.vertices) >= 3 for poly in obj.data.polygons)
total = sum(counts.values())
assert total < 1000, total

for obj in scene.objects:
    obj.select_set(obj == root or obj in root.children_recursive)
bpy.context.view_layer.objects.active = root
bpy.ops.export_scene.fbx(
    filepath=str(MESHES / 'WoodenWhiteboard.fbx'), use_selection=True,
    object_types={'EMPTY','MESH'}, use_mesh_modifiers=True,
    mesh_smooth_type='FACE', apply_unit_scale=True,
    apply_scale_options='FBX_SCALE_ALL', global_scale=1,
    axis_forward='-Z', axis_up='Y', add_leaf_bones=False,
    bake_anim=False, path_mode='STRIP')

report = dict(triangles=total, mesh_objects=len(models), triangles_by_object=counts,
              variant='floor-standing tripod', width_m=.9, board_height_m=.58,
              nominal_total_height_m=1.65, total_height_m=max(p.z for p in world_corners),
              board_bottom_m=.22+board.location.z,
              palette_linear=PALETTE, source_front='-Y', unity_front='-Z after prefab helper normalization',
              artwork_uv='single front quad, 0..1', texture_files=0,
              physics='none', runtime_scripts=0,
              bounds_blender_min=[min(p[i] for p in world_corners) for i in range(3)],
              bounds_blender_max=[max(p[i] for p in world_corners) for i in range(3)],
              stand_front_y=min(p.y for p in stand_corners), stand_back_y=max(p.y for p in stand_corners))
(SOURCE / 'whiteboard-report.json').write_text(json.dumps(report, indent=2))

# Studio lights and cameras live only in the editable .blend, not in the FBX.
scene.render.engine = 'CYCLES'
scene.cycles.samples = 48
scene.cycles.use_denoising = True
scene.render.resolution_x = 1600
scene.render.resolution_y = 1800
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = 'PNG'
scene.view_settings.view_transform = 'AgX'
world = bpy.data.worlds.new('Soft blue-green studio')
world.use_nodes = True
world.node_tree.nodes['Background'].inputs['Color'].default_value = (.18,.27,.27,1)
world.node_tree.nodes['Background'].inputs['Strength'].default_value = .65
scene.world = world
floor_mat = material('Preview floor - not exported', (.16,.28,.27,1))
box('Preview floor - not exported', (0,0,-.020), (200,200,.04), floor_mat, None, 0)

def area(name, pos, target, energy, color, size):
    data = bpy.data.lights.new(name, 'AREA')
    data.energy = energy
    data.color = color
    data.shape = 'DISK'
    data.size = size
    obj = bpy.data.objects.new(name, data)
    scene.collection.objects.link(obj)
    obj.location = pos
    obj.rotation_euler = (Vector(target)-obj.location).to_track_quat('-Z','Y').to_euler()

area('Broad softbox', (-1.5,-2,3), (0,0,.85), 180, (1,.93,.81), 2.8)
area('Cool fill', (2,-1,2), (0,0,.85), 80, (.75,.9,1), 2)
area('Edge light', (.4,1.4,2.8), (0,0,.85), 140, (1,.92,.74), 1.5)
camera_data = bpy.data.cameras.new('PreviewCamera')
camera = bpy.data.objects.new('PreviewCamera', camera_data)
scene.collection.objects.link(camera)
scene.camera = camera
camera_data.type = 'ORTHO'
camera_data.ortho_scale = 2.10

def render(name, pos, target):
    camera.location = pos
    camera.rotation_euler = (Vector(target)-camera.location).to_track_quat('-Z','Y').to_euler()
    scene.render.filepath = str(PREVIEWS / name)
    bpy.ops.render.render(write_still=True)

render('WoodenWhiteboard_three_quarter_FloorStanding.png', (1.5,-3.5,1.9), (0,.06,.85))
render('WoodenWhiteboard_front_FloorStanding.png', (0,-3,.97), (0,0,.84))
render('WoodenWhiteboard_back_FloorStanding.png', (-1.6,3.5,2.1), (0,.10,.85))
# Keep preview collection items named explicitly so artists can distinguish them.
for obj in scene.objects:
    obj.select_set(obj == root or obj in root.children_recursive)
bpy.context.view_layer.objects.active = root
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / 'WoodenWhiteboard.blend'))
print('WHITEBOARD_REPORT', json.dumps(report))
