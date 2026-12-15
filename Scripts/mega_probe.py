import glob,numpy as np
from pxr import Usd,UsdGeom
for p in sorted(glob.glob("Cache/Mega/*/*_A.usd")):
 s=Usd.Stage.Open(p)
 print('STAGE',p,flush=True)
 for x in s.Traverse():
  if x.IsA(UsdGeom.PointInstancer):
   i=UsdGeom.PointInstancer(x); print("PI",len(i.GetProtoIndicesAttr().Get()),len(i.GetPrototypesRel().GetTargets()),i.GetPrototypesRel().GetTargets()[0],np.asarray(i.GetPositionsAttr().Get()).min(0),np.asarray(i.GetPositionsAttr().Get()).max(0))
 mm=[x for x in s.Traverse() if x.IsA(UsdGeom.Mesh)]
 for x in [mm[0],mm[-1]]:
  m=UsdGeom.Mesh(x);v=np.asarray(m.GetPointsAttr().Get());print(len(mm),str(x.GetPath())[-90:],v.min(0),v.max(0),np.unique(m.GetFaceVertexCountsAttr().Get()),[a.GetName() for a in x.GetChildren()],flush=True)
