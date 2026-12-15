using Engine.Graphics;
using Engine.Graphics.D3D12;
using Engine.Mathematics;
using Engine.Terrain;
using Engine.Editor.Bridge;
using System.Numerics;
namespace Engine.Editor;
static class DriveCheck{
 public static int Run(){
    string dir=Path.GetFullPath("Screenshots/911");Directory.CreateDirectory(dir);
    File.WriteAllText(Path.Combine(dir,"run.log"),"");
    try{
        using var gpu=new D3D12Renderer();
        gpu.InitializeForComposition(1920,1080);
        var flatHm=new TerrainHeightmap(65,200,200);
        var flatTerrain=new TerrainData("ground",flatHm,64);
        foreach(var m in flatTerrain.CollectChunkUpdates(Vector3.Zero,forceAll:true))gpu.UploadOrUpdateMesh(m.Id,m);
        var cache=new HashSet<string>();var car=new Coupe();
        void Capture(string name,TerrainData td,Coupe c,Vector3 eye,Vector3 target,bool dusk=false){
            var rs=new RenderSettings{ShowGrid=false,ShowEditorOverlays=false,VSync=false,Sun=new(){Enabled=true,ElevationDegrees=dusk?3:39,AzimuthDegrees=142,IntensityLux=dusk?100:82000}};
            var list=td.EnumerateChunks().Select(ch=>new SceneRenderable{EntityId=td.EntityId,MeshId=ch.MeshId,Material=new(){IsTerrainChunk=true,IsCheckerboard=false,BaseColor=new(.16f)}}).ToList();
            c.Draw(gpu,list,rs,cache);
            gpu.UpdateRenderSettings(rs);gpu.SetSceneRenderables(list);
            gpu.SetCamera(CoordinateSystem.CreateLookAtRH(eye,target,Vector3.UnitY),CoordinateSystem.CreatePerspectiveFieldOfViewRH(.75f,16f/9,.04f,1000),eye);
            for(int j=0;j<6;j++)gpu.RenderFrame();
            File.AppendAllText(Path.Combine(dir,"run.log"),$"{name}: pos={c.Position} speed={c.Speed*3.6f:F1}kmh steerL={c.SteerLeft:F3} steerR={c.SteerRight:F3} roll={c.Roll:F3} pitch={c.Pitch:F3} travel=[{string.Join(",",c.Travel.Select(v=>v.ToString("F3")))}] brake={c.Brake} lamps={c.Lamps} sig={c.Signal}\n");
            gpu.RequestNativeCapture(Path.Combine(dir,name),1920,1080,(ok,msg)=>File.AppendAllText(Path.Combine(dir,"run.log"),$"  capture {name}: ok={ok} {msg}\n"));
            gpu.RenderFrame();gpu.WaitForGpu();
        }
        // 0-2: Parked / Lights & Brake / Dusk Headlights
        car.Update(.1f,flatHm,false,false,0,true);
        car.Signal=2;
        car.Brake=false;Capture("car0.png",flatTerrain,car,new(3.7f,1.55f,-4.7f),new(0,.62f,0));
        car.Brake=true; Capture("car1.png",flatTerrain,car,new(-3f,1.55f,5f),new(0,.62f,0));
        car.Brake=false;Capture("car2.png",flatTerrain,car,new(4f,2f,-7f),new(0,.62f,0),dusk:true);
        // 3: Cornering + Ackermann steer + body roll (1.5s W+D+Shift)
        car=new Coupe();
        for(int k=0;k<90;k++)car.Update(1f/60f,flatHm,true,false,1,false,true);
        var target3=car.Position+new Vector3(0,.62f,0);
        Capture("car3_cornering.png",flatTerrain,car,target3+car.Right*4.2f+car.Forward*4.5f+Vector3.UnitY*1.1f,target3);
        // 4: Uneven terrain / bumpy ramp (heightmap waves)
        var bumpyHm=new TerrainHeightmap(65,200,200);
        for(int z=0;z<65;z++)for(int x=0;x<65;x++)
            bumpyHm.Heights[z*65+x]=1.2f*MathF.Sin(x*.35f)+0.7f*MathF.Cos(z*.4f);
        var bumpyTerrain=new TerrainData("bumpy",bumpyHm,64);
        foreach(var m in bumpyTerrain.CollectChunkUpdates(Vector3.Zero,forceAll:true))gpu.UploadOrUpdateMesh(m.Id,m);
        car=new Coupe();car.Position=new(0,bumpyHm.SampleHeight(0,0),0);
        for(int k=0;k<60;k++)car.Update(1f/60f,bumpyHm,true,false,0,false,false);
        var target4=car.Position+new Vector3(0,.62f,0);
        Capture("car4_uneven.png",bumpyTerrain,car,target4+car.Right*4.8f-car.Forward*4.8f+Vector3.UnitY*1.6f,target4);
        // 5: Post-collision impact response + brake lights
        car=new Coupe();
        for(int k=0;k<60;k++)car.Update(1f/60f,flatHm,true,false,0,false,true);
        car.ResolveImpact(new(0,0,1),0.35f,0.22f);
        car.Brake=true;car.Signal=2;
        for(int k=0;k<10;k++)car.Update(1f/60f,flatHm,false,true,0,false,false);
        var target5=car.Position+new Vector3(0,.62f,0);
        Capture("car5_collision.png",flatTerrain,car,target5-car.Right*3.8f-car.Forward*5.0f+Vector3.UnitY*1.4f,target5);
        return 0;
    }catch(Exception e){File.WriteAllText(Path.Combine(dir,"error.txt"),e.ToString());return 1;}
 }
}
