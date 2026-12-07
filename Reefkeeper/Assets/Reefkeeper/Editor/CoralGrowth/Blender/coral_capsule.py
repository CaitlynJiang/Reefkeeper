"""Coral capsule (scooter basket -> grown coral): a sphere with a coral-red speckled lid, a pale
pink base, a wavy cream seam and a small scallop clasp on the front. 珊瑚胶囊球。

Run inside Blender (Text editor or blender-mcp), or headless:

    blender.exe -b --python coral_capsule.py

It rebuilds the model in the "CoralCapsule_Final" collection and writes
Resources/CoralCapsule/CapsuleMeshes.bytes, which ReefCoralCapsuleShell reads at runtime.
Each part is one single-colour mesh (outline shells are their own parts), already converted to
Unity axes: Unity (x, y, z) = Blender (x, z, y), so the clasp faces Unity -Z. That swap mirrors
the mesh, so each triangle's corner order is reversed to keep the outside facing out.

.bytes layout (little endian): int32 partCount, then per part: int32 nameLength, utf8 name,
int32 vertexCount, vertexCount * (3 float position, 3 float normal), int32 indexCount,
indexCount * uint16 triangle indices.
"""
import math
import os
import random
import struct

import bmesh
import bpy
from mathutils import Vector

R = 0.075
SEG, ROWS = 48, 12
WAVES, WAVE = 8, 0.0055
GAP = 0.0012
OUTLINE = 0.0016
# Where ReefCoralCapsuleShell puts the species sticker (Unity (0, .9, -.44)), in Blender axes.
STICKER = Vector((0, -0.44, 0.9)).normalized()

try:
    HERE = os.path.dirname(os.path.abspath(__file__))
except NameError:
    HERE = r"C:\Users\anlan\GitHub\MOLTEN_hackathon\Reefkeeper\Assets\Reefkeeper\Editor\CoralGrowth\Blender"
OUT = os.path.normpath(os.path.join(HERE, "..", "..", "..", "Resources", "CoralCapsule", "CapsuleMeshes.bytes"))


def seam_z(az):
    return WAVE * math.cos(az * WAVES + math.pi)


def collection():
    col = bpy.data.collections.get("CoralCapsule_Final") or bpy.data.collections.new("CoralCapsule_Final")
    if col.name not in bpy.context.scene.collection.children:
        bpy.context.scene.collection.children.link(col)
    for o in list(col.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    return col


def mesh_object(col, name, verts, faces, smooth=True):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    me.update()
    for p in me.polygons:
        p.use_smooth = smooth
    ob = bpy.data.objects.new(name, me)
    col.objects.link(ob)
    return ob


def half(col, name, top):
    verts, faces = [(0, 0, R if top else -R)], []
    for r in range(1, ROWS + 1):
        t = r / ROWS
        for c in range(SEG):
            az = c / SEG * 2 * math.pi - math.pi / 2          # c = 0 is the front (-Y)
            zs = seam_z(az) + (GAP if top else -GAP)
            th_s = math.acos(max(-1, min(1, zs / R)))
            th = t * th_s if top else math.pi - t * (math.pi - th_s)
            verts.append((R * math.sin(th) * math.cos(az), R * math.sin(th) * math.sin(az), R * math.cos(th)))
    for c in range(SEG):
        a, b = 1 + c, 1 + (c + 1) % SEG
        faces.append((0, a, b) if top else (0, b, a))
    for r in range(ROWS - 1):
        for c in range(SEG):
            a = 1 + r * SEG + c
            b = 1 + r * SEG + (c + 1) % SEG
            faces.append((a, a + SEG, b + SEG, b) if top else (a, b, b + SEG, a + SEG))
    ob = mesh_object(col, name, verts, faces)
    s = ob.modifiers.new("Shell", "SOLIDIFY")
    s.thickness, s.offset = 0.004, -1
    return ob


def outline_of(col, src, name, thickness=OUTLINE):
    """Inverted hull: a copy pushed outward with flipped normals (Unity draws it back-face culled)."""
    ob = src.copy()
    ob.data = src.data.copy()
    ob.name = name
    col.objects.link(ob)
    ob.modifiers.clear()
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bm.normal_update()
    for v in bm.verts:
        v.co += v.normal * thickness
    bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    bm.to_mesh(ob.data)
    bm.free()
    return ob


def lip(col):
    cu = bpy.data.curves.new("Base_Lip", "CURVE")
    cu.dimensions, cu.bevel_depth, cu.bevel_resolution = "3D", 0.0022, 2
    sp = cu.splines.new("POLY")
    n = 96
    sp.points.add(n - 1)
    for i in range(n):
        az = i / n * 2 * math.pi - math.pi / 2
        z = seam_z(az)
        rr = math.sqrt(max(0, R * R - z * z))
        sp.points[i].co = (rr * math.cos(az), rr * math.sin(az), z, 1)
    sp.use_cyclic_u = True
    ob = bpy.data.objects.new("Base_Lip", cu)
    col.objects.link(ob)
    return ob


def specks(col):
    random.seed(7)
    bm = bmesh.new()
    placed = 0
    while placed < 20:
        v = Vector((random.uniform(-1, 1), random.uniform(-1, 1), random.uniform(0.25, 1)))
        if not 0.2 < v.length <= 1:
            continue
        v.normalize()
        if v.y < -0.5 and v.z < 0.5:          # keep the clasp clear
            continue
        if v.dot(STICKER) > math.cos(math.radians(33)):   # and the species sticker
            continue
        r = random.uniform(0.0022, 0.0042)
        geom = bmesh.ops.create_uvsphere(bm, u_segments=8, v_segments=4, radius=r)
        q = Vector((0, 0, 1)).rotation_difference(v)
        for vert in geom["verts"]:
            vert.co.z *= 0.35
            vert.co = q @ vert.co + v * R
        placed += 1
    me = bpy.data.meshes.new("Lid_Specks")
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = True
    ob = bpy.data.objects.new("Lid_Specks", me)
    col.objects.link(ob)
    return ob


def fan(col, name, size, depth_off):
    span, ribs, na, nr = math.radians(150), 7, 56, 8
    verts, faces = [(0, 0, 0)], []
    for r in range(1, nr + 1):
        t = r / nr
        for a in range(na + 1):
            u = a / na
            ang = -span / 2 + span * u
            frac = u * ribs - math.floor(u * ribs)
            rib = (math.cos(frac * 2 * math.pi) + 1) / 2
            edge = 1 + 0.08 * (rib ** 0.7) * (t ** 1.5)
            x = math.sin(ang) * size * t * edge
            z = math.cos(ang) * size * t * edge
            y = -0.005 * (1 - t * t) - 0.0022 * rib * t + (x * x + z * z) / (2 * R) + depth_off
            verts.append((x, y, z))
    for a in range(na):
        faces.append((0, 2 + a, 1 + a))
    for r in range(nr - 1):
        for a in range(na):
            i0 = 1 + r * (na + 1) + a
            j0 = i0 + na + 1
            faces.append((i0, i0 + 1, j0 + 1, j0))
    ob = mesh_object(col, name, verts, faces)
    ob.location = (0, -R - 0.0045 + (-0.001 if depth_off else 0), -0.017 - (0.0012 if depth_off else 0))
    return ob


def build():
    col = collection()
    lid = half(col, "Lid_Red", True)
    base = half(col, "Base_Pink", False)
    outline_of(col, lid, "Lid_Outline")
    outline_of(col, base, "Base_Outline")
    specks(col)
    lip(col)
    shell = fan(col, "Clasp_Shell", 0.029, 0.0)
    s = shell.modifiers.new("Shell", "SOLIDIFY")
    s.thickness, s.offset = 0.0025, 1
    fan(col, "Clasp_Back", 0.0313, 0.0016)
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=6, radius=0.0055)
    me = bpy.data.meshes.new("Clasp_Knob")
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = True
    knob = bpy.data.objects.new("Clasp_Knob", me)
    col.objects.link(knob)
    knob.location, knob.scale = (0, -R - 0.0055, -0.0172), (1.5, 0.7, 0.85)
    outline_of(col, knob, "Clasp_KnobOutline", 0.0009)
    return col


def export(col, path):
    dg = bpy.context.evaluated_depsgraph_get()
    parts = []
    for ob in sorted(col.objects, key=lambda o: o.name):
        ev = ob.evaluated_get(dg)
        me = ev.to_mesh()
        me.calc_loop_triangles()
        mw = ob.matrix_world
        nm = mw.to_3x3().inverted().transposed()
        normals = me.corner_normals
        lookup, verts, idx = {}, [], []
        for tri in me.loop_triangles:
            for li in reversed(tri.loops):                # axis swap flips handedness, so flip winding
                p = mw @ me.vertices[me.loops[li].vertex_index].co
                n = (nm @ normals[li].vector).normalized()
                up = (p.x, p.z, p.y)                      # Blender -> Unity axes (also flips handedness)
                un = (n.x, n.z, n.y)
                key = tuple(round(c, 6) for c in up + un)
                if key not in lookup:
                    lookup[key] = len(verts)
                    verts.append(up + un)
                idx.append(lookup[key])
        ev.to_mesh_clear()
        if len(verts) > 65535:
            raise RuntimeError(f"{ob.name}: too many vertices for uint16 indices")
        parts.append((ob.name, verts, idx))
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(struct.pack("<i", len(parts)))
        for name, verts, idx in parts:
            nb = name.encode("utf-8")
            f.write(struct.pack("<i", len(nb)))
            f.write(nb)
            f.write(struct.pack("<i", len(verts)))
            for v in verts:
                f.write(struct.pack("<6f", *v))
            f.write(struct.pack("<i", len(idx)))
            f.write(struct.pack(f"<{len(idx)}H", *idx))
    for name, verts, idx in parts:
        print(f"[capsule] {name}: {len(verts)} verts, {len(idx) // 3} tris")
    print(f"[capsule] wrote {path}")


export(build(), OUT)
