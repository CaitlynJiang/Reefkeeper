"""Convert the seal pup (ArtSource/Seal/Seal.glb, made in D:\blender-5.2.3\projects\seal) to FBX for Unity.

    blender.exe -b --factory-startup --python seal_pup.py

The project has no glTF importer, so this is the import step; shapes and key frames are untouched:
    Seal.glb -> Meshes/Seal/SealPup.fbx     skinned mesh + Seal_Swim / Seal_TurnL / Seal_TurnR / Seal_Idle / Seal_Roll
                Textures/Seal/SealPup.png   its atlas
The mesh keeps two materials, 'SealPup_Toon' and 'SealPup_Outline' (inverted hull), like the turtle.
"""
import os
import sys

sys.dont_write_bytecode = True
import bpy  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
REEF = os.path.normpath(os.path.join(HERE, "..", "..", ".."))
REPO = os.path.normpath(os.path.join(REEF, "..", "..", ".."))
SRC = os.path.join(REPO, "ArtSource", "Seal", "Seal.glb")
MESH, TEX = os.path.join(REEF, "Meshes", "Seal"), os.path.join(REEF, "Textures", "Seal")
for d in (MESH, TEX):
    os.makedirs(d, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.scene.render.fps = 30                           # the clips were authored at 30 fps
bpy.ops.import_scene.gltf(filepath=SRC, bone_heuristic="BLENDER", disable_bone_shape=True)
for o in list(bpy.data.objects):                            # bone display shapes
    if o.type == "MESH" and o.name.startswith("Icosphere"):
        bpy.data.objects.remove(o)
arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
mesh = next(o for o in bpy.data.objects if o.type == "MESH")
img = next(i for s in mesh.material_slots if s.material for n in s.material.node_tree.nodes
           if n.type == "TEX_IMAGE" and n.image for i in [n.image])
img.filepath_raw, img.file_format = os.path.join(TEX, "SealPup.png"), "PNG"
img.save()
for s in mesh.material_slots:
    outline = s.material.name.startswith("Outline")
    name = "SealPup_Outline" if outline else "SealPup_Toon"
    s.material = bpy.data.materials.get(name) or bpy.data.materials.new(name)
ad = arm.animation_data_create()                            # the exporter skips objects without animation data
for t in list(ad.nla_tracks):
    ad.nla_tracks.remove(t)
ad.action = None
for pb in arm.pose.bones:
    pb.matrix_basis.identity()
for a in bpy.data.actions:
    print("[seal] action", a.name, tuple(a.frame_range))
arm.name, mesh.name = "SealPup", "SealPup_Mesh"
print("[seal] mesh", sum(len(p.vertices) - 2 for p in mesh.data.polygons), "tris,", len(arm.data.bones), "bones:",
      ", ".join(b.name for b in arm.data.bones))
bpy.ops.object.select_all(action="DESELECT")
for o in (arm, mesh):
    o.hide_set(False)
    o.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(
    filepath=os.path.join(MESH, "SealPup.fbx"), use_selection=True, object_types={"MESH", "ARMATURE", "EMPTY"},
    apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=False,
    axis_forward="-Z", axis_up="Y", mesh_smooth_type="OFF", add_leaf_bones=False,
    use_armature_deform_only=False, bake_anim=True, bake_anim_use_all_actions=True,
    bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
    path_mode="STRIP", colors_type="NONE")
print("[seal] done")
