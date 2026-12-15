using Engine.Graphics;
using Engine.Graphics.D3D12;
using Engine.Editor.Bridge;
using Engine.Mathematics;
using Engine.Terrain;
using System.Numerics;
namespace Engine.Editor;
internal static class FloraCheck {
 public static int Run(){
    var dir=Path.GetFullPath("Screenshots/MegaPlants");Directory.CreateDirectory(dir);
    void Log(string s)=>File.AppendAllText(Path.Combine(dir,"run.txt"),s+Environment.NewLine);
    try{
        Log("start");
        using var gpu=new D3D12Renderer();
        gpu.InitializeForComposition(1920,1080);
        gpu.UpdateRenderSettings(new RenderSettings{ShowGrid=false,ShowEditorOverlays=false,VSync=false});
        var hm=new TerrainHeightmap(129,1500,1500,-500,500);
        var t=new TerrainData("forest",hm,64);
        var g=new Grove();
        HashSet<string> cache=[];
        void Frame(Vector3 eye,Vector3 target,string name,bool land=true){
            var view=CoordinateSystem.CreateLookAtRH(eye,target,Vector3.UnitY);
            var proj=CoordinateSystem.CreatePerspectiveFieldOfViewRH(1,16f/9,.025f,6000);
            gpu.SetCamera(view,proj,eye);
            var list=Forest.Draw(g,t,eye,gpu,cache,view*proj).ToList();
            if(land)foreach(var ch in t.EnumerateChunks())list.Add(new SceneRenderable{EntityId=t.EntityId,MeshId=ch.MeshId,Material=new(){IsCheckerboard=false,BaseColor=new(.16f,.14f,.06f)}});
            gpu.SetSceneRenderables(list);
            for(int i=0;i<4;i++)gpu.RenderFrame();
            var path=Path.Combine(dir,name+".png");
            gpu.RequestNativeCapture(path,1920,1080,(ok,msg)=>Log(name+" "+ok+" "+msg));
            gpu.RenderFrame();gpu.WaitForGpu();
        }
        for(int k=0;k<Botany.Count;k++){
            g.Items=[new(k,0,0,1,0,false,t.EntityId)];
            var bounds=Botany.Model(k,0);
            var mid=(bounds.BoundsMax+bounds.BoundsMin)*.5f;
            float height=Math.Max(bounds.BoundsMax.Y-bounds.BoundsMin.Y,bounds.BoundsMax.X-bounds.BoundsMin.X);
            Frame(mid+new Vector3(0,height*.06f,height*1.18f),mid,"plant"+k,false);
            gpu.WaitForGpu();gpu.ClearMeshes();cache.Clear();
        }
        var rng=new Random(409);
        foreach(var m in t.CollectChunkUpdates(Vector3.Zero,forceAll:true))gpu.UploadOrUpdateMesh(m.Id,m);
        g.Items.Clear();
        foreach(int n in new[]{10000,50000,100000}){
            while(g.Items.Count<n)g.Items.Add(new(rng.Next(10)==0?rng.Next(8,32):rng.Next(8),rng.NextSingle()*1400-700,rng.NextSingle()*1400-700,1,rng.NextSingle()*6.28f,false,t.EntityId));
            Frame(new(0,20,60),Vector3.Zero,"far"+n);
            var sw=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<60;i++)gpu.RenderFrame();
            gpu.WaitForGpu();
            Log($"{n} {60000/sw.Elapsed.TotalMilliseconds:F1} fps");
        }
        Frame(new(0,2,6),Vector3.Zero,"near");
        new TerrainSculptSystem().GenerateProceduralRelief(t,TerrainProceduralPreset.Mountains,150,.0015f,404,4,false,true,null);
        foreach(var m in t.CollectChunkUpdates(Vector3.Zero,forceAll:true))gpu.UploadOrUpdateMesh(m.Id,m);
        Frame(new(0,hm.SampleHeight(0,80)+35,80),new(0,hm.SampleHeight(0,0),0),"mountain");
        Log("done");return 0;
    }catch(Exception e){Log(e.ToString());return 1;}
 }
}
