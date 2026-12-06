"""Preview video of the pour: feed_pour.mp4 (both props side by side, 960x720, 24 fps, frames 1..120).
blender.exe -b feed.blend --python export_mp4.py [-- still.png FRAME]   (optional: render one frame to check framing)
"""
import os, sys
import bpy
from mathutils import Vector

HERE = os.path.dirname(bpy.data.filepath)
sc = bpy.context.scene
r = sc.render
r.resolution_x, r.resolution_y = 960, 720
cam = sc.camera
cam.data.lens = 35
tgt = Vector((.02, -.12, .34))
cam.location = tgt + Vector((.55, -2.05, .55))
cam.rotation_euler = (tgt - cam.location).to_track_quat("-Z", "Y").to_euler()
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if argv:
    sc.frame_set(int(argv[1]))
    r.filepath = argv[0]
    bpy.ops.render.render(write_still=True)
else:
    if hasattr(r.image_settings, "media_type"):
        r.image_settings.media_type = "VIDEO"
    r.image_settings.file_format = "FFMPEG"
    r.ffmpeg.format, r.ffmpeg.codec = "MPEG4", "H264"
    r.ffmpeg.constant_rate_factor, r.ffmpeg.ffmpeg_preset = "HIGH", "GOOD"
    r.ffmpeg.audio_codec = "NONE"
    r.use_file_extension = False
    sc.frame_start, sc.frame_end = 1, 120
    r.filepath = os.path.join(HERE, "feed_pour.mp4")
    bpy.ops.render.render(animation=True)
    print("MP4_DONE", r.filepath)
