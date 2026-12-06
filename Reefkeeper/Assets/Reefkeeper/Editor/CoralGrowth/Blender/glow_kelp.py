"""Glow kelp: giant kelp carrying glowing seed bulbs (Blender 5.2, background mode).

Body: long, slender swaying strands (not a tree): one main strand, tall plants with one or two thinner
strands twisted round it low down, short wavy leaves all the way up and a crown of long leaves on top. Same pipeline as the seaweed in
coral_generator.py: vertex-colour gradients baked with speckle into one texture per model, and
UV2 = sway weight (0 root .. 1 tip) + phase for the "Lit Sway" shader.

Seeds: their own model (GlowKelp_Seeds.fbx). A bunch of teardrop bulbs, each hanging on its own
thin stalk from one node (the origin), drooping under their weight. Two meshes:
    GlowKelp_Seeds        stalks + the glowing core inside each bulb (opaque)
    GlowKelp_SeedShells   the clear skin around each core (transparent)
UV0 = (kind, along): kind 0 = stalk, 0.5 = core, 1 = shell; along = 0 at the node .. 1 at the bulb tip.
UV2.x = how much the bulb swings on its stalk (0 at the node).
Each kelp exports "Seed_<i>_w<weight>_p<phase>" empties (no rotation) where a bunch hangs; the Unity
builder puts one there and makes it sway with its stipe at that height.

    blender.exe -b --factory-startup --python glow_kelp.py -- [--no-export] [--preview] [--no-bake]
"""
import argparse
import math
import os
import random
import sys

import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import coral_generator as cg   # noqa: E402  (helpers: Builder, lathe, ramp, paint material, bake)

MESH_DIR = os.path.join(cg.MESH_DIR, "GlowKelp")
TEX_DIR = os.path.join(cg.TEX_DIR, "GlowKelp")
WORK = os.path.join(cg.REPO_ROOT, "Blender", "CoralGrowth")

STIPE = [(0.0, cg.hexc("3A3418")), (0.5, cg.hexc("5C5420")), (1.0, cg.hexc("7E7428"))]
BLADE = [(0.0, cg.hexc("54501C")), (0.3, cg.hexc("8A7E26")), (0.7, cg.hexc("B9A136")), (1.0, cg.hexc("D6C25A"))]
BLADDER = [(0.0, cg.hexc("9C8A2A")), (1.0, cg.hexc("D8BE4E"))]
HOLD = (cg.hexc("3B3A2A"), cg.hexc("5C5A3E"))
TWIG = [(0.0, cg.hexc("5C5420")), (1.0, cg.hexc("8C8A30"))]
DOWN = Vector((0, 0, -1))

# name, seed, height (m), strands, strands that carry a seed bunch under their crown
KELPS = [
    ("GlowKelp_Tall", 11, 10.0, 3, [0, 1]),
    ("GlowKelp_Mid", 23, 7.0, 2, [0]),
    ("GlowKelp_Young", 37, 4.5, 1, []),
]


def frame_from(origin, z_axis, ref=Vector((1, 0, 0))):
    """Matrix with local +Z along z_axis at origin (local X kept close to ref)."""
    z = z_axis.normalized()
    x = (ref - z * ref.dot(z))
    if x.length < 1e-4:
        x = Vector((0, 1, 0)) - z * z.y
    x.normalize()
    y = z.cross(x)
    m = Matrix((x, y, z)).transposed().to_4x4()
    m.translation = origin
    return m


class Strand:
    """One long, slender kelp strand rising from the holdfast to height Hs: a slow S-curve.
    Companion strands (braid > 0) wind round the main strand low down, then drift a little apart."""

    def __init__(self, base, Hs, rng, main=None, az=0.0, spread=0.0, turns=0.0):
        self.base, self.H, self.main = base, Hs, main
        self.a = [rng.uniform(0.025, 0.045) * Hs, rng.uniform(0.02, 0.04) * Hs]
        self.f = [rng.uniform(0.9, 1.5), rng.uniform(0.7, 1.3)]
        self.o = [rng.uniform(0, math.tau), rng.uniform(0, math.tau)]
        self.az, self.spread, self.turns = az, spread, turns

    def P(self, t):
        if self.main is not None:
            m = self.main.P(min(1.0, t * self.H / self.main.H))
            r = 0.028 + self.spread * max(0.0, (t - 0.18) / 0.82) ** 1.6
            th = self.az + self.turns * math.tau * min(t, 0.3) / 0.3 + 0.6 * t
            return Vector((m.x + r * math.cos(th), m.y + r * math.sin(th), t * self.H + 0.02))
        x = self.a[0] * (math.sin(t * math.pi * self.f[0] + self.o[0]) - math.sin(self.o[0]))
        y = self.a[1] * (math.sin(t * math.pi * self.f[1] + self.o[1]) - math.sin(self.o[1]))
        return self.base + Vector((x, y, t * self.H))

    def T(self, t):
        e = 1e-3
        return (self.P(min(1, t + e)) - self.P(max(0, t - e))).normalized()


def tube(b, path, radius, rings, seg, colour, sway_of, sxy_of=None, cap=True):
    """Tube along path(s) -> (point, tangent) for s in 0..1. colour(s), sway_of(s), sxy_of(s) per ring."""
    ring_ids = []
    ref = Vector((1, 0, 0))
    for i in range(rings + 1):
        s = i / rings
        p, tan = path(s)
        f = frame_from(p, tan, ref)
        ref = f.col[0].xyz            # carry the side vector along: no twisting
        r = radius(s)
        extra = dict(sxy=sxy_of(s)) if sxy_of else {}
        ids = [b.vert(f @ Vector((r * math.cos(math.tau * j / seg), r * math.sin(math.tau * j / seg), 0)),
                      col=colour(s), sway=sway_of(s), **extra) for j in range(seg)]
        ring_ids.append(ids)
    for lo, hi in zip(ring_ids, ring_ids[1:]):
        for j in range(seg):
            b.face((lo[j], lo[(j + 1) % seg], hi[(j + 1) % seg], hi[j]))
    if cap:
        tip, tan = path(1.0)
        extra = dict(sxy=sxy_of(1.0)) if sxy_of else {}
        c = b.vert(tip + tan * radius(1.0) * 0.8, col=colour(1.0), sway=sway_of(1.0), **extra)
        for j in range(seg):
            b.face((ring_ids[-1][j], ring_ids[-1][(j + 1) % seg], c))


def blade(b, frame, L, W, shape_ph, sway, sway_span, arch, crinkle=0.22, rows=12, us=(-1.0, -0.33, 0.33, 1.0)):
    """Broad giant-kelp blade along local +Z (width along local Y), turning toward local +X as it
    grows: arch is the total turn in radians (~2 = rises, arches over and hangs).
    Lance-shaped with a short stalk at the bladder, crinkled across its width."""
    grid = []
    x = z = 0.0
    ds = L / rows
    for i in range(rows + 1):
        t = i / rows
        if i:
            a_mid = arch * ((t - 0.5 / rows) ** 1.25)
            x += math.sin(a_mid) * ds
            z += math.cos(a_mid) * ds
        a = arch * t ** 1.25
        nx, nz = math.cos(a), -math.sin(a)
        # narrow stalk for the first few %, broadest at ~40%, long pointed tip
        w = W * (0.12 + 0.88 * math.sin(math.pi * min(1.0, t ** 0.75)) ** 0.8) * (1 - t ** 4) if t > 0.04 else W * 0.12
        row = []
        for u in us:
            # wrinkles across the blade, strongest at the edges (like the bullate blades of giant kelp)
            crease = crinkle * w * (abs(u) ** 1.4) * math.sin(t * 46 + shape_ph * 3 + u * 1.2)
            bulge = 0.18 * w * math.sin(t * 17 + shape_ph) * (1 - u * u)
            off = crease + bulge + 0.04 * L * math.sin(t * 5 + shape_ph) * t
            p = frame @ Vector((x + nx * off, u * w, z + nz * off))
            shade = 0.82 if abs(u) < 0.5 else 1.0                 # darker along the middle
            col = cg.ramp(BLADE, 0.15 + 0.85 * t) * shade
            row.append(b.vert(p, col=col, sway=(sway + sway_span * t, 0.0)))
        grid.append(row)
    for i in range(rows):
        for c in range(len(us) - 1):
            b.face((grid[i][c], grid[i][c + 1], grid[i + 1][c + 1], grid[i + 1][c]))
    return grid


def set_phase(b, start, phase):
    """Give every vertex added since `start` the stipe's sway phase."""
    for k in range(start, len(b.sway_p)):
        b.sway_p[k] = phase


def build_kelp(b, H, n_strands, bunches, rng, lod=0):
    """A tall swaying kelp: one main strand (plus thinner ones twisted round it), short wavy leaves
    all the way up, a crown of long leaves at each top and the seed bunches tucked under the crowns.
    lod 1: same strands (the random draws for them come first), far fewer and simpler leaves.
    Returns the seed sockets: [(position, weight, phase)]."""
    sockets = []
    far = lod > 0
    for k in range(6):                       # holdfast: a knot of root lumps on the sand
        a = k * math.tau / 6 + rng.uniform(-0.4, 0.4)
        base = Vector((math.cos(a) * 0.08, math.sin(a) * 0.08, 0))
        cg.lathe(b, cg.rock_profile(rng.uniform(0.05, 0.09), rng.uniform(0.06, 0.1)), 4 if far else 7,
                 cg.make_place(Matrix.Translation(base), 0.08, seed=k + 3, wob=0.25, freq=2.5),
                 cg.palette_paint(None, rock=HOLD), smooth=True)

    phase0 = rng.random()
    main = Strand(Vector((0, 0, 0.03)), H, rng)
    strands = [(main, 0.017, phase0)]
    az0 = rng.uniform(0, math.tau)
    for i in range(1, n_strands):
        Hs = H * rng.uniform(0.62, 0.85)
        st = Strand(None, Hs, rng, main=main, az=az0 + i * math.tau / n_strands,
                    spread=rng.uniform(0.25, 0.5), turns=rng.uniform(0.8, 1.3) * (1 if i % 2 else -1))
        strands.append((st, 0.012, (phase0 + 0.06 * i) % 1.0))

    for si, (st, R, phase) in enumerate(strands):
        start = len(b.v)
        Hs = st.H
        rings = max(10, int(Hs * (2.5 if far else 6)))
        tube(b, lambda s, st=st: (st.P(s), st.T(s)), lambda s, R=R: R * (1 - 0.5 * s), rings, 3 if far else 5,
             lambda s: cg.ramp(STIPE, s), lambda s, Hs=Hs: (s * Hs / H, 0.0))

        # short wavy leaves in pairs, spiralling up the strand ("feather boa")
        step = 0.15 if far else 0.085
        n = int(Hs * 0.86 / step)
        spin = rng.uniform(0, math.tau)
        for k in range(n):
            t = 0.07 + 0.83 * k / max(1, n - 1)
            p, tan = st.P(t), st.T(t)
            w = t * Hs / H
            grow = 0.55 + 0.45 * math.sin(math.pi * min(1.0, t * 1.15))   # small low down, fullest mid-way
            for side in (0.0, math.pi):
                az = spin + k * 2.4 + side + rng.uniform(-0.35, 0.35)
                tilt = rng.uniform(0.55, 0.95)
                f = frame_from(p, tan) @ Matrix.Rotation(az, 4, "Z") @ Matrix.Rotation(tilt, 4, "Y")
                f = frame_from(p, f.col[2].xyz) @ Matrix.Rotation(rng.uniform(-0.4, 0.4), 4, "Z")
                blade(b, f, rng.uniform(0.36, 0.58) * grow * (1.15 if far else 1.0),
                      rng.uniform(0.04, 0.056) * (0.7 + 0.3 * grow) * (1.25 if far else 1.0),
                      rng.uniform(0, math.tau), w, 0.03, arch=rng.uniform(1.2, 2.1), crinkle=0.0 if far else 0.3,
                      rows=3 if far else 5, us=(-1.0, 1.0) if far else (-1.0, 0.0, 1.0))

        # crown: long leaves fountaining from the top
        top_t = 0.92
        nc = 5 if far else 8
        for k in range(nc):
            t = top_t + 0.08 * k / (nc - 1)
            p, tan = st.P(t), st.T(t)
            az = k * 2.4 + rng.uniform(-0.3, 0.3)
            f = frame_from(p, tan) @ Matrix.Rotation(az, 4, "Z") @ Matrix.Rotation(rng.uniform(0.2, 0.6), 4, "Y")
            f = frame_from(p, f.col[2].xyz)
            blade(b, f, rng.uniform(0.75, 1.1) * min(1.0, Hs / 7), rng.uniform(0.06, 0.08), rng.uniform(0, math.tau),
                  t * Hs / H, 0.1, arch=rng.uniform(1.4, 2.4), crinkle=0.0 if far else 0.25, rows=5 if far else 9,
                  us=(-1.0, 0.0, 1.0) if far else (-1.0, -0.33, 0.33, 1.0))

        # the glowing bunch hangs just under the crown, a little off the strand
        if si in bunches:
            tc = 0.885
            p, tan = st.P(tc), st.T(tc)
            side = frame_from(Vector(), tan).col[0].xyz
            sockets.append((p + side * 0.06, tc * Hs / H, phase))
        set_phase(b, start, phase)
    return sockets


# ---------------------------------------------------------------- seeds

def teardrop(L, R):
    """Bulb hanging from its neck at z=0 down to its round end at z=L (local +Z = down the bulb)."""
    return [(0.0, 0.0, cg.TIP, 0.0, 0), (R * 0.22, 0.02 * L, cg.TIP, 0.02, 0), (R * 0.32, 0.12 * L, cg.TIP, 0.12, 0),
            (R * 0.62, 0.3 * L, cg.TIP, 0.3, 0), (R * 0.9, 0.5 * L, cg.TIP, 0.5, 0), (R * 1.0, 0.66 * L, cg.TIP, 0.66, 0),
            (R * 0.94, 0.8 * L, cg.TIP, 0.8, 0), (R * 0.72, 0.92 * L, cg.TIP, 0.92, 0), (R * 0.38, 0.985 * L, cg.TIP, 0.985, 0),
            (0.0, L, cg.TIP, 1.0, 0)]


def build_seeds(core, shell, rng):
    """A bell of 11 bulbs, each on its own drooping stalk from the node at the origin."""
    n = 13
    POD = cg.hexc("FFD45A")
    for k in range(n):
        az = k * math.radians(137.5) + rng.uniform(-0.25, 0.25)
        ring = (k + 0.5) / n                            # inner bulbs hang steeper and shorter
        elev = math.radians(rng.uniform(-25, 10) - 55 * (1 - ring))
        d0 = Vector((math.cos(az) * math.cos(elev), math.sin(az) * math.cos(elev), math.sin(elev)))
        Ls = rng.uniform(0.035, 0.09) + 0.03 * ring
        horiz = Vector((d0.x, d0.y, 0)).normalized()
        P1 = d0 * Ls * 0.6
        P2 = P1 + horiz * Ls * 0.25 + DOWN * Ls * 0.55

        def stalk(s, P1=P1, P2=P2):
            # quadratic curve: leaves the node along d0, then droops
            q = P1 * (2 * s * (1 - s)) + P2 * (s * s)
            d = (P1 * (2 * (1 - 2 * s)) + P2 * (2 * s))
            return q, d.normalized()
        swing = lambda s: (0.5 * s, 0.0)                # how far it swings on its stalk
        tube(core, stalk, lambda s: 0.0032 * (1 - 0.3 * s), 4, 3, lambda s: POD, swing,
             sxy_of=lambda s: (0.0, 0.3 * s), cap=False)
        end, tan = stalk(1.0)
        axis = (tan * 0.35 + DOWN * 0.65).normalized()
        Lp = rng.uniform(0.075, 0.1)
        Rp = Lp * rng.uniform(0.36, 0.42)
        f = frame_from(end - axis * 0.004, axis)
        place = cg.make_place(f, Lp, seed=k, wob=0.04, freq=3.0)
        # clear skin
        cg.lathe(shell, teardrop(Lp, Rp), 8, place,
                 lambda part, h, p: dict(col=POD, sway=(0.5 + 0.5 * h, 0.0), sxy=(1.0, 0.3 + 0.7 * h)))
        # glowing core, low in the bulb
        cf = f @ Matrix.Translation((0, 0, Lp * 0.36))
        cg.lathe(core, teardrop(Lp * 0.6, Rp * 0.62), 6, cg.make_place(cf, Lp * 0.6, seed=k + 50, wob=0.06, freq=3.0),
                 lambda part, h, p: dict(col=POD, sway=(0.65 + 0.35 * h, 0.0), sxy=(0.5, 0.45 + 0.55 * h)))
    # the knot the stalks grow from
    cg.lathe(core, [(0.0, -0.014, cg.BODY, 0, 0), (0.014, -0.008, cg.BODY, 0.3, 0), (0.016, 0.006, cg.BODY, 0.6, 0),
                    (0.0, 0.014, cg.BODY, 1, 0)], 6, cg.make_place(Matrix.Identity(4), 0.02, seed=1, wob=0.0),
             lambda part, h, p: dict(col=POD, sway=(0.0, 0.0), sxy=(0.0, 0.0)))


def export(objs, path):
    bpy.ops.object.select_all(action="DESELECT")
    for ob in objs:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH", "EMPTY"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
        axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_mesh_modifiers=True,
        add_leaf_bones=False, bake_anim=False, path_mode="STRIP", colors_type="NONE")


def baked(name, b, col, args, speckle=0.05, size=512):
    ob = b.to_object(name, col)
    mat = cg.paint_material(name, speckle, 20.0)
    ob.data.materials.append(mat)
    img = None
    if not args.no_bake:
        cg.unwrap(ob)
        out_dir = TEX_DIR if not args.no_export else WORK
        img = cg.bake(ob, mat, os.path.join(out_dir, f"{name}.png"), size)
    cg.add_sway_uv(ob)
    ob.data.materials.clear()
    ob.data.materials.append(cg.preview_material(name, img))
    print(f"[glowkelp] {name}: {len(ob.data.vertices)} verts, {len(ob.data.polygons)} faces")
    return ob


def coded(name, b, col, colour, strength=0.0, alpha=1.0):
    """Mesh coloured in the shader: UV0 = (kind, along) codes, no texture."""
    ob = b.to_object(name, col)
    cg.card_uv(ob)
    cg.add_sway_uv(ob)
    mat = bpy.data.materials.new(name + "_Preview")
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = colour
    bsdf.inputs["Emission Color"].default_value = colour
    bsdf.inputs["Emission Strength"].default_value = strength
    bsdf.inputs["Alpha"].default_value = alpha
    if alpha < 1:
        bsdf.inputs["Transmission Weight"].default_value = 0.6
        bsdf.inputs["Roughness"].default_value = 0.1
    ob.data.materials.append(mat)
    print(f"[glowkelp] {name}: {len(ob.data.vertices)} verts, {len(ob.data.polygons)} faces")
    return ob


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--no-bake", action="store_true")
    ap.add_argument("--no-export", action="store_true")
    ap.add_argument("--preview", action="store_true")
    args = ap.parse_args(argv)
    os.makedirs(WORK, exist_ok=True)
    if not args.no_export:
        os.makedirs(MESH_DIR, exist_ok=True)
        os.makedirs(TEX_DIR, exist_ok=True)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 1
    scene.cycles.device = "CPU"

    col = bpy.data.collections.new("GlowKelp_Seeds")
    scene.collection.children.link(col)
    core_b, shell_b = cg.Builder(), cg.Builder()
    build_seeds(core_b, shell_b, random.Random(5))
    core = coded("GlowKelp_Seeds", core_b, col, (1.0, 0.7, 0.15, 1), strength=4.0)
    shell = coded("GlowKelp_SeedShells", shell_b, col, (1.0, 0.92, 0.7, 1), alpha=0.35)
    shell.parent = core
    if not args.no_export:
        export([core, shell], os.path.join(MESH_DIR, "GlowKelp_Seeds.fbx"))

    built = []
    for name, seed, H, n_strands, bunches in KELPS:
        col = bpy.data.collections.new(name)
        scene.collection.children.link(col)
        b = cg.Builder()
        sockets = build_kelp(b, H, n_strands, bunches, random.Random(seed))
        ob = baked(name, b, col, args)
        empties = []
        for i, (pos, w, phase) in enumerate(sockets):
            e = bpy.data.objects.new(f"Seed_{i}_w{w:.3f}_p{phase:.3f}", None)
            e.empty_display_size = 0.05
            col.objects.link(e)
            e.parent = ob
            e.matrix_world = Matrix.Translation(pos)
            empties.append(e)
        if not args.no_export:
            export([ob] + empties, os.path.join(MESH_DIR, f"{name}.fbx"))
        built.append((ob, empties))

        lname = name + "_LOD1"
        lcol = bpy.data.collections.new(lname)
        scene.collection.children.link(lcol)
        lb = cg.Builder()
        build_kelp(lb, H, n_strands, bunches, random.Random(seed), lod=1)
        lob = baked(lname, lb, lcol, args, size=256)
        if not args.no_export:
            export([lob], os.path.join(MESH_DIR, f"{lname}.fbx"))
        lcol.hide_render = True

    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(WORK, "glow_kelp.blend"))
    if args.preview:
        preview(built, core, shell)
    print("[glowkelp] done")


def preview(built, core, shell):
    """Kelps in a row with seed bunches on their sockets, plus a close-up of one bunch."""
    scene = bpy.context.scene
    x = 0.0
    for ob, empties in built:
        ob.location = (x, 0, 0)
        bpy.context.view_layer.update()
        for e in empties:
            for src in (core, shell):
                c = src.copy()
                c.parent = None
                scene.collection.objects.link(c)
                c.matrix_world = Matrix.Translation(e.matrix_world.translation) @ Matrix.Scale(2.2, 4)
        x += 2.6
    shell.parent = None
    for src in (core, shell):
        src.location = (x + 0.8, 0, 4.0)
        src.scale = (9, 9, 9)
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 1500, 1100
    world = bpy.data.worlds.new("W")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.05, 0.2, 0.22, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.0
    scene.world = world
    scene.view_settings.view_transform = "Standard"
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    scene.collection.objects.link(cam)
    cam.location = (x * 0.5 + 0.4, -19.0, 5.2)
    cam.rotation_euler = (math.radians(88), 0, 0)
    cam.data.lens = 35
    scene.camera = cam
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3.0
    sun.rotation_euler = (math.radians(40), math.radians(10), math.radians(30))
    scene.collection.objects.link(sun)
    scene.render.filepath = os.path.join(WORK, "glow_kelp_preview.png")
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    main()
