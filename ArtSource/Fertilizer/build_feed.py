"""Fertilizer bag + fertilizer/feed box that pour pellets (cel-shaded, brown outline, stall palette).
blender.exe -b --factory-startup --python build_feed.py
Metres, front faces -Y, ground z=0. Each prop root (Feed_Bag / Feed_Box) holds:
  <prop>_Tilt        pivot the pour animation tilts (root itself stays on the ground)
  <prop>_Socket      empty at the opening: spawn point / direction for pellets in game (+Z of the socket = out)
  <prop>_Stream      falling pellet column (hidden by scale ~0 except while pouring)
  <prop>_Pile        pellet mound on the ground (grows while pouring)
  Box only: Feed_Box_Spout  hinged pour flap (custom prop open_angle)
One shared 1024 atlas (labels + pellet texture). Animation: scene timeline 1..120 = "Pour".
"""
import math
import os
import random
import sys

sys.path.insert(0, r"D:\blender-5.2.3\tools")
import bmesh  # noqa: E402
import bpy  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402
from toonkit import *  # noqa: E402,F403
import toonkit as tk  # noqa: E402

tk.lowpoly()
HERE = r"D:\blender-5.2.3\projects\feed"
OUT = os.path.join(HERE, "feed.blend")
LINE = "#4A3328"
rnd = random.Random(3)
reset_scene()

C = dict(kraft="#C9A06A", kraft_d="#8A6640", box="#86A86F", box_d="#5F8752", lid="#9DBB86", hole="#3A2A1E",
         handle="#C9543A", pellet="#D9B678", cream="#F3E6C8")
M = {k: toon(f"Fd_{k}", v) for k, v in C.items()}

# ---------------------------------------------------------------- atlas
S = 1024
img = np.zeros((S, S, 3), np.float32)
hexa = lambda h: np.array([int(h[i:i + 2], 16) / 255 for i in (1, 3, 5)], np.float32)
R_BAGLABEL, R_BOXLABEL, R_PELLET = (0, .5, .5, 1), (.5, .5, 1, 1), (0, 0, .5, .5)


def window(r):
    x0, y0, x1, y1 = (int(q * S) for q in r)
    yy, xx = np.mgrid[y0:y1, x0:x1]
    return (slice(y0, y1), slice(x0, x1)), (xx + .5 - x0) / (x1 - x0), (yy + .5 - y0) / (y1 - y0)


def ell(a, b, cx, cy, rx, ry, ang=0.0):
    ca, sa = math.cos(ang), math.sin(ang)
    dx, dy = a - cx, b - cy
    return ((dx * ca + dy * sa) / rx) ** 2 + ((-dx * sa + dy * ca) / ry) ** 2 < 1


def sprout(t, a, b, cx, cy, s):
    t[(np.abs(a - cx) < .018 * s) & (b > cy - .20 * s) & (b < cy + .05 * s)] = hexa("#4E7A3E")
    t[ell(a, b, cx - .085 * s, cy + .08 * s, .10 * s, .045 * s, .55)] = hexa("#6FA55A")
    t[ell(a, b, cx + .085 * s, cy + .08 * s, .10 * s, .045 * s, -.55)] = hexa("#7DB862")


def label(r, base, band, band2):
    sl, a, b = window(r)
    t = np.empty((*a.shape, 3), np.float32)
    t[:] = hexa(base)
    t[b > .80] = hexa(band)
    t[b < .14] = hexa(band2)
    t[(b > .76) & (b < .80)] = hexa("#FFFFFF") * .9 + hexa(band) * .1
    return sl, a, b, t


# bag label: red top band, sprout, a row of pellets, green foot band
sl, a, b, t = label(R_BAGLABEL, "#F3E6C8", "#C9543A", "#6FA55A")
sprout(t, a, b, .5, .48, 1.2)
for k in range(5):
    t[ell(a, b, .26 + k * .12, .25, .035, .03)] = hexa("#B98B4E")
t[(np.abs(b - .25) < .003)] = t[(np.abs(b - .25) < .003)]
img[sl] = t
# box label: orange band, big sun + sprout
sl, a, b, t = label(R_BOXLABEL, "#F7F1E3", "#F28C3A", "#C9543A")
t[ell(a, b, .70, .60, .13, .13)] = hexa("#F6C454")
sprout(t, a, b, .42, .44, 1.45)
img[sl] = t
# pellet texture: tan with darker / lighter dots
sl, a, b = window(R_PELLET)
t = np.empty((*a.shape, 3), np.float32)
t[:] = hexa(C["pellet"])
for _ in range(70):
    cx, cy, r_ = rnd.random(), rnd.random(), rnd.uniform(.03, .045)
    t[ell(a, b, cx, cy, r_, r_ * .85, rnd.uniform(0, 3))] = hexa(rnd.choice(("#C49A5A", "#E8C98E")))
img[sl] = t
rgba = np.concatenate([img, np.ones((S, S, 1), np.float32)], 2)
atlas = bpy.data.images.new("Feed_Atlas", S, S)
atlas.pixels.foreach_set(rgba.ravel())
atlas.filepath_raw, atlas.file_format = os.path.join(HERE, "feed_atlas.png"), "PNG"
atlas.save()
atlas.pack()


def tex_base(nt):
    t = node(nt, "ShaderNodeTexImage")
    t.image = atlas
    t.name = t.label = "FEED_ATLAS"
    return t.outputs["Color"]


M_ATLAS = toon("Fd_Atlas", tex_base)


def remap_uv(o, r):
    for d in o.data.uv_layers[0].data:
        d.uv = (r[0] + (r[2] - r[0]) * d.uv[0], r[1] + (r[3] - r[1]) * d.uv[1])


def planar_uv(o, r, size):
    me = o.data
    uv = me.uv_layers.new(name="UVMap") if not me.uv_layers else me.uv_layers[0]
    for li, lp in enumerate(me.loops):
        co = me.vertices[lp.vertex_index].co
        u, v = (co.x / size + .5) % 1, (co.y / size + .5) % 1
        uv.data[li].uv = (r[0] + (r[2] - r[0]) * u, r[1] + (r[3] - r[1]) * v)


def pellets(name, pts, r, mat, parent=None, loc=None):
    """Many tiny low-poly pellets in one mesh."""
    bm = bmesh.new()
    for p in pts:
        rr = r * rnd.uniform(.75, 1.2)
        m = Matrix.Translation(p) @ Matrix.Diagonal((rr, rr, rr * .8, 1))
        bmesh.ops.create_uvsphere(bm, u_segments=4, v_segments=3, radius=1, matrix=m)
    o = new_obj(name, mesh_from(bm, name, smooth=False))
    o.data.materials.append(mat)
    if parent:
        o.parent = parent
    if loc:
        o.location = loc
    return o


def mound(name, rx, h, mat, parent=None, loc=None):
    """Pellet heap: a low dome with lumpy edge, pellet texture on top."""
    bm = bmesh.new()
    rings = []
    for i, s in enumerate((0, .35, .65, .88, 1.0)):
        if s == 0:
            rings.append([bm.verts.new((0, 0, h))])
            continue
        z = h * (1 - s ** 1.6)
        rings.append([bm.verts.new(((rx * s) * (1 + .08 * math.sin(5 * k * 2 * math.pi / 14 + i)) * math.cos(2 * math.pi * k / 14),
                                    (rx * s) * (1 + .08 * math.sin(5 * k * 2 * math.pi / 14 + i)) * math.sin(2 * math.pi * k / 14), z))
                      for k in range(14)])
    for ra, rb in zip(rings, rings[1:]):
        for k in range(14):
            kk = (k + 1) % 14
            bm.faces.new((ra[0], rb[k], rb[kk]) if len(ra) == 1 else (ra[k], rb[k], rb[kk], ra[kk]))
    o = new_obj(name, mesh_from(bm, name))
    planar_uv(o, R_PELLET, rx * 1.6)
    o.data.materials.append(mat)
    if parent:
        o.parent = parent
    if loc:
        o.location = loc
    return o


# ================================================================= fertilizer bag
BW, BD, BH = .17, .085, .50


def bag_pt(p):
    """Cube coords (-1..1) -> rounded, slightly bulging paper sack."""
    n = 5.5
    q = Vector(p)
    m = (abs(q.x) ** n + abs(q.y) ** n + abs(q.z) ** n) ** (1 / n)
    q = q / m
    zz = (q.z + 1) / 2                                  # 0 bottom .. 1 top
    narrow = 1 - .05 * smooth(.75, 1.0, zz)             # slightly gathered toward the mouth
    bulge = 1 + .30 * (1 - q.x * q.x) ** 1.5 * math.sin(math.pi * min(max(zz, 0), 1)) ** .7   # filled sack
    sag = .010 * (1 - q.x * q.x) * smooth(.85, 1.0, zz)                                       # paper dips at the mouth
    return Vector((q.x * BW * narrow, q.y * BD * bulge * narrow, max(zz * BH - sag, .0)))


def smooth(a, b, x):
    t = min(max((x - a) / (b - a), 0.0), 1.0)
    return t * t * (3 - 2 * t)


bag = new_obj("Feed_Bag")
bag_tilt = new_obj("Feed_Bag_Tilt")
bag_tilt.parent = bag
bag_tilt.location = (0, 0, .18)                         # held around the middle
bm = bmesh.new()
bmesh.ops.create_cube(bm, size=2)
bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=4, use_grid_fill=True)
for v in bm.verts:
    v.co = bag_pt(v.co) - Vector((0, 0, .18))
bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_center_median().z > BH - .18 - .025], context="FACES")
body = new_obj("Feed_Bag_Body", mesh_from(bm, "Feed_Bag_Body"))
body.parent = bag_tilt
body.data.materials.append(M["kraft"])
body.data.materials.append(M["kraft_d"])
sol = body.modifiers.new("Wall", "SOLIDIFY")
sol.thickness, sol.offset, sol.material_offset = .006, -1, 1
OUTLINED.append((body, .006))
rim_z = max(v.co.z for v in body.data.vertices)
rx_ = max(abs(v.co.x) for v in body.data.vertices if v.co.z > rim_z - .01)
ry_ = max(abs(v.co.y) for v in body.data.vertices if v.co.z > rim_z - .01)
from collections import Counter  # noqa: E402
_ec = Counter(tuple(sorted(e)) for p_ in body.data.polygons for e in p_.edge_keys)
_bv = {i for e, n_ in _ec.items() if n_ == 1 for i in e}                  # open (mouth) boundary
rim = sorted({tuple(round(c, 4) for c in body.data.vertices[i].co) for i in _bv}, key=lambda c: math.atan2(c[1], c[0]))
rim = [Vector(c) * Vector((1.03, 1.06, 1)) + Vector((0, 0, .006)) for c in rim]
rope("Feed_Bag_Cuff", rim + rim[:1], .013, M["kraft"], sides=6, line=.005, parent=bag_tilt, caps=False)   # rolled paper
pile_in = mound("Feed_Bag_Fill", 1.0, .35, M_ATLAS, parent=bag_tilt, loc=(0, 0, rim_z - .045))
pile_in.scale = (rx_ * .92, ry_ * .88, .10)
lab = surface("Feed_Bag_Label", 6, 6, lambda u, v: tuple(bag_pt((-.62 + 1.24 * u, -1, -.55 + 1.15 * v)) +
                                                          Vector((0, -.003, -.18))), M_ATLAS, parent=bag_tilt)
remap_uv(lab, R_BAGLABEL)
bag_sock = new_obj("Feed_Bag_Socket")
bag_sock.empty_display_type, bag_sock.empty_display_size = "SINGLE_ARROW", .08
bag_sock.parent = bag_tilt
bag_sock.location = (0, -ry_ * .3, rim_z + .01)

# ================================================================= fertilizer box (carton with flip spout + handle)
XW, XD, XH = .085, .055, .24
box_ = new_obj("Feed_Box")
box_tilt = new_obj("Feed_Box_Tilt")
box_tilt.parent = box_
box_tilt.location = (0, 0, .10)
box("Feed_Box_Body", (0, 0, XH / 2 - .10), (XW, XD, XH / 2), M["box"], bev=.010, line=.005, parent=box_tilt)
box("Feed_Box_Top", (0, 0, XH - .10 + .004), (XW - .004, XD - .004, .006), M["lid"], bev=.004, line=.004, parent=box_tilt)
HX, HY = .045, -.030                                    # spout hole near the front-right of the top
box("Feed_Box_Hole", (HX, HY, XH - .10 + .0095), (.028, .016, .0012), M["hole"], bev=0, line=0, parent=box_tilt)
hinge = new_obj("Feed_Box_Spout")
hinge.parent = box_tilt
hinge.location = (HX, HY + .016, XH - .10 + .011)       # hinge on the back edge of the hole
hinge["open_angle"] = -1.9
box("Feed_Box_Flap", (0, -.017, .002), (.030, .018, .0025), M["handle"], bev=.0015, line=.003, parent=hinge)
box("Feed_Box_Tab", (0, -.036, .006), (.012, .003, .006), M["handle"], bev=.001, line=0, parent=hinge)
rope("Feed_Box_Handle", [(-.055, .012, XH - .10 + .006), (-.05, .012, XH - .10 + .045), (0, .012, XH - .10 + .06),
                         (.02, .012, XH - .10 + .045), (.025, .012, XH - .10 + .006)], .007, M["handle"], sides=6,
     line=.003, parent=box_tilt)
lab2 = surface("Feed_Box_Label", 1, 1, lambda u, v: (-.072 + .144 * u, -XD - .0015, .02 - .10 + .17 * v), M_ATLAS,
               parent=box_tilt)
remap_uv(lab2, R_BOXLABEL)
box_sock = new_obj("Feed_Box_Socket")
box_sock.empty_display_type, box_sock.empty_display_size = "SINGLE_ARROW", .06
box_sock.parent = box_tilt
box_sock.location = (HX, HY, XH - .10 + .012)

# ================================================================= pour rig: stream + ground pile, animation
TILT = {"Feed_Bag": (1.85, 26, .34), "Feed_Box": (2.05, 20, .36)}     # forward tilt (rad), frames, lift (m)
scene = bpy.context.scene
scene.render.fps = 30
scene.frame_start, scene.frame_end = 1, 120


def key(o, path, frames):
    for f, val in frames:
        setattr(o, path, val)
        o.keyframe_insert(path, frame=f)


for root, tilt, sock in ((bag, bag_tilt, bag_sock), (box_, box_tilt, box_sock)):
    ang, t_up, lift = TILT[root.name]
    base = tilt.location.copy()
    tilt.rotation_euler = (ang, 0, 0)
    tilt.location = base + Vector((0, .05, lift))
    bpy.context.view_layer.update()
    m = sock.matrix_world.copy()
    tilt.rotation_euler = (0, 0, 0)
    tilt.location = base
    bpy.context.view_layer.update()
    drop = m.translation.z
    # stream hangs from the socket; kept pointing straight down by counter-rotating its parent pivot
    sp = new_obj(f"{root.name}_StreamPivot")
    sp.parent = sock
    sp.empty_display_size = .02
    pts = []
    for i in range(34):
        t = i / 33
        spread = .006 + .030 * t
        pts.append(Vector((rnd.uniform(-1, 1) * spread, rnd.uniform(-1, 1) * spread - .02 * t, -drop * t * 1.02)))
    stream = pellets(f"{root.name}_Stream", pts, .008, M["pellet"], parent=sp)
    pile = mound(f"{root.name}_Pile", .11, .05, M_ATLAS, parent=root, loc=(m.translation.x, m.translation.y, 0))
    pile.scale = (.01, .01, .01)
    # timeline: lift + tilt, (box: flap opens), stream on, settle back
    key(tilt, "rotation_euler", [(1, (0, 0, 0)), (6, (0, 0, 0)), (1 + t_up, (ang, 0, 0)), (92, (ang, 0, 0)), (114, (0, 0, 0))])
    up = base + Vector((0, .05, lift))
    key(tilt, "location", [(1, base), (1 + t_up * .6, up), (92, up), (100, up), (118, base)])            # pick it up first
    key(sp, "rotation_euler", [(1, (0, 0, 0)), (1 + t_up, (-ang, 0, 0)), (92, (-ang, 0, 0)), (116, (0, 0, 0))])
    on, off = 1 + t_up + 4, 88
    key(stream, "scale", [(1, (.001,) * 3), (on - 1, (.001,) * 3), (on, (1, 1, .05)), (on + 8, (1, 1, 1)),
                          (off, (1, 1, 1)), (off + 6, (1, 1, .001)), (off + 7, (.001,) * 3)])
    key(stream, "location", [(f, (rnd.uniform(-.004, .004), rnd.uniform(-.004, .004), 0)) for f in range(on, off, 4)])
    key(pile, "scale", [(1, (.01,) * 3), (on + 6, (.01,) * 3), (off + 4, (1, 1, 1)), (120, (1, 1, 1))])
    root["pour_tilt"] = ang
key(hinge, "rotation_euler", [(1, (0, 0, 0)), (12, (hinge["open_angle"], 0, 0)), (96, (hinge["open_angle"], 0, 0)),
                              (112, (0, 0, 0))])                 # flap opens before the box tips

finish_outlines(outline_material(LINE), min_size=.03)
for r in (bag_tilt, box_tilt):
    merge_static(r)
make_instances([bag, box_], {"Feed_Bag": [((-.3, 0, 0), (0, 0, 0))], "Feed_Box": [((.35, 0, 0), (0, 0, 0))]})
surface("Floor", 1, 1, lambda u, v: (-20 + 40 * u, -20 + 40 * v, 0), toon("Floor", "#EAD5A6"))
stage("#EFE8D8", world_strength=.6, sun_energy=3.0, sun_rot=(.85, 0, -.45))
camera((.4, -1.7, .75), (0, 0, .2), lens=40, res=(1400, 900))
scene.frame_set(1)
bpy.ops.wm.save_as_mainfile(filepath=OUT)
print("BUILT", OUT)
