"""Convert the hand-made hawksbill (ArtSource/SeaTurtle/*.glb) to FBX for Unity (Blender 5.2, background).

    blender.exe -b --factory-startup --python sea_turtle.py

The project has no glTF importer, so this is the import step. Shapes and key frames are untouched:
    Turtle.glb        -> Meshes/SeaTurtle/SeaTurtle.fbx       skinned mesh + Turtle_Swim / Turtle_Eat / Turtle_Rest
                         Textures/SeaTurtle/SeaTurtle.png     its 1024 atlas
    Turtle_Coral.glb  -> Meshes/SeaTurtle/TurtleCoral.fbx     Coral_Shaker (4 corals, one mesh) + rock + Coral_Shake
                         Textures/SeaTurtle/TurtleCoral.png   its flat colours as a small palette
Meshes keep two materials, '<name>_Toon' and '<name>_Outline' (inverted hull), like the cat and the stall.
"""
import os
import sys

sys.dont_write_bytecode = True
import bpy  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
REEF = os.path.normpath(os.path.join(HERE, "..", "..", ".."))
REPO = os.path.normpath(os.path.join(REEF, "..", "..", ".."))
SRC = os.path.join(REPO, "ArtSource", "SeaTurtle")
MESH, TEX = os.path.join(REEF, "Meshes", "SeaTurtle"), os.path.join(REEF, "Textures", "SeaTurtle")


def start(glb):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = 30                       # the clips were authored at 30 fps
    bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, glb), bone_heuristic="BLENDER", disable_bone_shape=True)
    for o in list(bpy.data.objects):                        # bone display shapes
        if o.type == "MESH" and o.name.startswith("Icosphere"):
            bpy.data.objects.remove(o)


def export(objs, name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.hide_set(False)
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(MESH, name + ".fbx"), use_selection=True, object_types={"MESH", "ARMATURE", "EMPTY"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=False,
        axis_forward="-Z", axis_up="Y", mesh_smooth_type="OFF", add_leaf_bones=False,
        use_armature_deform_only=False, bake_anim=True, bake_anim_use_all_actions=True,
        bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
        path_mode="STRIP", colors_type="NONE")


def set_material(slot, name):
    slot.material = bpy.data.materials.get(name) or bpy.data.materials.new(name)


def turtle():
    start("Turtle.glb")
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    mesh = next(o for o in bpy.data.objects if o.type == "MESH")
    img = next(i for i in bpy.data.images if i.name.startswith("Turtle_Atlas"))
    img.filepath_raw, img.file_format = os.path.join(TEX, "SeaTurtle.png"), "PNG"
    img.save()
    for s in mesh.material_slots:
        set_material(s, "SeaTurtle_Outline" if s.material.name.startswith("Outline") else "SeaTurtle_Toon")
    ad = arm.animation_data_create()                        # the exporter skips objects without animation data
    for t in list(ad.nla_tracks):
        ad.nla_tracks.remove(t)
    ad.action = None
    for pb in arm.pose.bones:
        pb.matrix_basis.identity()
    for a in bpy.data.actions:
        print("[turtle] action", a.name, tuple(a.frame_range))
    arm.name, mesh.name = "SeaTurtle", "SeaTurtle_Mesh"
    print("[turtle] mesh", sum(len(p.vertices) - 2 for p in mesh.data.polygons), "tris,", len(arm.data.bones), "bones")
    export([arm, mesh], "SeaTurtle")


def srgb(c):
    return c * 12.92 if c <= 0.0031308 else 1.055 * c ** (1 / 2.4) - 0.055


def coral():
    start("Turtle_Coral.glb")
    mats = [m for m in bpy.data.materials if m.name.startswith("Tc_")]
    cell, n = 8, len(mats)
    img = bpy.data.images.new("TurtleCoral", cell * n, cell)
    px = []
    for _ in range(cell):
        for m in mats:
            c = next(x for x in m.node_tree.nodes if x.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value
            px += [srgb(c[0]), srgb(c[1]), srgb(c[2]), 1.0] * cell
    img.pixels = px
    img.filepath_raw, img.file_format = os.path.join(TEX, "TurtleCoral.png"), "PNG"
    img.save()
    index = {m.name: i for i, m in enumerate(mats)}
    meshes = [o for o in bpy.data.objects if o.type == "MESH"]
    for o in meshes:
        uv = o.data.uv_layers.new(name="UVMap")
        names = [s.material.name for s in o.material_slots]
        for p in o.data.polygons:
            k = index.get(names[p.material_index], 0)
            for li in p.loop_indices:
                uv.data[li].uv = ((k + 0.5) / n, 0.5)
        for s, nm in zip(o.material_slots, names):
            set_material(s, "TurtleCoral_Outline" if nm.startswith("Outline") else "TurtleCoral_Toon")
    shaker = bpy.data.objects["Coral_Shaker"]
    corals = [o for o in meshes if o.parent == shaker]
    bpy.ops.object.select_all(action="DESELECT")
    for o in corals:
        o.select_set(True)
    bpy.context.view_layer.objects.active = next(o for o in corals if o.name.endswith("CoralA"))
    bpy.ops.object.join()
    joined = bpy.context.view_layer.objects.active
    joined.name = "TurtleCoral_Branches"
    for a in bpy.data.actions:
        print("[turtle] coral action", a.name, tuple(a.frame_range))
    print("[turtle] coral", sum(len(p.vertices) - 2 for o in bpy.data.objects if o.type == "MESH" for p in o.data.polygons), "tris")
    export([o for o in bpy.data.objects if o.type in {"MESH", "EMPTY"}], "TurtleCoral")


for d in (MESH, TEX):
    os.makedirs(d, exist_ok=True)
turtle()
coral()
print("[turtle] done")
