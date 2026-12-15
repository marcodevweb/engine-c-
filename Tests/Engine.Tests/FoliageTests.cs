using Engine.Graphics;
using Engine.Terrain;
using Engine.Editor.Bridge;
using Engine.Serialization;
using Engine.Scene;
using System.Text.Json;
using Xunit;
namespace Engine.Tests;
public class FoliageTests{
 [Fact] public void DistantCrownsKeepLeafBounds(){
    for(int k=0;k<Botany.Count;k++){
        var original=Botany.Model(k,0);
        var full=LeafBounds(original);
        for(int lod=1;lod<=3;lod++){
            var reduced=Botany.CrownModel(k,lod);
            Assert.True(reduced.Indices.Length<original.Indices.Length);
            var bounds=LeafBounds(reduced);
            var span=full.max-full.min;
            var delta=System.Numerics.Vector3.Max(System.Numerics.Vector3.Abs(full.min-bounds.min),System.Numerics.Vector3.Abs(full.max-bounds.max))/span;
            Assert.True(Math.Max(delta.X,Math.Max(delta.Y,delta.Z))<.22f,$"Model {k} LOD {lod}: {delta}");
        }
    }
    static (System.Numerics.Vector3 min,System.Numerics.Vector3 max) LeafBounds(MeshData data){
        var lo=new System.Numerics.Vector3(float.MaxValue);var hi=-lo;
        foreach(var v in data.Vertices)if(v.TexCoord.Y>0){
            lo=System.Numerics.Vector3.Min(lo,v.Position);hi=System.Numerics.Vector3.Max(hi,v.Position);
        }
        return (lo,hi);
    }
 }
 [Fact] public void BrushAndPersistence(){
    var g=new Grove{Radius=32,Density=20};
    foreach(var species in g.Palette){species.Weight=1;species.Gap=.4f;}
    var t=new TerrainData("test",new TerrainHeightmap(129,128,128));
    Forest.Scatter(g,t,System.Numerics.Vector3.Zero,false,false);
    var saved=g.Items.ToArray();
    Assert.Equal(Botany.Count,saved.Select(p=>p.Kind).Distinct().Count());
    Assert.All(saved,p=>Assert.True(p.X*p.X+p.Z*p.Z<=1024));
    Forest.Scatter(g,t,System.Numerics.Vector3.Zero,false,false);
    Assert.Equal(saved,g.Items);
    var scene=new SceneDocument{Grove=g};
    var json=JsonSerializer.Serialize(scene,EngineJsonOptions.Default);
    Assert.Equal(saved,JsonSerializer.Deserialize<SceneDocument>(json,EngineJsonOptions.Default)!.Grove.Items);
    g.SelectedOnly=true;g.Palette[0].Selected=false;
    Forest.Scatter(g,t,System.Numerics.Vector3.Zero,true,false);
    Assert.Equal(saved.Where(p=>p.Kind==0),g.Items);
    g.Items.Clear();g.Palette[0].Selected=true;
    Forest.Scatter(g,t,System.Numerics.Vector3.Zero,false,false);
    Assert.Equal(saved,g.Items);
 }
 [Fact] public async Task InstallMegaPlants(){
    string path=Path.Combine(Path.GetTempPath(),"Store-"+Guid.NewGuid());
    Directory.CreateDirectory(path);
    var store=new Engine.Assets.AssetStoreService(Path.Combine(path,"Library"));
    var items=store.GetCatalog(path).Where(s=>s.Type=="Vegetation").ToArray();
    Assert.Equal(Botany.Count,items.Length);
    foreach(var e in items){
        var progress=await store.InstallToProjectAsync(e.Id,path,"4K",_=>{},CancellationToken.None);
        Assert.True(progress.Completed);
        for(int i=0;i<3;i++)Assert.True(File.Exists(Path.Combine(progress.InstalledDirectory!,e.Id+"-"+i+".bin")));
    }
    Assert.All(store.GetCatalog(path).Where(s=>s.Type=="Vegetation"),e=>Assert.True(e.IsInstalledInActiveProject));
 }
 [Fact] public void AllModelsHaveThreeLods(){
    for(int k=0;k<Botany.Count;k++){
        int size=int.MaxValue;
        for(int l=0;l<3;l++){
            var m=Botany.Model(k,l);
            Assert.InRange(m.Indices.Length,3,size-1);
            size=m.Indices.Length;
        }
    }
 }

 [Fact] public async Task EditorStroke(){
    string path=Path.Combine(Path.GetTempPath(),"Grove-"+Guid.NewGuid());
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
    async Task<int> Count()=> (await Send("flora",new{op="status"})).GetProperty("count").GetInt32();
    await Send("flora",new{op="open"});
    Assert.True(c.HandleViewportPointerDown(640,360,true));
    c.HandleViewportPointerMove(730,360,true);
    c.HandleViewportPointerUp(730,360,true);
    int n=await Count();Assert.True(n>0);
    c.Undo();Assert.Equal(0,await Count());c.Redo();Assert.Equal(n,await Count());
    await Send("flora",new{op="clear"});Assert.Equal(0,await Count());
    await Send("flora",new{op="spread"});Assert.True(await Count()>n);
    await Send("scene.save",new{});
    Assert.True(c.FloraKey(true));
 }
}
