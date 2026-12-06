"""Export Feed_Bag / Feed_Box to glb/ with the pour animation as one clip named "Pour".
blender.exe -b feed.blend --python export_feed.py
Reuses tools/export_glb.py (toon->PBR, extras, apply modifiers) and only changes the glTF call
to ACTIVE_ACTIONS mode so tilt/stream/pile/flap keys land in a single clip "Pour" (frames 1..120 @24fps)."""
import os, sys, bpy
HERE = os.path.dirname(os.path.abspath(__file__))
TOOL = os.path.join(HERE, "..", "..", "tools", "export_glb.py")
bpy.context.scene.frame_set(1)
sys.argv = [sys.argv[0], "--", os.path.join(HERE, "glb"), "Feed_"]
src = open(TOOL, encoding="utf-8").read()
old = 'export_yup=True, export_image_format="AUTO")'
assert old in src
new = ('export_yup=True, export_image_format="AUTO", export_animations=True, '
       'export_animation_mode="ACTIVE_ACTIONS", export_nla_strips_merged_animation_name="Pour", '
       'export_frame_range=True, export_force_sampling=True, export_optimize_animation_size=True)')
src = src.replace(old, new)
exec(compile(src, TOOL, "exec"), {"__name__": "__main__", "__file__": TOOL})
