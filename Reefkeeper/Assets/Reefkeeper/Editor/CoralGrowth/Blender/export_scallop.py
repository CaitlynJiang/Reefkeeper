"""Export the three scallop colourways (D:\\blender-5.2.3\\projects\\scallop) for the reef tour.

    blender.exe -b --python export_scallop.py

Per colourway (Shell_1_White, Shell_2_Coral, Shell_3_Red): modifiers applied, the toon colours baked to
one small texture, parts joined into one mesh with the origin at the bottom centre (it stands on the
sand), exported as Meshes/SwimTour/Scallop_<Colour>.fbx with materials Scallop_<Colour>_Toon / _Outline
that Unity remaps by name. Reuses export_toon_models.py; the .blend is opened read-only.
"""
import os
import sys

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, r"D:\blender-5.2.3\tools")

import bpy  # noqa: E402
import export_toon_models as toon  # noqa: E402
from toonkit import include_assets  # noqa: E402

REEF = os.path.normpath(os.path.join(HERE, "..", "..", ".."))
MESH_DIR = os.path.join(REEF, "Meshes", "SwimTour")
toon.TEX_DIR = os.path.join(REEF, "Textures", "SwimTour")
SOURCE = r"D:\blender-5.2.3\projects\scallop\scallop.blend"
SHELLS = [("Shell_1_White", "White"), ("Shell_2_Coral", "Coral"), ("Shell_3_Red", "Red")]


def descendants(o):
    for c in o.children:
        yield c
        yield from descendants(c)


def export(root_name, colour):
    bpy.ops.wm.open_mainfile(filepath=SOURCE)
    include_assets()
    root = bpy.data.objects[root_name]
    meshes = [o for o in descendants(root) if o.type == "MESH"]
    toon.apply_all_modifiers(meshes)
    name = "Scallop_" + colour
    toon.unwrap_bake(meshes, name, 512)
    bpy.ops.object.select_all(action="DESELECT")
    for o in meshes:
        o.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
    bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = ob.data.name = name
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    # origin at the bottom centre, so it stands on whatever it is placed on
    vs = [v.co for v in ob.data.vertices]
    cx = (min(v.x for v in vs) + max(v.x for v in vs)) / 2
    cy = (min(v.y for v in vs) + max(v.y for v in vs)) / 2
    lo = min(v.z for v in vs)
    for v in ob.data.vertices:
        v.co.x -= cx
        v.co.y -= cy
        v.co.z -= lo
    print(f"[scallop] {name}: {toon.tris([ob])} tris, dims {tuple(round(d, 3) for d in ob.dimensions)}")
    os.makedirs(MESH_DIR, exist_ok=True)
    toon.export_fbx([ob], os.path.join(MESH_DIR, name + ".fbx"))


for root_name, colour in SHELLS:
    export(root_name, colour)
print("[scallop] done")
