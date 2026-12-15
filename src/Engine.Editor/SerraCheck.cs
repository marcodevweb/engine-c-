using Engine.Graphics;
using Engine.Graphics.D3D12;
using Engine.Mathematics;
using Engine.Terrain;
using Engine.Editor.Bridge;
using System.Numerics;
using Engine.Assets;
namespace Engine.Editor;
static class SerraCheck{
 public static int Run(){
    string dir=Path.GetFullPath(Environment.GetEnvironmentVariable("SERRA_RUN")??"Screenshots/SerraLOD");Directory.CreateDirectory(dir);
    try{
        var root=Path.GetFullPath("Projects/SerraDoVale");
        var store=new AssetStoreService(Environment.CurrentDirectory);
        foreach(var e in store.GetCatalog(root,false).Where(e=>e.Id.StartsWith("material.luz")||e.Id.StartsWith("material.serra")||e.Id=="material.pack9_granite002a").ToArray()){
            if(!e.IsInstalledInActiveProject){
                var result=store.InstallToProjectAsync(e.Id,root,e.Id.StartsWith("material.luz")||e.Id.EndsWith("granite002a")?"2K":"1K",_=>{},CancellationToken.None).GetAwaiter().GetResult();
                if(!result.Completed)throw new Exception(result.Error);
            }
            File.AppendAllText(dir+"/log.txt",e.Name+" OK\n");
        }
        var s=Engine.Serialization.SceneSerializer.LoadSceneWithRecovery(root+"/Scenes/Main.scene.json").Scene;
        var weight=Path.Combine(root,"WeightMaps","serra-vale.weights");
        var mask=TerrainPaintMask.LoadBinary(weight);
        var stack=TerrainPaintMask.LoadStackSidecar(weight);
        if(stack!=null)mask.ApplyLayerStackMetadata(stack);
        var grass=mask.Layers[1];
        if(Environment.GetEnvironmentVariable("SERRA_GRASS")=="1" && grass.AssetId=="material.serra6"){
            var install=store.InstallToProjectAsync("material.pack9_grass004",root,"4K",_=>{},CancellationToken.None).GetAwaiter().GetResult();
            if(!install.Completed||install.InstalledDirectory==null)throw new Exception(install.Error);
            grass.AssetId="material.pack9_grass004";grass.Name="Grama Verde densa";grass.CategoryKey="grass";
            grass.ResolutionLabel="4K";grass.PhysicalScaleMeters=1.4f;grass.MaterialPath=install.InstalledDirectory;
            mask.SaveBinary(weight);
            TerrainPaintMask.SaveStackSidecar(weight,mask.ExportLayerStack(stack?.BlendSettings));
        }
        var soil=grass.MaterialPath!;
        var road=new Serra(root);
        using var gpu=new D3D12Renderer();
        gpu.InitializeForComposition(1920,1080);
        var t=new TerrainData("serra-vale",TerrainHeightmap.LoadBinary(root+"/Heightmaps/vale.heightmap"),64);
        var cache=new HashSet<string>();
        gpu.UpdateRenderSettings(new RenderSettings{ShowGrid=false,ShowEditorOverlays=false,VSync=false,Sun=s.Environment.Sun,PostProcessing=s.Environment.PostProcessing});
        var sample=new Grove();
        foreach(int k in new[]{16,20,28})sample.Items.Add(new(k,k==16?-11:k==20?0:11,0,1,.4f,false,"trees"));
        var flat=new TerrainData("trees",new TerrainHeightmap(65,600,600),64);
        foreach(int distance in new[]{10,40,90,210}){
            var eye=new Vector3(0,9,distance);
            var view=CoordinateSystem.CreateLookAtRH(eye,new(0,9,0),Vector3.UnitY);
            var proj=Matrix4x4.CreateOrthographic(42.67f,24,.1f,900);
            var plants=Forest.Draw(sample,flat,eye,gpu,cache,view*proj).ToList();
            gpu.SetSceneRenderables(plants);gpu.SetCamera(view,proj,eye);
            for(int j=0;j<4;j++)gpu.RenderFrame();
            gpu.RequestNativeCapture(dir+"/trees"+distance+".png",1920,1080,(ok,msg)=>File.AppendAllText(dir+"/log.txt",distance+" "+string.Join(",",plants.Select(p=>p.MeshId))+" "+ok+"\n"));
            gpu.RenderFrame();gpu.WaitForGpu();
        }
        var tex=PbrMaterialProcessing.ResolveObjectTextureSet(soil,grass.AssetId)!;
        string Derived(string name)=>Path.Combine(soil,"Textures","Derived",name+".png");
        gpu.UploadTerrainLayerPbrTextures(tex.BaseColorPath,tex.NormalPath,tex.RoughnessPath,tex.AoPath,tex.HeightPath,null,null,null,null,Derived("MesoModulation"),Derived("RegionalModulation"),Derived("MacroModulation"),Derived("MesoNormal"));
        gpu.UploadTerrainWeightMap(mask.BuildGpuRgbaWeightTexture(512),512);
        foreach(int start in new[]{680,430,124,-400,901,902,903,904,905}){
        var clock=new System.Diagnostics.Stopwatch();
        for(int frame=-12;frame<60;frame++){
            float z=start-Math.Max(frame,0)*.5f;
            if(frame==0){gpu.WaitForGpu();clock.Start();}
            var eye=new Vector3(Serra.Axis(z)+4,2.3f,z);
            var view=CoordinateSystem.CreateLookAtRH(eye,new(Serra.Axis(z-38)+4,1.85f,z-38),Vector3.UnitY);
            if(start>=901){
                eye=start==901?new(313,-23,93-frame*.5f):start==902?new(85,67,155-frame*.5f):new(5,2.1f,65-frame*.5f);
                view=CoordinateSystem.CreateLookAtRH(eye,start==903?new(0,9,-65):new(0,1,-127),Vector3.UnitY);
            }
            if(start==904||start==905){
                float x=start==904?-46:111,sz=start==904?652:43;
                eye=new(x,start==904?t.Heightmap.SampleHeight(x,sz)+1.25f:-29.3f,sz-frame*.02f);
                view=CoordinateSystem.CreateLookAtRH(eye,eye+(start==904?new Vector3(-2,-1.1f,-2):new Vector3(-9,-1,-4)),Vector3.UnitY);
            }
            var proj=CoordinateSystem.CreatePerspectiveFieldOfViewRH(1.03f,16f/9,.1f,3000);
            foreach(var m in t.CollectChunkUpdates(eye,forceAll:start==680&&frame==-12))gpu.UploadOrUpdateMesh(m.Id,m);
            var rs=new RenderSettings{HasPaintedPbrLayer=true,Layer1MaterialCategory=grass.CategoryKey=="grass"?1:0,TerrainWorldRectXZ=new(-1024,-1024,1024,1024),Layer1PhysicalSizeMeters=grass.PhysicalScaleMeters,ShowGrid=false,ShowEditorOverlays=false,VSync=false,Sun=s.Environment.Sun,Atmosphere=s.Environment.Atmosphere,VolumetricClouds=s.Environment.VolumetricClouds,PostProcessing=s.Environment.PostProcessing};
            var list=t.EnumerateChunks().Select(c=>new SceneRenderable{EntityId=t.EntityId,MeshId=c.MeshId,Material=new(){IsTerrainChunk=true,IsCheckerboard=false,BaseColor=new(.08f,.14f,.026f)}}).ToList();
            list.AddRange(Forest.Draw(s.Grove,t,eye,gpu,cache,view*proj));
            road.Draw(gpu,list,cache);
            gpu.UpdateRenderSettings(rs);gpu.SetSceneRenderables(list);gpu.SetCamera(view,proj,eye);
            var metrics=gpu.RenderFrame();
            if(frame!=59)continue;
            gpu.WaitForGpu();clock.Stop();
            File.AppendAllText(dir+"/log.txt",string.Join(" ",metrics.PassTimings.Select(p=>$"{p.Name} {p.GpuMs:F1}"))+"\n");
            File.AppendAllText(dir+"/log.txt",$"{start} {60000/clock.Elapsed.TotalMilliseconds:F2} fps {clock.Elapsed.TotalMilliseconds/60:F2} ms {list.Sum(x=>x.Plants?.Length??0)/2} plants\n");
            gpu.RequestNativeCapture(dir+"/"+start+".png",1920,1080,(ok,msg)=>File.AppendAllText(dir+"/log.txt",ok+" "+msg+"\n"));
            gpu.RenderFrame();gpu.WaitForGpu();
        }
        }
        if(!File.Exists(dir+"/Hercilio.zip"))road.ExportBridge(dir+"/Hercilio.zip");
        if(store.GetCatalog(root).Any(a=>a.Id=="model.hercilio")){
            var target=Path.GetFullPath(dir+"/InstallTest");Directory.CreateDirectory(target);
            var result=store.InstallToProjectAsync("model.hercilio",target,"2K",_=>{},CancellationToken.None).GetAwaiter().GetResult();
            if(!result.Completed || !File.Exists(target+"/Assets/Models/Hercilio/Hercilio.obj"))throw new InvalidDataException();
            File.AppendAllText(dir+"/log.txt","OBJ OK\n");
        }
        return 0;
    }catch(Exception e){File.AppendAllText(dir+"/log.txt",e.ToString());return 1;}
 }
}
