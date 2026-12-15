using Engine.Assets;
using Engine.Graphics;
using System.Numerics;
namespace Engine.Editor.Bridge;

public sealed partial class Serra {
    sealed class Batch {
        public List<VertexPositionNormalUv> V=new();
        public List<uint> I=new();
        public bool Interior;
        public int Surface;
        public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d){
            uint n=(uint)V.Count;
            var t=Vector3.Normalize(b-a);
            var normal=Vector3.Normalize(Vector3.Cross(t,d-a));
            float u=Vector3.Distance(a,b)/4,v=Vector3.Distance(a,d)/4;
            void Add(Vector3 pos,float x,float y){
                Vector2 uv=Surface==8?new(pos.X/4,pos.Z/4):Surface==9?new(pos.X/12,pos.Z/12):Surface==0?new((pos.X-Axis(pos.Z))/5,-pos.Z/5):Surface==7?new(pos.X/9,-pos.Y/9):new(x,y);
                V.Add(new(pos,normal,uv,new Vector2(Interior?-2:-3,Surface),new Vector4(t,1)));
            }
            Add(a,0,0);Add(b,u,0);Add(c,u,v);Add(d,0,v);
            I.AddRange([n,n+1,n+2,n,n+2,n+3,n+2,n+1,n,n+3,n+2,n]);
        }
        public void Beam(Vector3 a,Vector3 b,float width,float height){
            var f=Vector3.Normalize(b-a);
            var u=Vector3.Normalize(Vector3.Cross(f,Math.Abs(f.Y)>.98f?Vector3.UnitZ:Vector3.UnitY));
            var v=Vector3.Cross(f,u)*height*.5f;u*=width*.5f;
            Vector3[] p=[u+v,-u+v,-u-v,u-v];
            for(int i=0;i<4;i++){
                var q=p[i];var r=p[(i+1)%4];
                Quad(a+q,a+r,b+r,b+q);
            }
            Quad(a+p[3],a+p[2],a+p[1],a+p[0]);
            Quad(b+p[0],b+p[1],b+p[2],b+p[3]);
        }
    }
    readonly List<(MeshData mesh,TerrainMaterialParams mat)> parts=[];
    public void Draw(IViewportRenderer gpu,List<SceneRenderable> list,HashSet<string> cache){
        foreach(var (mesh,mat) in parts){
            if(cache.Add(mesh.Id))gpu.UploadOrUpdateMesh(mesh.Id,mesh);
            list.Add(new(){EntityId="serra-vale",MeshId=mesh.Id,Material=mat,BoundsMin=mesh.BoundsMin,BoundsMax=mesh.BoundsMax});
        }
    }
    public void ExportBridge(string path){
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var zip=System.IO.Compression.ZipFile.Open(path,System.IO.Compression.ZipArchiveMode.Create);
        using var writer=new StreamWriter(zip.CreateEntry("Hercilio.obj").Open());
        int offset=1;
        foreach(var (mesh,_) in parts){
            writer.WriteLine("o "+mesh.Id);
            foreach(var v in mesh.Vertices)writer.WriteLine(FormattableString.Invariant($"v {v.Position.X} {v.Position.Y} {v.Position.Z}"));
            foreach(var v in mesh.Vertices)writer.WriteLine(FormattableString.Invariant($"vt {v.TexCoord.X} {v.TexCoord.Y}"));
            writer.WriteLine("usemtl "+mesh.Id);
            for(int i=0;i<mesh.Indices.Length;i+=3){
                var a=offset+mesh.Indices[i];var b=offset+mesh.Indices[i+1];var c=offset+mesh.Indices[i+2];
                writer.WriteLine($"f {a}/{a} {b}/{b} {c}/{c}");
            }
            offset+=mesh.Vertices.Length;
        }
    }
    public static float Axis(float z){
        static float S(float a){a=Math.Clamp(a,0,1);return a*a*(3-2*a);}
        return -60*S((z-366)/270)+32*S((z-520)/170);
    }
    public static float Roof(float x){
        float a=MathF.Acos(Math.Clamp(x/32,-1,1));
        return -3+(28+MathF.Sin(a*9.23f)*2.3f)*MathF.Sin(a);
    }
    public Serra(string root){
        var batches=Enumerable.Range(0,10).Select(i=>new Batch()).ToArray();
        for(int i=0;i<batches.Length;i++) batches[i].Surface=i;
        var concrete=batches[1];var steel=batches[2];var light=batches[5];
        Vector3 P(float x,float y,float z)=>new(Axis(z)+x,y,z);
        void Strip(int k,float x,float w,float y,float z,float end)=>
            batches[k].Quad(P(x,y,z),P(x+w,y,z),P(x+w,y,end),P(x,y,end));
        for(int z=840;z>-730;z-=2){
            bool inside=z<=360&&z>170||z<=-460&&z>-630;
            foreach(var batch in batches)batch.Interior=inside;
            Strip(z<=140&&z>-440?8:0,-10,20,.06f,z,z-2);
            foreach(int j in new[]{-1,1}){
                Strip(3,j*8.94f-.08f,.16f,.077f,z,z-2);
                Strip(4,j*.51f-.075f,.15f,.078f,z,z-2);
                if((z%10+10)%10<4)Strip(3,j*4.72f-.07f,.14f,.078f,z,z-2);
                Strip(1,j>0?10:-12,2,.12f,z,z-2);
                var edge=j*10.45f;
                bool tunnel=z<=360&&z>170||z<=-460&&z>-630;
                if(!tunnel&&z<360&&z> -460){
                    steel.Beam(P(edge,.94f,z),P(edge,.94f,z-2),.18f,.24f);
                    if(z%4==0)steel.Beam(P(edge,.08f,z),P(edge,.85f,z),.13f,.13f);
                }
            }
            if(!inside&&(z>360||z< -630)&&z%36==0){
                var foot=P(11,.12f,z);
                steel.Beam(foot,foot+new Vector3(0,8,0),.135f,.135f);
                steel.Beam(foot+new Vector3(0,8,0),foot+new Vector3(-2,8.7f,0),.1f,.1f);
                steel.Beam(foot+new Vector3(-2,8.7f,0),foot+new Vector3(-3,8.7f,0),.35f,.16f);
            }
            if(z<=132&&z> -440){
                steel.Beam(P(0,.96f,z),P(0,.96f,z-2),.28f,.23f);
                if(z%4==0)steel.Beam(P(0,.2f,z),P(0,.9f,z),.14f,.14f);
            }
            if(z<370&&z>-650)concrete.Beam(P(0,.14f,z),P(0,.14f,z-2),.68f,.22f);
        }
        foreach(int start in new[]{360,-460}){
            foreach(var batch in batches)batch.Interior=true;
            int end=start>0?170:-630;
            Vector3 Arc(float a,float z,float r=12.5f)=>P(MathF.Cos(a)*r,MathF.Sin(a)*r*.81f,z);
            for(int i=0;i<42;i++){
                float a=i*MathF.PI/42,b=(i+1)*MathF.PI/42;
                for(int z=start;z>end;z-=10){
                    concrete.Quad(Arc(a,z),Arc(b,z),Arc(b,z-10),Arc(a,z-10));
                    concrete.Quad(Arc(a,z,13.6f),Arc(a,z-10,13.6f),Arc(b,z-10,13.6f),Arc(b,z,13.6f));
                }
                concrete.Interior=false;
                foreach(int z in new[]{start,end}){
                    concrete.Quad(Arc(a,z),Arc(a,z,13.6f),Arc(b,z,13.6f),Arc(b,z));
                    float t=i/42f;
                    Vector3 Rim(float f)=>P(32*MathF.Cos(f*MathF.PI),Roof(32*MathF.Cos(f*MathF.PI)),z+(z==start?-9:9));
                    batches[6].Interior=false;
                    Vector3 Ridge(float f)=>Rim(f)+new Vector3(0,0,z==start?-(start-end-18):0);
                    if(z==start)batches[6].Quad(Rim(t),Ridge(t),Ridge((i+1)/42f),Rim((i+1)/42f));
                    var cliff=batches[7];cliff.Interior=false;
                    Vector3 Face(int u,int v){
                        float f=u/126f,h=v/18f;
                        float weight=MathF.Sin(h*MathF.PI);
                        f+=weight*.0029f*MathF.Sin(u*36.7f+v*5.83f);
                        h+=weight*.021f*MathF.Sin(u*7.54f-v*18.4f);
                        var pt=Vector3.Lerp(Arc(f*MathF.PI,z,13.6f),Rim(f),h);
                        float fracture=.23f*MathF.Sin(pt.X*.86f+pt.Y*.21f)+.12f*MathF.Sin(pt.Y*2.4f+pt.X*.31f)+.13f*MathF.Sin(pt.X*4.2f-pt.Y*1.7f); 
                        pt.Z+=(z==start?1:-1)*MathF.Sin(h*MathF.PI)*(1.75f+fracture);
                        return pt;
                    }
                    for(int u=i*3;u<i*3+3;u++)for(int v=0;v<18;v++)
                    {
                        cliff.Quad(Face(u,v),Face(u,v+1),Face(u+1,v+1),Face(u+1,v));
                        for(int corner=0;corner<4;corner++){
                            int m=u+(corner>=2?1:0),n=v+(corner==1||corner==2?1:0);
                            var tangent=Vector3.Normalize(Face(m+1,n)-Face(m-1,n));
                            var normal=Vector3.Normalize(Vector3.Cross(Face(m,n+1)-Face(m,n-1),tangent));
                            if(normal.Z*(z==start?1:-1)<0)normal=-normal;
                            int index=cliff.V.Count-4+corner;
                            var vertex=cliff.V[index];
                            vertex.Normal=Vector3.Normalize(normal+Vector3.UnitZ*(z==start?.38f:-.38f));
                            vertex.Tangent=new Vector4(tangent,1);
                            cliff.V[index]=vertex;
                        }
                    }
                }
                concrete.Interior=true;
            }
            var random=new Random(start);
            foreach(int entrance in new[]{start,end}){
                var rock=batches[7];
                for(int k=0;k<125;k++){
                    float x=random.NextSingle()*58-29;
                    float bottom=11.5f*MathF.Sqrt(Math.Max(0,1-x*x/190));
                    float top=Roof(x);
                    float y=bottom+random.NextSingle()*(top-bottom);
                    if(y<bottom+1.5f || y>top-1)continue;
                    float extent=Math.Clamp((y-bottom)/(top-bottom),0,1);
                    float depth=9*extent-1.75f*MathF.Sin(extent*MathF.PI);
                    Vector3 center=P(x,y,entrance+(entrance==start?-depth:depth));
                    float width=1.1f+random.NextSingle()*2.25f;
                    Vector3 Block(int j,int layer){
                        float angle=j*MathF.Tau/7;
                        float size=layer==1?1:.66f;
                        return center+new Vector3(width*size*MathF.Cos(angle)+layer*.27f,(layer-1)*1.29f+.29f*MathF.Sin(j*4+k),1.55f*size*MathF.Sin(angle));
                    }
                    for(int j=0;j<7;j++)for(int l=0;l<2;l++)
                        rock.Quad(Block(j,l),Block(j,l+1),Block(j+1,l+1),Block(j+1,l));
                    rock.Quad(Block(0,2),Block(2,2),Block(4,2),Block(6,2));
                }
            }
            for(int z=start-6;z>end;z-=10)foreach(int j in new[]{-1,1}){
                light.Beam(P(j*3,9.55f,z),P(j*3,9.55f,z-2),.45f,.14f);
                for(int k=0;k<3;k++)steel.Beam(P(j*(10-k*.35f),5.5f+k*.4f,z+6),P(j*(10-k*.35f),5.5f+k*.4f,z-4),.21f,.21f);
                steel.Beam(P(j*9,5.3f,z),P(j*11,5.3f,z),.14f,.14f);
            }
        }
        foreach(var batch in batches)batch.Interior=false;
        Hercilio(batches);
        var files=Directory.GetFiles(Path.Combine(root,"Assets"),"*.material.json",SearchOption.AllDirectories);
        for(int i=0;i<batches.Length;i++){
            var b=batches[i];string id=i>=8?"material.luz"+i:i==7?"material.pack9_granite002a":"material.serra"+i;
            var file=files.FirstOrDefault(f=>File.ReadAllText(f).Contains("\""+id+"\""));
            var textures=file==null?null:PbrMaterialProcessing.ResolveObjectTextureSet(Path.GetDirectoryName(file)!,id);
            Vector3[] colors=[new(.12f),new(.46f),new(.25f),new(.84f),new(.94f,.47f,.04f),new(1),new(.12f,.18f,.04f),new(.3f),new(.19f),new(.05f,.21f,.23f)];
            parts.Add((new MeshData{Id=id,Vertices=b.V.ToArray(),Indices=b.I.ToArray(),BoundsMin=new(-1100,-110,-1100),BoundsMax=new(1100,150,1100)},
                new(){IsCheckerboard=false,BaseColor=textures==null?colors[i]:i==0?new Vector3(1.15f,1.19f,1.25f):i==7?new Vector3(.33f,.36f,.38f):Vector3.One,ObjectTextures=textures,CastShadows=i!=9,Metallic=i==2||i==8?.7f:0,Roughness=i==9?.12f:i==8?.43f:i==2?.58f:.94f,NormalStrength=i==7?1.3f:i==0?.56f:.73f,EmissiveColor=i==5?new(9,5,1):Vector3.Zero}));
        }
    }
}
