import bpy,os,numpy as np,struct,re
from collections import defaultdict
out='Assets/Vehicles/911'
os.makedirs(out,exist_ok=True)
parts=defaultdict(list)
dg=bpy.context.evaluated_depsgraph_get()
for o in bpy.context.scene.objects:
 if o.type not in ['MESH','CURVE','SURFACE','FONT'] or o.hide_render or max(o.dimensions)>5:continue
 name=o.name
 if 'Cover ' in name and o.active_material and 'Headlamp' in o.active_material.name:continue
 m=re.search(r'· (FL|FR|RL|RR)\b',name)
 group=0 if not m else 1+['FL','FR','RL','RR'].index(m[1])
 if group and 'caliper' in name.lower():group+=4
 ob=o.evaluated_get(dg)
 mesh=ob.to_mesh()
 if not mesh or not len(mesh.polygons):continue
 mesh.calc_loop_triangles()
 n=len(mesh.vertices);p=np.empty(n*3,'f');v=p.copy()
 mesh.vertices.foreach_get('co',p);mesh.vertices.foreach_get('normal',v)
 mat=np.array(ob.matrix_world)
 p=p.reshape(-1,3)@mat[:3,:3].T+mat[:3,3]
 if abs(p[:,0]).max()>1.6 or abs(p[:,1]).max()>4 or p[:,2].max()>1.65 or p[:,2].min()<-.1:ob.to_mesh_clear();continue
 v=v.reshape(-1,3)@np.linalg.pinv(mat[:3,:3])
 v/=np.maximum(np.linalg.norm(v,axis=1,keepdims=True),.00001)
 p=p[:,[0,2,1]]*[-1,1,1]-[0,0,1.225]
 v=v[:,[0,2,1]]*[-1,1,1]
 t=np.empty(len(mesh.loop_triangles)*3,'i');mesh.loop_triangles.foreach_get('vertices',t);t=t.reshape(-1,3)
 if np.linalg.det(mat)<0:t=t[:,::-1]
 mi=np.empty(len(t),'i');mesh.loop_triangles.foreach_get('material_index',mi)
 for slot in np.unique(mi):
  a=mesh.materials[slot] if slot<len(mesh.materials) else None
  if not a:continue
  mn=a.name
  if mn in ['Headlamp polycarbonate','Light trap','Tail softbox','Valance strip']:continue
  col=tuple(a.diffuse_color[:3]);rough=a.roughness;metal=a.metallic
  if 'Paint_' in mn:rough=.23;metal=.65
  if 'glazing' in mn.lower():col=(.02,.034,.046);rough=.16;metal=.36
  light=0
  if mn.startswith('DRL'):light=1
  if 'Rear' in name and ('Lightguide' in name or 'Deck LED' in name or 'Ruby' in mn):light=2
  if 'Corner beam' in name or 'Indicator light' in name:light=3 if ' L' in name or ' LH' in name else 4
  ids,idx=np.unique(t[mi==slot].ravel(),return_inverse=True)
  parts[group,light,col,rough,metal].append((np.column_stack((p[ids],v[ids])).astype('f'),idx.ravel()))
 ob.to_mesh_clear()
with open(out+'/coupe.mesh','wb') as f:
 f.write(struct.pack('<i',len(parts)))
 for (group,light,col,r,m),meshes in parts.items():
  vs=[];ts=[];base=0
  for v,t in meshes:vs.append(v);ts.append(t+base);base+=len(v)
  v=np.concatenate(vs);t=np.concatenate(ts).astype('I')
  f.write(struct.pack('<ii5fii',group,light,*col,r,m,len(v),len(t)));v.tofile(f);t.tofile(f)
  print(group,light,len(t)//3,v[:,:3].min(0),v[:,:3].max(0))
