"""Rack base G: a mossy ship's frame, salvaged from the wreck. Same job as base B (the tree):
four flat cradles that take table-planted corals. A sunken keel log lies on the sand, two ribs
curve up out of it like a lyre, a post rises between them and a thwart is lashed across.

    blender.exe -b --factory-startup --python rack_ribs.py -- OUT_DIR

Then export with export_rack_bases.py (entry "base_G_ribs" -> RackBase_Ribs).
"""
import os
import sys

sys.dont_write_bytecode = True

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else "D:/blender-5.2.3/projects/coral_growth/bases"
sys.argv = sys.argv[:sys.argv.index("--") + 1] + [OUT] if "--" in sys.argv else sys.argv

import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

import bases as bs  # noqa: E402  (also patches rc.driftwood / rc.cradle to the chunky relic look)

rc = bs.rc

NAME = "base_G_ribs"

KEEL = [(-0.62, 0.02, 0.07), (-0.3, -0.01, 0.09), (0.0, 0.0, 0.1), (0.3, 0.01, 0.09), (0.6, -0.02, 0.06)]
LEFT_TIP = Vector((-0.5, 0.0, 1.12))
RIGHT_TIP = Vector((0.46, 0.0, 0.94))
LEFT_RIB = [(-0.12, 0.0, 0.1), (-0.38, 0.0, 0.3), (-0.56, 0.0, 0.62), (-0.55, 0.0, 0.9), tuple(LEFT_TIP - Vector((0, 0, 0.05)))]
RIGHT_RIB = [(0.12, 0.0, 0.1), (0.36, 0.0, 0.28), (0.52, 0.0, 0.56), tuple(RIGHT_TIP - Vector((0, 0, 0.05)))]
POST_TOP = Vector((0.04, 0.0, 0.74))
POST = [(0.0, 0.0, 0.1), (0.04, 0.02, 0.4), (0.02, 0.0, 0.6), tuple(POST_TOP - Vector((0, 0, 0.05)))]
THWART = [(-0.57, 0.0, 0.52), (-0.2, -0.03, 0.5), (0.2, -0.03, 0.49), (0.53, 0.0, 0.51)]  # ends lower: no upward lead
KNEE_END = Vector((-0.66, -0.2, 0.46))
KNEE = [(-0.5, 0.0, 0.33), (-0.6, -0.1, 0.36), tuple(KNEE_END - Vector((0, 0, 0.05)))]
CRADLES = [LEFT_TIP, RIGHT_TIP, POST_TOP, KNEE_END]


def build():
    paths = [(KEEL, 0.085, 0.07, True), (LEFT_RIB, 0.065, 0.042, False), (RIGHT_RIB, 0.065, 0.042, False),
             (POST, 0.05, 0.038, False), (THWART, 0.036, 0.03, True), (KNEE, 0.04, 0.032, False)]
    rc.driftwood(paths, 1.15)
    for c in CRADLES:
        rc.cradle(c)
    objs = bs.wood_objects()
    bs.apply_relic(objs, bs.relic_material("RelicWood", moss_up=(-0.25, 0.55), moss_amount=0.3))

    # rope lashings where the thwart meets the ribs, and around the keel
    for pts, t, r, turns in ((LEFT_RIB, 0.47, 0.072, 2), (RIGHT_RIB, 0.55, 0.072, 2), (KEEL, 0.25, 0.1, 3), (KEEL, 0.78, 0.1, 2)):
        c, d = bs.along(pts, t)
        bs.rope_band(c, d, r, turns=turns, seed=t)
    stones = [bs.stone((0.5, 0.2, 0.05), 0.14, 0.11, 0.11, 21, 0.12),
              bs.stone((-0.28, -0.2, 0.04), 0.09, 0.08, 0.08, 22, -0.1)]
    bs.apply_relic(stones, bs.relic_material("RelicStone", (0.20, 0.13, 0.11, 1), (0.36, 0.25, 0.21, 1)))
    bs.moss_clumps([o for o in objs if o.name.startswith("Driftwood")], 1000, seed=21, min_up=0.4, size=(0.007, 0.018))
    return Vector((0.0, 0, 0.55)), 2.1


if __name__ == "__main__":
    rc._mats.clear()
    scene = rc.reset()
    bs.soft_world(scene)
    center, size = build()
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, NAME + ".blend"))
    rc.OUT = OUT
    for i, (ang, elev) in enumerate([(-30, 18), (150, 16)]):
        rc.render(f"{NAME}_{i + 1}", center, size, angle=ang, elev=elev)
