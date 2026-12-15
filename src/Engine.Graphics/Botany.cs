using System.Numerics;
namespace Engine.Graphics;

public sealed record Plant(int Kind,float X,float Z,float Scale,float Angle,bool Align,string Terrain);
public sealed class Species {
    public string Name {get;set;}="";
    public int Model {get;set;}
    public bool Selected {get;set;}=true;
    public float Weight {get;set;}=1;
    public float Density {get;set;}=1;
    public float Min {get;set;}=.8f;
    public float Max {get;set;}=1.25f;
    public float Slope {get;set;}=40;
    public float Low {get;set;}=-500;
    public float High {get;set;}=8000;
    public float Gap {get;set;}=2;
    public float Distance {get;set;}=800;
    public float Wind {get;set;}=1;
    public bool Shadows {get;set;}=true;
}
public sealed class Grove : System.Text.Json.Serialization.IJsonOnDeserialized {
    public List<Plant> Items {get;set;}=[];
    public List<Species> Palette {get;set;}=Defaults();
    public static List<Species> Defaults()=>Enumerable.Range(0,Botany.Count).Select(i=>new Species {
        Name=Botany.Names[i/4]+" "+(char)('A'+i%4),Model=i,Gap=i<8?1.1f:4,Weight=i<8?1:.11f,Distance=i<8?180:1400,Wind=i<8?.8f:.27f
    }).ToList();
    void System.Text.Json.Serialization.IJsonOnDeserialized.OnDeserialized(){
        if(Palette.Count==0||Palette[0].Name!="Carvalho")return;
        int[] map=[20,12,24,0,4,5];
        var upgraded=Defaults();
        for(int i=0;i<Palette.Count;i++){
            var old=Palette[i];old.Model=map[Math.Clamp(old.Model,0,5)];
            old.Name=upgraded[old.Model].Name;
            upgraded[old.Model]=old;
        }
        Items=Items.Select(p=>p with{Kind=map[Math.Clamp(p.Kind,0,5)]}).ToList();
        Palette=upgraded;
    }
    public int Seed {get;set;}=404;
    public float Radius {get;set;}=12;
    public float Density {get;set;}=6;
    public float Min {get;set;}=.8f;
    public float Max {get;set;}=1.2f;
    public float Gap {get;set;}=.4f;
    public float Slope {get;set;}=45;
    public float Strength {get;set;}=1;
    public bool Rotate {get;set;}=true;
    public bool Align {get;set;}
    public bool SelectedOnly {get;set;}
    public string Mask {get;set;}="all";
}
public static class Botany {
    public const int Count=32;
    public static readonly string[] Names=["Evônimo europeu","Greasewood","Pinheiro-de-alepo","Pinheiro báltico","Amieiro-negro","Carvalho inglês","Nespereira","Bétula-prateada"];
    public static string FilePath(int k,int lod)=>Path.Combine(Engine.Core.EnginePaths.RootDirectory,"Assets","MegaPlants",$"{k}-{lod}.bin");
    static readonly System.Collections.Concurrent.ConcurrentDictionary<int,float> heights=new();
    public static float Height(int k)=>heights.GetOrAdd(k,i=>{
        using var b=new BinaryReader(File.OpenRead(FilePath(i,0)));
        b.BaseStream.Position=8;return b.ReadSingle();
    });
    public static MeshData Model(int k,int lod)=>ReadModel(k,lod,FilePath(k,lod));
    public static MeshData CrownModel(int k,int lod){
        string file=Path.Combine(Engine.Core.EnginePaths.RootDirectory,"Assets","MegaPlants",$"{k}-crown{lod}.bin");
        return ReadModel(k,lod,File.Exists(file)?file:FilePath(k,Math.Min(lod,2)));
    }
    static MeshData ReadModel(int k,int lod,string file){
        using var b=new BinaryReader(File.OpenRead(file));
        int count=b.ReadInt32(),length=b.ReadInt32();
        float h=b.ReadSingle();
        if(count<=0||length<=0||length%3!=0||32L*count+4L*length+12!=b.BaseStream.Length)throw new InvalidDataException();
        var v=new VertexPositionNormalUv[count];var ix=new uint[length];
        var min=new Vector3(float.MaxValue);var max=new Vector3(float.MinValue);
        for(int i=0;i<count;i++){
            Vector3 pos=new(b.ReadSingle(),b.ReadSingle(),b.ReadSingle());
            Vector3 n=new(b.ReadSingle(),b.ReadSingle(),b.ReadSingle());
            float tint=b.ReadSingle(),tag=b.ReadSingle();
            v[i]=new(pos,n.LengthSquared()>.001f?n:Vector3.UnitY,new(tint,tag>0?2+pos.Y/h:-2-k/4),tag>=3?new Vector2(tag==3?1:0,tag==4?1:0):null);
            min=Vector3.Min(min,pos);max=Vector3.Max(max,pos);
        }
        if (min.Y > 0.01f)
        {
            for (int i = 0; i < count; i++)
                v[i].Position.Y -= min.Y;
            max.Y -= min.Y;
            min.Y = 0f;
        }
        b.BaseStream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(ix.AsSpan()));
        return new MeshData{Id=$"mega{k}-{lod}",Vertices=v,Indices=ix,BoundsMin=min,BoundsMax=max};
    }
}
