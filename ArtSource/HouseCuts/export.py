"""Blender 5.2 background export from the three original .blend files in the jam workspace."""
import bpy as b
from mathutils import Matrix, Vector
from pathlib import Path
import json, math, shutil

game = Path(__file__).resolve().parents[2]
out = game/'Assets/HouseCuts'
out.mkdir(exist_ok=True)
basis = Matrix(((-1,0,0),(0,0,1),(0,-1,0)))

def vec(v):
    return dict(zip('xyzw', (round(x,6) for x in v)))

def pose(matrix):
    p,q,s = matrix.decompose()
    r = (basis @ q.to_matrix() @ basis.transposed()).to_quaternion()
    return dict(p=vec(basis @ p),q=vec((r.x,r.y,r.z,r.w)),s=vec((s.x,s.z,s.y)))

def export(name, rig=False):
    b.ops.export_scene.fbx(filepath=str(out/(name+'.fbx')), use_selection=True,
        use_mesh_modifiers=False, add_leaf_bones=False, apply_scale_options='FBX_SCALE_UNITS',
        axis_forward='-Z',axis_up='Y',bake_anim=rig,bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=False,bake_anim_simplify_factor=0,path_mode='RELATIVE')

def actor(s, name, cut):
    s.frame_set(0)
    b.ops.object.select_all(action='DESELECT')
    obj,rig = s.objects[name],s.objects[name+'Rig']
    for o in (rig,obj):
        o.hide_set(False)
        o.select_set(True)
    b.context.view_layer.objects.active=rig
    texture=next(n.image for n in obj.active_material.node_tree.nodes if n.type=='TEX_IMAGE')
    texture.filepath_raw=str(out/(name+cut+'.png'))
    texture.file_format='PNG'
    texture.save()
    export(name+cut,True)

def color(m):
    node=next((n for n in m.node_tree.nodes if n.type=='BSDF_PRINCIPLED'),None)
    if not node:
        node=next(n for n in m.node_tree.nodes if n.type=='EMISSION')
    return tuple(node.inputs[0].default_value[:3])+(1.,)

def driver(obj):
    # Visibility is keyed per mesh. Rigid props follow their animated parent.
    while obj:
        if obj.name.startswith(('Cheek |','Seal','Twinkle','Lift door','Backlit motes',
                                'Mom | Pizza','Kid | Pizza','CoffeeTable','Teacup')):
            if obj.name!='Seal body': return obj
        obj=obj.parent

def scenery(s,cut):
    objects=[o for o in s.objects if o.type in ('MESH','CURVE','FONT') and
             o.name not in ('Mom','Kid','Smirk') and not o.name.startswith('Steam |')]
    visible={o:[] for o in objects}
    drivers={driver(o) for o in objects}-{None}
    motion={o:[] for o in drivers}
    camera=[]
    for i in range(s.frame_end+1):
        s.frame_set(i)
        for obj in objects:
            if not obj.hide_render: visible[obj].append(i)
        for obj in drivers: motion[obj].append(pose(obj.matrix_world))
        cam=s.camera
        mat=cam.matrix_world
        forward=basis @ (mat.to_3x3() @ Vector((0,0,-1)))
        up=basis @ (mat.to_3x3() @ Vector((0,1,0)))
        e=s.view_settings.exposure
        camera.append(dict(p=vec(basis @ mat.translation),forward=vec(forward),up=vec(up),
            fov=round(math.degrees(2*math.atan(18*9/16/cam.data.lens)),5),
            fade=round(max(0,1-2**(e/2.2)),4),flash=round(max(0,e/3.8),4)))
    groups={}
    for o,frames in visible.items():
        if not frames: continue
        d=driver(o)
        assert len(frames)==frames[-1]-frames[0]+1, o.name
        split={'Mom | Pizza':185,'Kid | Pizza':217}.get(d.name if d else '')
        spans=[(frames[0],frames[-1])] if not split else [(frames[0],split-1),(split,frames[-1])]
        glow=o.active_material and o.active_material.name.startswith(('Cab |','Display |','Dust |','Glimmer'))
        for start,end in spans: groups.setdefault((d,start,end,bool(glow)),[]).append(o)
    palette=[]
    tracks=[]
    meshes=[]
    for (d,start,end,glow),parts in groups.items():
        s.frame_set((start+end)//2)
        dg=b.context.evaluated_depsgraph_get()
        inv=d.matrix_world.inverted_safe() if d else Matrix.Identity(4)
        vertices=[]; faces=[]; uv=[]; normals=[]
        for obj in parts:
            o=obj.evaluated_get(dg)
            m=o.to_mesh()
            mat=inv @ o.matrix_world
            norm=mat.to_3x3().inverted_safe().transposed()
            offset=len(vertices)
            vertices.extend(mat @ v.co for v in m.vertices)
            for poly in m.polygons:
                c=color(m.materials[poly.material_index])
                if c not in palette: palette.append(c)
                u=(palette.index(c)+.5)/128
                faces.append([offset+j for j in poly.vertices])
                normals.extend((norm @ m.corner_normals[j].vector).normalized() for j in poly.loop_indices)
                uv.extend([(u,.5)]*len(poly.vertices))
            o.to_mesh_clear()
        label='Set%03d'%len(tracks)
        mesh=b.data.meshes.new(label)
        mesh.from_pydata(vertices,[],faces)
        mesh.update()
        mesh.normals_split_custom_set(normals)
        layer=mesh.uv_layers.new()
        for item,coord in zip(layer.data,uv): item.uv=coord
        part=b.data.objects.new(label,mesh)
        s.collection.objects.link(part)
        meshes.append(part)
        tracks.append(dict(name=label,start=start,end=end,glow=glow,keys=motion[d][start:end+1] if d else []))
    assert len(palette)<=128
    image=b.data.images.new(cut+'Set',width=128,height=1,float_buffer=True)
    image.pixels=[v for rgba in palette+[(1,1,1,1)]*(128-len(palette)) for v in rgba]
    image.filepath_raw=str(out/(cut+'Set.png'))
    image.file_format='PNG'
    image.save()
    b.ops.object.select_all(action='DESELECT')
    for o in meshes: o.select_set(True)
    b.context.view_layer.objects.active=meshes[0]
    export(cut+'Set')
    (out/(cut+'.json')).write_text(json.dumps(dict(fps=s.render.fps,camera=camera,tracks=tracks),separators=(',',':')))
    print(cut,len(tracks),len(palette),flush=True)

for path,cut,names,audio in [('MomArrival/MomArrival','Arrival',['Mom'],'Arrival.wav'),
                             ('HappyCut/Happy','Happy',['Mom','Kid'],'Happy.wav'),
                             ('FailCut/Failure','Failure',[],'Unity/Failure.wav')]:
    source=game.parent/(path+'.blend')
    b.ops.wm.open_mainfile(filepath=str(source))
    s=b.context.scene
    for name in names: actor(s,name,cut)
    if cut=='Failure':
        for name,tex in [('Mom','Mom_Satin'),('Kid','Kid_After'),('Smirk','Smirk_Coat')]:
            shutil.copy(source.parent/'Unity'/(name+'_Failure.fbx'),out/(name+cut+'.fbx'))
            shutil.copy(source.parent/'Unity'/(tex+'.png'),out/(name+cut+'.png'))
    shutil.copy(source.parent/audio,out/(cut+'.wav'))
    scenery(s,cut)
