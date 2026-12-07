"""Blender source for the desk's two-page PVC slate. Coordinates below use Unity axes."""
import bpy
import json
import math
from pathlib import Path
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'ArtSource/DeskSlate'
OUT.mkdir(parents=True, exist_ok=True)
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)

def xyz(p):
    return (p[0], -p[2], p[1])

palette = {'PVC': (.83, .86, .79, 1), 'Mint': (.24, .55, .42, 1),
           'Strap': (.055, .085, .075, 1), 'Metal': (.32, .37, .35, 1)}
materials = {}
for name, colour in palette.items():
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = colour
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes['Principled BSDF']
    bsdf.inputs['Base Color'].default_value = colour
    bsdf.inputs['Roughness'].default_value = .55
    materials[name] = mat

parts = []
def finish(obj, name, material, group):
    obj.name = name
    obj.data.materials.append(materials[material])
    parts.append((obj, material, group))
    return obj

def box(name, pos, size, material, group='Fixed', bevel=.003):
    bpy.ops.mesh.primitive_cube_add(size=1, location=xyz(pos))
    obj = bpy.context.object
    obj.dimensions = (size[0], size[2], size[1])
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if bevel:
        mod = obj.modifiers.new('Soft plastic edges', 'BEVEL')
        mod.width = bevel
        mod.segments = 3
        bpy.ops.object.modifier_apply(modifier=mod.name)
    return finish(obj, name, material, group)

def page(name, centre, group):
    # Rounded outline extruded with a small separate bevel at its front and back edges.
    points = []
    w, h, r = .32, .44, .019
    for cx, cy, start in [(w/2-r,h/2-r,0),(-w/2+r,h/2-r,90),
                          (-w/2+r,-h/2+r,180),(w/2-r,-h/2+r,270)]:
        for i in range(7):
            a = math.radians(start + i*15)
            points.append((cx+r*math.cos(a),cy+r*math.sin(a)))
    verts = [xyz((x+centre[0],y+centre[1],z+centre[2]))
             for z in [-.003,.003] for x,y in points]
    n = len(points)
    faces = [tuple(range(n-1,-1,-1)),tuple(range(n,2*n))]
    faces += [(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts,[],faces)
    mesh.update()
    obj = bpy.data.objects.new(name,mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    mod = obj.modifiers.new('PVC edge bevel','BEVEL')
    mod.width=.0012
    mod.segments=2
    bpy.ops.object.modifier_apply(modifier=mod.name)
    return finish(obj,name,'PVC',group)

def tube(name, points, radius, material, group='Fixed', closed=False):
    curve = bpy.data.curves.new(name,'CURVE')
    curve.dimensions='3D'
    curve.bevel_depth=radius
    curve.bevel_resolution=1
    spline=curve.splines.new('POLY')
    spline.points.add(len(points)-1)
    for point,p in zip(spline.points,points):
        point.co=(*xyz(p),1)
    spline.use_cyclic_u=closed
    obj=bpy.data.objects.new(name,curve)
    bpy.context.collection.objects.link(obj)
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active=obj
    bpy.ops.object.convert(target='MESH')
    return finish(obj,name,material,group)

page('Left fixed PVC page',(-.17,0,0),'Fixed')
page('Right turning PVC page',(.17,0,.004),'Leaf')
for y in [-.155,0,.155]:
    tube('Binding ring '+str(y),[(.025*math.cos(a),y,-.006+.025*math.sin(a))
         for a in [i*math.tau/32 for i in range(32)]],.0035,'Mint',closed=True)
# Attachment below the fixed page. Carabiner overlaps the desk ring geometrically.
box('Short webbing',(-.105,-.235,.012),(.032,.058,.004),'Strap')
tube('Bottom snap hook',[(-.105+.016*math.cos(a),-.280+.029*math.sin(a),.012)
     for a in [math.radians(35+i*290/30) for i in range(31)]],.0035,'Metal')
tube('Snap gate',[(-.092,-.297,.012),(-.092,-.263,.012)],.0024,'Metal')
tube('Desk attachment ring',[(-.105+.021*math.cos(a),-.310,.012+.021*math.sin(a))
     for a in [i*math.tau/32 for i in range(32)]],.0035,'Metal')
box('Desk ring mounting tab',(-.105,-.315,.012),(.06,.008,.045),'Mint')

# Export Blender-authored meshes in Unity coordinates. Preserve editable part names and pivots.
data = {'parts': []}
for obj, mat, group in parts:
    mesh=obj.data
    mesh.calc_loop_triangles()
    vertices=[]
    for vert in mesh.vertices:
        v=obj.matrix_world @ vert.co
        vertices.append({'x':v.x,'y':v.z,'z':-v.y})
    triangles=[]
    for triangle in mesh.loop_triangles:
        triangles.extend(reversed(triangle.vertices[:]))
    data['parts'].append({'name':obj.name,'material':mat,'group':group,
                          'vertices':vertices,'triangles':triangles})
(OUT/'DeskSlate.meshes.json').write_text(json.dumps(data),encoding='utf8')

scene=bpy.context.scene
scene.render.engine='CYCLES'
scene.cycles.samples=32
scene.world.color=(.3,.3,.3)
for name,loc,power,size in [('Key',(-1,-2,2),180,2),('Fill',(1,-1,.5),70,1.5)]:
    bpy.ops.object.light_add(type='AREA',location=loc)
    light=bpy.context.object
    light.name=name
    light.data.energy=power
    light.data.shape='DISK'
    light.data.size=size
    light.rotation_euler=(-light.location).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add(location=(.7,-1.65,.7))
camera=bpy.context.object
camera.rotation_euler=(Vector((0,0,-.04))-camera.location).to_track_quat('-Z','Y').to_euler()
camera.data.type='ORTHO'
camera.data.ortho_scale=.95
scene.camera=camera
scene.render.resolution_x=1200
scene.render.resolution_y=1000
scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG'
scene.render.film_transparent=False
scene.view_settings.view_transform='AgX'
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'DeskSlate.blend'))
preview=ROOT/'artifacts/desk-slate'
preview.mkdir(parents=True,exist_ok=True)
scene.render.filepath=str(preview/'blender-model.png')
bpy.ops.render.render(write_still=True)
print('Slate mesh triangles',sum(len(p['triangles'])//3 for p in data['parts']))
