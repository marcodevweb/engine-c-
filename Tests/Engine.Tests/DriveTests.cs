using Engine.Graphics;
using Engine.Terrain;
using Engine.Editor.Bridge;
using Engine.Serialization;
using Engine.Scene;
using System.Text.Json;
using Xunit;
namespace Engine.Tests;
public class DriveTests{
    [Fact]public void HercilioDeckCrossing(){
        var h=TerrainHeightmap.LoadBinary(System.IO.Path.Combine(Engine.Core.EnginePaths.ProjectsDirectory,"SerraDoVale","Heightmaps","vale.heightmap"));
        var c=new Coupe{SerraDeck=true,Position=new(4,0,145)};
        Assert.True(h.SampleHeight(4,-150)<-30);
        for(int frame=0;frame<2400 && c.Position.Z>-450;frame++){
            c.Update(1f/60,h,true,false,0,false,true);
            Assert.InRange(c.Position.Y,-.5f,1.5f);
        }
        Assert.True(c.Position.Z<=-450);
    }
    [Fact]public void AccelerationBrakeReverseAndSteer(){
        var c=new Coupe();var h=new TerrainHeightmap(129,2000,2000);
        for(int i=0;i<180;i++)c.Update(1f/60,h,true,false,0,false,true);
        Assert.InRange(c.Speed,23,29);Assert.True(c.Position.Z< -30);
        float z=c.Position.Z;
        for(int i=0;i<180;i++)c.Update(1f/60,h,false,true,0,false,true);
        Assert.InRange(c.Speed,-3,.1f);Assert.InRange(z-c.Position.Z,21,40);
        for(int i=0;i<100;i++)c.Update(.016f,h,false,true,1,false);
        Assert.True(c.Speed< -4);Assert.True(c.Yaw>0);
    }
    [Fact]public void ProjectDriveAndReopen(){
        var dir=System.IO.Path.Combine(Engine.Core.EnginePaths.ProjectsDirectory,"Teste Engine");
        var scenePath=System.IO.Path.Combine(dir,"Scenes","Main.scene.json");
        if(!System.IO.File.Exists(scenePath))return;
        var scene=Engine.Serialization.SceneSerializer.LoadSceneWithRecovery(scenePath).Scene;
        var p=Assert.IsType<Engine.Scene.CarPose>(scene.Porsche911);
        var terrain=Assert.Single(scene.Entities,e=>e.Id==p.TerrainId);
        var h=TerrainHeightmap.LoadBinary(System.IO.Path.Combine(dir,terrain.Terrain!.HeightmapRelativePath!));
        p.X=-617.1875f;p.Z=1328.125f;p.Yaw=0;
        var c=new Coupe{Position=new(p.X,h.SampleHeight(p.X,p.Z),p.Z),Yaw=p.Yaw};
        for(int i=0;i<600;i++)c.Update(1f/60,h,false,false,0,false);
        Assert.Equal(p.X,c.Position.X);Assert.Equal(p.Z,c.Position.Z);Assert.Equal(p.Yaw,c.Yaw);
        for(int i=0;i<60;i++)c.Update(1f/60,h,false,false,0,true);
        for(int i=0;i<240;i++)c.Update(1f/60,h,true,false,i>=110&&i<125?1:i>=135&&i<150?-1:0,false,true);
        float peak=c.Speed;
        var start=c.Position;
        for(int i=0;i<360&&c.Speed>.1f;i++)c.Update(1f/60,h,false,true,0,false,true);
        float distance=System.Numerics.Vector3.Distance(start,c.Position);
        Console.WriteLine($"Speed {peak*3.6f} braking {distance} end {c.Speed} side {c.Side} yaw {c.Yaw}");
        Assert.True(peak>18);Assert.InRange(c.Speed,-.1f,.11f);
        Assert.True(distance>10&&distance<100);
        p.X=c.Position.X;p.Z=c.Position.Z;p.Yaw=c.Yaw;
        var tmp=System.IO.Path.GetTempFileName();
        try{
            Engine.Serialization.SceneSerializer.SaveScene(tmp,scene);
            var restored=Engine.Serialization.SceneSerializer.LoadSceneWithRecovery(tmp).Scene.Porsche911!;
            Assert.Equal(p.X,restored.X);Assert.Equal(p.Z,restored.Z);
            Assert.Equal(p.Yaw,restored.Yaw);Assert.Equal(p.TerrainId,restored.TerrainId);
        }finally{System.IO.File.Delete(tmp);System.IO.File.Delete(tmp+".bak");}
    }
    [Fact]public void ReferenceKeyboardPace(){
        var h=new TerrainHeightmap(129,2000,2000);
        var c=new Coupe{Speed=7/3.6f};
        for(int i=1;i<=600;i++){
            c.Update(1f/60,h,true,false,0,false);
            if(i%60==0)Console.WriteLine($"Reference {i/60}s {c.Speed*3.6f}");
        }
        Assert.InRange(c.Speed*3.6f,107,117);
        c=new Coupe{Speed=73/3.6f};
        for(int i=0;i<300;i++)c.Update(1f/60,h,false,true,0,false);
        Console.WriteLine($"Reference brake {c.Speed*3.6f}");
        Assert.InRange(c.Speed*3.6f,21,27);
    }
 [Fact] public async Task DropCar(){
    string path=Path.Combine(Path.GetTempPath(),"CarDrop-"+Guid.NewGuid());
    Directory.CreateDirectory(path);
    using var c=new EditorEngineController(new FakeViewportRenderer(),new FakeHostServices(),new Engine.Input.InputState(),new Engine.Input.EditorCameraController(),new Engine.ProjectSystem.ProjectManager(new Engine.ProjectSystem.ProjectCatalog(Path.Combine(path,"catalog.json"))));
    async Task<JsonElement> Send(string type,object payload){
        var r=await c.HandleRequestJsonAsync(JsonSerializer.Serialize(new{id="x",type,payload}));
        Assert.True(r.Ok,r.Error);return JsonSerializer.SerializeToElement(r.Data,EngineJsonOptions.Default);
    }
    await Send("projects.create",new{name="Forest",location=path});
    await Send("terrain.create",new{name="Flat",widthMeters=128,lengthMeters=128,resolution=129,maxHeightMeters=120,materialName="Checkerboard Procedural",tileSizeMeters=10});
    c.UpdateViewportDimensions(1280,720);
    c.Camera.Position=new(0,40,0);c.Camera.PitchDegrees=-89;
    await Send("car.place",new{x=.5,y=.5});
    await Send("scene.save",new{});
    var file=Directory.GetFiles(path,"Main.scene.json",SearchOption.AllDirectories).Single();
    var pose=Engine.Serialization.SceneSerializer.LoadSceneWithRecovery(file).Scene.Porsche911!;
    Assert.InRange(Math.Abs(pose.X)+Math.Abs(pose.Z),0,2);
    await Send("car.place",new{x=.7,y=.5});
    await Send("scene.save",new{});
    var moved=Engine.Serialization.SceneSerializer.LoadSceneWithRecovery(file).Scene.Porsche911!;
    Assert.True(Math.Abs(moved.X)+Math.Abs(moved.Z)>5);
    Assert.Equal(pose.TerrainId,moved.TerrainId);
 }
    [Theory]
    [InlineData(-1075.6936f,1474.8146f,-3.8445325f)]
    [InlineData(-617.1875f,1328.125f,0f)]
    [InlineData(-875.14496f,1173.5615f,-3.4940886f)]
    public void Ride(float x,float z,float heading){
        var file=Path.Combine(Engine.Core.EnginePaths.ProjectsDirectory,"Teste Engine","Heightmaps","091d1a8c517748cb8ecd9bfc5a783835.heightmap");
        if(!File.Exists(file))return;
        var h=TerrainHeightmap.LoadBinary(file);
        var c=new Coupe{Position=new(x,h.SampleHeight(x,z),z),Yaw=heading};
        for(int i=0;i<120;i++)c.Update(1f/120,h,false,false,0,true);
        float prev=c.Position.Y,v=0,sum=0,max=0,peak=0;
        int air=0;
        for(int i=0;i<1440;i++){
            c.Update(1f/120,h,i<1080,i>=1080,0,false);
            float next=(c.Position.Y-prev)*120,a=(next-v)*120;
            v=next;prev=c.Position.Y;
            if(c.Travel.All(t=>t<=-.134f))air++;
            sum+=a*a;max=Math.Max(max,Math.Abs(a));peak=Math.Max(peak,c.Speed);
        }
        Console.WriteLine($"Ride {x} rms={Math.Sqrt(sum/1440):F2} max={max:F2} air={air} speed={peak*3.6:F1} end={c.Position}");
        Assert.True(float.IsFinite(sum));
        Assert.True(air<120);
        Assert.True(peak>10);
    }
    [Fact]public void SuspensionAndHandbrake(){
        var c=new Coupe{Speed=12};var h=new TerrainHeightmap(129,2000,2000);
        for(int i=0;i<20;i++)c.Update(.01f,h,false,false,0,true);
        Assert.True(c.Travel[0]>c.Travel[2]);Assert.True(c.Brake);
        for(int i=0;i<250;i++)c.Update(.01f,h,false,false,0,true);
        Assert.InRange(c.Speed,-.01f,.01f);
    }
    [Fact]public void AckermannAndSurfaceGripAndImpact(){
        var h=new TerrainHeightmap(129,2000,2000);
        // 1. Ackermann: turning right makes right (inner) wheel steer sharper than left (outer)
        var c=new Coupe{Speed=8};
        for(int i=0;i<40;i++)c.Update(1f/60f,h,true,false,1,false);
        Assert.True(MathF.Abs(c.SteerRight)>MathF.Abs(c.SteerLeft));
        // 2. Surface grip mapping & effect
        Assert.True(VehiclePhysicsConfig.SurfaceGripForCategory("asphalt")>VehiclePhysicsConfig.SurfaceGripForCategory("grass"));
        Assert.True(VehiclePhysicsConfig.SurfaceGripForCategory("dirt")>VehiclePhysicsConfig.SurfaceGripForCategory("sand"));
        // 3. Impact impulse & bounds
        c.Speed=22f;c.ResolveImpact(new System.Numerics.Vector3(0,0,1),0.4f);
        Assert.True(float.IsFinite(c.Speed)&&float.IsFinite(c.Position.X)&&c.Speed<22f);
        // 4. Upright reset preserves lights & config
        c.Roll=0.5f;c.Pitch=0.4f;c.Lamps=true;c.Signal=-1;
        c.ResetUpright(h);
        Assert.Equal(0f,c.Roll);Assert.Equal(0f,c.Pitch);Assert.True(c.Lamps);Assert.Equal(-1,c.Signal);
    }
    [Fact]public void FixedTimestepFpsIndependence(){
        var h=new TerrainHeightmap(129,2000,2000);
        var c60=new Coupe();var c120=new Coupe();
        for(int i=0;i<120;i++)c60.Update(1f/60f,h,true,false,0,false,true);
        for(int i=0;i<240;i++)c120.Update(1f/120f,h,true,false,0,false,true);
        Assert.InRange(MathF.Abs(c60.Speed-c120.Speed),0f,0.05f);
        Assert.InRange(MathF.Abs(c60.Position.Z-c120.Position.Z),0f,0.05f);
    }
}
