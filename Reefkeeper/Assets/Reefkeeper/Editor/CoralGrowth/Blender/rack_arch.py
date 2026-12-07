"""Rack base F: a mossy driftwood arch. Same job as base B (the tree): four flat cradles
that take table-planted corals. It stands where the hanging nursery used to be.

    blender.exe -b --factory-startup --python rack_arch.py -- OUT_DIR

Then export with export_rack_bases.py (entry "base_F_arch" -> RackBase_Arch).
"""
import math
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

NAME = "base_F_arch"

# Two legs rise into an undulating beam; a crooked spire grows from the crown and a short arm
# reaches out from the right leg, so the four cradles sit at four different heights.
BEAM = [(-0.62, 0.03, -0.01), (-0.59, 0.0, 0.28), (-0.52, 0.0, 0.6), (-0.36, 0.0, 0.79), (-0.14, 0.0, 0.84),
        (0.08, 0.0, 0.82), (0.3, 0.0, 0.85), (0.49, 0.0, 0.71), (0.58, 0.0, 0.38), (0.64, -0.03, -0.01)]
SPIRE = [(0.0, 0.0, 0.84), (0.07, 0.03, 1.0), (-0.05, 0.01, 1.17), (0.02, 0.0, 1.3)]
ARM_END = Vector((0.9, 0.16, 0.56))
ARM = [(0.58, 0.0, 0.36), (0.7, 0.07, 0.4), (0.82, 0.13, 0.47), tuple(ARM_END - Vector((0, 0, 0.05)))]
CRADLES = [Vector((-0.34, 0.0, 0.9)), Vector((0.3, 0.0, 0.91)), Vector((0.02, 0.0, 1.35)), ARM_END]


def build():
    paths = [(BEAM, 0.09, 0.06, True), (SPIRE, 0.06, 0.042, False), (ARM, 0.05, 0.034, False)]
    paths += rc.roots(Vector(BEAM[0]), (2.3, 3.9), 0.24, 0.05) + rc.roots(Vector(BEAM[-1]), (-0.8, 0.8), 0.24, 0.05)
    rc.driftwood(paths, 1.38)
    for c in CRADLES:
        rc.cradle(c)
    objs = bs.wood_objects()
    bs.apply_relic(objs, bs.relic_material("RelicWood", moss_up=(-0.25, 0.55), moss_amount=0.3))

    # a couple of river stones holding the left foot down
    stones = [bs.stone((-0.72, -0.14, 0.05), 0.16, 0.13, 0.13, 11, 0.1),
              bs.stone((-0.5, 0.2, 0.04), 0.1, 0.09, 0.09, 12, -0.15)]
    bs.apply_relic(stones, bs.relic_material("RelicStone", (0.20, 0.13, 0.11, 1), (0.36, 0.25, 0.21, 1)))

    for t, r, turns in ((0.12, 0.1, 3), (0.88, 0.1, 2)):
        c, d = bs.along(BEAM, t)
        bs.rope_band(c, d, r, turns=turns, seed=t)
    moss_targets = [o for o in objs if o.name.startswith("Driftwood")]
    bs.moss_clumps(moss_targets, 1000, seed=11, min_up=0.4, size=(0.007, 0.018))
    return Vector((0.1, 0, 0.62)), 2.3


if __name__ == "__main__":
    rc._mats.clear()
    scene = rc.reset()
    bs.soft_world(scene)
    center, size = build()
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, NAME + ".blend"))
    rc.OUT = OUT
    for i, (ang, elev) in enumerate([(-30, 18), (150, 16)]):
        rc.render(f"{NAME}_{i + 1}", center, size, angle=ang, elev=elev)
