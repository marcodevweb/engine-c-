"""Bake USD point instancers and mesh subsets to indexed Y-up meshes for DX12."""
from pxr import Usd,UsdGeom
import glob,os,struct,numpy as np,time,sys
out="Assets/MegaPlants"
os.makedirs(out,exist_ok=True)
def mesh(x):
 m=UsdGeom.Mesh(x)
 v=np.array(m.GetPointsAttr().Get(),np.float32)
 n=np.asarray(m.GetFaceVertexCountsAttr().Get())
 ix=np.asarray(m.GetFaceVertexIndicesAttr().Get())
 start=n.cumsum()-n
 leaf=np.zeros(len(n),bool)
 for c in x.GetChildren():
  if "twosided" in c.GetName().lower():leaf[np.asarray(c.GetAttribute('indices').Get(),int)]=True
 tri=[]; mask=[]
 for j in range(2,n.max()):
  f=start[n>j]
  tri.append(np.stack([ix[f],ix[f+j-1],ix[f+j]],1))
  mask.append(leaf[n>j])
 return v,np.concatenate(tri),np.concatenate(mask)
def simplify(v,f,target):
 if len(f)==0:return None
 base=v.min(0)
 step=max(.0001,np.ptp(v,0).max()/np.sqrt(target)*.45)
 if len(f)<=target:return v,f
 for _ in range(6):
  a=((v-base)/step).astype(np.int64)
  ids,index=np.unique(a[:,0]+a[:,1]*65536+a[:,2]*4294967296,return_inverse=True)
  index=index.ravel()
  t=index[f];i,j,k=t.T
  t=t[(i!=j)&(j!=k)&(i!=k)]
  if len(t)<target*1.3 and len(t)>target*.6:break
  step*=np.clip((len(t)/target)**.5,.42,6)
 if len(t)<3:return None
 w=np.array([np.bincount(index,c) for c in v.T]).T/np.bincount(index)[:,None]
 return w.astype('f'),t
def geometry(x):
 v,f,mask=mesh(x)
 for leaf in [False,True]:
  a=f[mask==leaf]
  if len(a):
   ids,b=np.unique(a.ravel(),return_inverse=True)
   yield v[ids],b.reshape(-1,3),leaf
def bake(p,k):
 s=Usd.Stage.Open(p)
 tc=Usd.TimeCode.Default()
 pi=next(UsdGeom.PointInstancer(x) for x in s.Traverse() if x.IsA(UsdGeom.PointInstancer))
 tree=list(s.Traverse())
 parts=[]
 def walk(pi,parents):
  transforms=np.array(pi.ComputeInstanceTransformsAtTime(tc,tc),dtype='f')
  indices=np.array(pi.GetProtoIndicesAttr().Get())
  for j,path in enumerate(pi.GetPrototypesRel().GetTargets()):
   matrices=transforms[indices==j]
   if not len(matrices):continue
   matrices=(matrices[:,None]@parents).reshape(-1,4,4)
   for x in Usd.PrimRange(s.GetPrimAtPath(path)):
    if str(x.GetPath())[len(str(path)):].find('/Prototypes/')>=0:continue
    if x.IsA(UsdGeom.PointInstancer):walk(UsdGeom.PointInstancer(x),matrices)
    if x.IsA(UsdGeom.Mesh):
     for v,f,leaf in geometry(x):parts.append((v,f,leaf,matrices))
 walk(pi,np.eye(4,dtype='f')[None])
 trunk=[a for x in tree if x.IsA(UsdGeom.Mesh) and '/Prototypes/' not in str(x.GetPath()) for a in geometry(x)]
 h=max(float(v[:,1].max()) for v,f,l in trunk)
 print('model',k,p,h,len(parts),sum(len(m) for v,f,l,m in parts if l),flush=True)
 rng=np.random.default_rng(803+k)
 for lod,budget in enumerate([175000,24000,2600]):
  verts=[];faces=[];offset=0
  def add(v,f,leaf,m):
   nonlocal offset
   pos=(v@m[:,:3,:3]+m[:,None,3,:3]).reshape(-1,3)
   ids=(f[None]+np.arange(len(m))[:,None,None]*len(v)).reshape(-1,3)
   n=np.zeros_like(pos)
   a,b,c=pos[ids].transpose(1,0,2)
   norms=np.cross(b-a,c-a)
   for col in ids.T:np.add.at(n,col,norms)
   n/=np.maximum(1e-12,np.linalg.norm(n,axis=1,keepdims=True))
   if leaf:
    n[n[:,1]<0]*=-1
    n[:,1]+=.38
    n/=np.maximum(.001,np.linalg.norm(n,axis=1,keepdims=True))
   tint=np.repeat(rng.uniform(.64,1.18,len(m)),len(v))
   verts.append(np.column_stack((pos,n,tint,np.full(len(pos),2 if leaf else -2))).astype('f'))
   faces.append(ids+offset)
   if leaf:faces.append(ids[:,::-1]+offset)
   offset+=len(pos)
  for v,f,l in trunk:
   r=simplify(v,f,int(budget*.29))
   if r:add(*r,l,np.eye(4,dtype='f')[None])
  for v,f,l,m in parts:
   count=sum(len(q) for _,_,leaf,q in parts if leaf==l)
   target=budget*(.57 if l else .14)/count
   minimum=24 if l else 12
   if target<minimum:
    take=max(1,round(len(m)*target/minimum))
    m=m[rng.choice(len(m),take,False)]
    factor=min(3.8,(minimum/target)**.31)
    if l:v=v*factor
   r=simplify(v,f,max(int(target),minimum))
   if r:add(*r,l,m)
  v=np.concatenate(verts);f=np.concatenate(faces).astype('I')
  with open(f"{out}/{k}-{lod}.bin","wb") as b:
   b.write(struct.pack('<iif',len(v),f.size,h));v.tofile(b);f.tofile(b)
  print('lod',lod,len(v),len(f),sum(v[:,7]>0),flush=True)
for i,p in enumerate(sorted(glob.glob("Cache/Mega/*/*_[ABCD].usd"))):
 if not os.path.exists(f"{out}/{i}-2.bin"):bake(p,i)
