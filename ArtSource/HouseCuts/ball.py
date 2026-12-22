"""Create a size-five ball with curved leather panels and shallow stitched grooves."""
import bpy as b
from mathutils import Vector
from pathlib import Path
from math import atan2
b.ops.wm.read_factory_settings(use_empty=True)
b.ops.mesh.primitive_ico_sphere_add(subdivisions=1)
ico=b.context.object
points=[v.co.copy() for v in ico.data.vertices]
polys=[]
for i,p in enumerate(points):
    u=p.orthogonal().normalized()
    v=p.cross(u)
    rim=[(2*p+t).normalized() for t in points if .4 < p.dot(t)<.5]
    polys.append(sorted(rim,key=lambda x:atan2(v.dot(x),u.dot(x))))
for f in ico.data.polygons:
    a,c,d=[points[i] for i in f.vertices]
    polys.append([p.normalized() for p in [2*a+c,a+2*c,2*c+d,c+2*d,2*d+a,d+2*a]])
b.data.objects.remove(ico,do_unlink=True)
vs=[];fs=[];ids=[]
for j,rim in enumerate(polys):
    center=sum(rim,Vector()).normalized()
    edge=[]
    for k,p in enumerate(rim):
        q=rim[(k+1)%len(rim)]
        edge.extend([p,p.lerp(q,.5).normalized()])
    n=len(edge)
    s=len(vs)
    vs.append(center*.11)
    for ring,(fraction,radius) in enumerate([(.48,.11),(.92,.11),(.98,.1096),(1,.1087)]):
        i=len(vs)
        for k,p in enumerate(edge):
            vs.append(center.lerp(p,fraction).normalized()*radius)
            a=i+k
            z=i+(k+1)%n
            fs.append((s,a,z) if ring==0 else (a-n,a,z,z-n))
            ids.append(2 if ring==3 else int(j<12))
mesh=b.data.meshes.new('Football')
mesh.from_pydata(vs,[],fs)
mesh.update()
for label in ['Cream','Plum','Seam']:
    mesh.materials.append(b.data.materials.new(label))
for face,index in zip(mesh.polygons,ids):
    face.material_index=index
    face.use_smooth=True
ball=b.data.objects.new('Football',mesh)
b.context.scene.collection.objects.link(ball)
mesh.calc_loop_triangles()
print(ball.dimensions,len(mesh.loop_triangles))
b.ops.export_scene.fbx(filepath=str(Path(__file__).resolve().parents[2]/'Assets/HouseCuts/Football.fbx'),
                      bake_anim=False,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y')
# First-person insert. Keep the Kid UVs and leg weights and animate from the bind pose.
import bmesh, wave, struct, random
from mathutils import Matrix
from math import radians, exp, sin, pi

game=Path(__file__).resolve().parents[2]
out=game/'Assets/HouseCuts'
b.ops.wm.open_mainfile(filepath=str(game.parent/'Kid/Kid.blend'))
rig=b.data.objects['KidRig']
kid=b.data.objects['Kid']
rig.animation_data_clear()
for bone in rig.pose.bones:
    bone.matrix_basis=Matrix.Identity(4)
mesh=bmesh.new()
mesh.from_mesh(kid.data)
bmesh.ops.delete(mesh,geom=[v for v in mesh.verts if v.co.z>.495],context='VERTS')
mesh.to_mesh(kid.data)
mesh.free()
kid.data.calc_loop_triangles()
print('Lower body',len(kid.data.loop_triangles),flush=True)
scene=b.context.scene
scene.frame_start=0
scene.frame_end=42
scene.render.fps=30
for side,keys in [
    ('.R',[(0,9,8),(3,19,10),(9,4,6),(19,0,0),(24,7,29),(27,10,25),(30,18,8),(33,44,10),(42,0,0)]),
    ('.L',[(0,0,0),(11,8,16),(15,19,10),(20,3,6),(25,0,0),(42,0,0)])]:
    for f,hip,knee in keys:
        for part,angle in [('UpperLeg',-hip),('LowerLeg',knee),('Foot',hip-knee-min(hip*.27,8))]:
            bone=rig.pose.bones[part+side]
            axes=bone.bone.matrix_local.to_3x3()
            bone.rotation_mode='QUATERNION'
            bone.rotation_quaternion=(axes.transposed()@Matrix.Rotation(radians(angle),3,'X')@axes).to_quaternion()
            bone.keyframe_insert('rotation_quaternion',frame=f)
b.ops.object.select_all(action='DESELECT')
for o in (kid,rig):o.hide_set(False);o.select_set(True)
b.context.view_layer.objects.active=rig
b.ops.export_scene.fbx(filepath=str(out/'Kick.fbx'),use_selection=True,use_mesh_modifiers=False,
    add_leaf_bones=False,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',
    bake_anim=True,bake_anim_use_nla_strips=False,bake_anim_use_all_actions=False,bake_anim_simplify_factor=0,path_mode='RELATIVE')

# Short air resonance, leather slap and a softer second mode.
rng=random.Random(7)
with wave.open(str(out/'BallTap.wav'),'wb') as wav:
    wav.setparams((1,2,44100,0,'NONE',''))
    samples=[]
    for i in range(11025):
        t=i/44100
        x=.54*sin(2*pi*(105*t-.43*exp(-42*t)))*exp(-29*t)
        x+=.21*sin(2*pi*211*t)*exp(-36*t)+rng.uniform(-.27,.27)*exp(-112*t)
        samples.append(int(x*32767*min(1,i/18)))
    wav.writeframes(struct.pack('<%dh'%len(samples),*samples))
