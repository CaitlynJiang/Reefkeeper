"""Convert the supplied Feed_Box GLB to a static, editable Unity FBX.
Run Blender in background with --python this-file. Source artwork stays untouched.
"""
import json
from pathlib import Path
import bpy

repo = Path(__file__).resolve().parents[2]
source = repo / "ArtSource/Fertilizer"
target = repo / "Reefkeeper/Assets/Reefkeeper/Art/Fertilizer"
target.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(source / "glb/Feed_Box.glb"))
bpy.context.scene.frame_set(1)
for obj in list(bpy.data.objects):
    obj.animation_data_clear()
    if "_Stream" in obj.name or "_Pile" in obj.name:
        bpy.data.objects.remove(obj, do_unlink=True)
palette = []
for mat in bpy.data.materials:
    bsdf = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None) if mat.use_nodes else None
    color = list(bsdf.inputs["Base Color"].default_value) if bsdf else list(mat.diffuse_color)
    texture = bool(bsdf and bsdf.inputs["Base Color"].is_linked)
    palette.append(dict(name=mat.name, color=color, textured=texture))
(target / "palette.json").write_text(json.dumps(dict(materials=palette), indent=2), encoding="utf-8")
for img in bpy.data.images:
    if img.size[0] > 0 and img.name != "Render Result":
        img.filepath_raw = str(target / "Feed_Atlas.png")
        img.file_format = "PNG"
        img.save()
        break
bpy.ops.object.select_all(action="SELECT")
bpy.ops.export_scene.fbx(filepath=str(target / "Feed_Box.fbx"), use_selection=True,
    object_types={"MESH", "EMPTY"}, apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
    axis_forward="-Z", axis_up="Y", bake_anim=False, path_mode="STRIP", add_leaf_bones=False)
print("FEED_IMPORT_OK", [(o.name, tuple(round(v, 3) for v in o.location)) for o in bpy.data.objects if o.type == "EMPTY"])
