"""Convert the huajuan hermit crab (ArtSource/Huajuan) to FBX for Unity.

    blender.exe -b --factory-startup --python huajuan_crab.py

The project has no glTF importer, so this is the import step. Shapes, baked colours and the *_Outline hulls
come from Crab_Huajuan.glb (the huajuan-roll shell version); the key frames come from huajuan_anim.blend, because the glb's exporter dropped
every channel that holds still for a whole clip (in Hide the eye stalks are down and the claw covers the face
for all 61 frames, so the glb's Hide has no keys for them and the eyes would stay up).

    -> Meshes/Huajuan/Crab_Huajuan.fbx            the crab, no animation (pivots and parts, no skinning)
       Meshes/Huajuan/Crab_Huajuan@<Clip>.fbx     one clip each: Hide, Peek, LookAround, Startle, Scurry
       Meshes/Huajuan/Crab_Huajuan.materials.json  material -> texture or flat colour, for HuajuanCrabBuilder
       Textures/Huajuan/*.png                      the baked colour maps
Every clip keys every pivot, so switching clips never keeps the last clip's pose.
"""
import json
import os
import sys

sys.dont_write_bytecode = True
import bpy  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
REEF = os.path.normpath(os.path.join(HERE, "..", "..", ".."))
REPO = os.path.normpath(os.path.join(REEF, "..", "..", ".."))
SRC = os.path.join(REPO, "ArtSource", "Huajuan")
MESH, TEX = os.path.join(REEF, "Meshes", "Huajuan"), os.path.join(REEF, "Textures", "Huajuan")
CLIPS = ["Hide", "Peek", "LookAround", "Startle", "Scurry"]
for d in (MESH, TEX):
    os.makedirs(d, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.fps = 30                                              # authored at 30 fps
bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, "Crab_Huajuan.glb"))
root = bpy.data.objects["Crab_Huajuan"]


def tree(o):
    yield o
    for c in o.children:
        yield from tree(c)


objs = list(tree(root))

# ---- the huajuan shell on its back (dough core + 5 rolls), bigger (art direction). CrH_ShellRig is keyed, its
# parts are not, so each part is moved and scaled about the bottom front of the shell.
# The rolls share one mesh, so this works on the parts' transforms, not on mesh data; outlines follow as children.
SHELL_SCALE = 1.5
if SHELL_SCALE != 1.0:
    from mathutils import Matrix, Vector
    rig = bpy.data.objects["CrH_ShellRig"]
    parts = [c for c in rig.children if c.type == "MESH"]
    bpy.context.view_layer.update()
    to_rig = rig.matrix_world.inverted()
    pts = [to_rig @ (c.matrix_world @ v.co) for c in parts for v in c.data.vertices]
    down = (to_rig.to_3x3() @ Vector((0, 0, -1))).normalized()     # world down, in the rig's space
    mid = sum(pts, Vector()) / len(pts)
    base = max(pts, key=lambda q: (q - mid).dot(down))
    ahead = (to_rig.to_3x3() @ Vector((0, -1, 0))).normalized()    # the crab faces glTF +Z = Blender -Y
    front = max(pts, key=lambda q: (q - mid).dot(ahead))
    # bottom front of the shell: it grows up and back, and the front roll stays clear of the eyes
    pivot = mid + down * (base - mid).dot(down) + ahead * (front - mid).dot(ahead)
    grow = Matrix.Translation(pivot) @ Matrix.Scale(SHELL_SCALE, 4) @ Matrix.Translation(-pivot)
    for c in parts:
        c.matrix_parent_inverse = grow @ c.matrix_parent_inverse
    print("[huajuan] shell x", SHELL_SCALE, "parts", [c.name for c in parts])

# ---- the glb's own (incomplete) clips go; the blend's come in
for o in objs:
    if o.animation_data:
        o.animation_data_clear()
for a in list(bpy.data.actions):
    bpy.data.actions.remove(a)
with bpy.data.libraries.load(os.path.join(SRC, "huajuan_anim.blend"), link=False) as (src, dst):
    dst.actions = [n for n in src.actions if n.split("_", 1)[0] in CLIPS]
actions = {a.name: a for a in dst.actions if a}
animated = sorted({n.split("_", 1)[1] for n in actions})
print("[huajuan] actions", len(actions), "for", len(animated), "pivots")
for name in animated:
    o = bpy.data.objects[name]
    o.rotation_mode = "XYZ"                                     # the blend keys Euler angles


def use_clip(clip):
    start, end = 1e9, -1e9
    for name in animated:
        o = bpy.data.objects[name]
        act = actions.get(f"{clip}_{name}")
        ad = o.animation_data_create()
        ad.action = act
        if act is not None and hasattr(ad, "action_slot") and len(act.slots):
            ad.action_slot = act.slots[0]
        if act is not None:
            start, end = min(start, act.frame_range[0]), max(end, act.frame_range[1])
    sc.frame_start, sc.frame_end = int(round(start)), int(round(end))
    sc.frame_set(sc.frame_start)
    return sc.frame_start, sc.frame_end


# ---- baked colour maps and the material table
table = []
for m in bpy.data.materials:
    if not m.node_tree:
        continue
    img = next((n.image for n in m.node_tree.nodes if n.type == "TEX_IMAGE" and n.image), None)
    bsdf = next((n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
    entry = {"name": m.name, "outline": m.name.startswith("Outline"), "texture": "", "color": [1.0, 1.0, 1.0, 1.0]}
    if img is not None:
        img.filepath_raw, img.file_format = os.path.join(TEX, img.name + ".png"), "PNG"
        img.save()
        entry["texture"] = img.name
    elif bsdf is not None:
        entry["color"] = list(bsdf.inputs["Base Color"].default_value)
    table.append(entry)
with open(os.path.join(MESH, "Crab_Huajuan.materials.json"), "w", encoding="utf-8") as f:
    json.dump({"materials": table}, f, indent=1)

tris = sum(len(p.vertices) - 2 for o in objs if o.type == "MESH" for p in o.data.polygons)
print("[huajuan] tris", tris, "materials", len(table))


def export(path, anim):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.hide_set(False)
        o.select_set(True)
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH", "EMPTY"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=False,
        axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", add_leaf_bones=False,
        bake_anim=anim, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False,
        bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0, bake_anim_step=1.0,
        path_mode="STRIP", colors_type="NONE")


# the rest pose (Hide's first frame: crouched, eyes down, claw over the face) for the model itself
use_clip("Hide")
export(os.path.join(MESH, "Crab_Huajuan.fbx"), False)
for clip in CLIPS:
    a, b = use_clip(clip)
    print(f"[huajuan] clip {clip} frames {a}-{b}")
    export(os.path.join(MESH, f"Crab_Huajuan@{clip}.fbx"), True)
print("[huajuan] done")
