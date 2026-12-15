using System.Numerics;
using System.Text.Json;
using Engine.Graphics;
using Engine.Serialization;
using Engine.Terrain;
namespace Engine.Editor.Bridge;

public enum VegetationQualityPreset { Low, Medium, High, Ultra, Gtx1650Optimized }

public static class Forest
{
    public static VegetationQualityPreset QualityPreset { get; set; } = VegetationQualityPreset.Gtx1650Optimized;
    static readonly System.Collections.Concurrent.ConcurrentDictionary<(int Kind, int X, int Z), int> _lodHistory = new();
    static readonly Vector3[] Colors=[new(.053f,.148f,.029f),new(.135f,.176f,.078f),new(.069f,.125f,.038f),new(.048f,.109f,.061f),new(.054f,.141f,.031f),new(.091f,.153f,.031f),new(.048f,.129f,.032f),new(.112f,.19f,.043f)];
    public static IEnumerable<SceneRenderable> Draw(Grove g,TerrainData t,Vector3 eye,IViewportRenderer gpu,HashSet<string> cache,Matrix4x4 vp)
    {
        var h=t.Heightmap;
        if(_lodHistory.Count>250000)_lodHistory.Clear();
        float projScale = MathF.Sqrt(vp.M12 * vp.M12 + vp.M22 * vp.M22 + vp.M32 * vp.M32);
        float fovNorm = projScale > 0.05f && projScale < 20f ? projScale / 1.83f : 1f;
        float lodScale = QualityPreset switch
        {
            VegetationQualityPreset.Low => 0.55f,
            VegetationQualityPreset.Medium => 0.80f,
            VegetationQualityPreset.High => 1.25f,
            VegetationQualityPreset.Ultra => 1.70f,
            _ => 1.05f, // Gtx1650Optimized
        };
        int maxShadowLod = QualityPreset switch
        {
            VegetationQualityPreset.Low => 0,
            VegetationQualityPreset.Ultra => 2,
            _ => 1,
        };
        var groups=new Dictionary<(int,int),List<Vector4>>();
        foreach(var p in g.Items){
            if(p.Terrain!=t.EntityId || (uint)p.Kind>=g.Palette.Count) continue;
            var s=g.Palette[p.Kind];
            float dx=p.X-eye.X,dz=p.Z-eye.Z;
            float baseDist = s.Model >= 8 ? Math.Max(s.Distance, 1400f) : Math.Max(s.Distance, 180f);
            float maxDist = baseDist * (1f + 0.08f * MathF.Sin(p.Angle * 7f + p.Z * 0.03f));
            if(dx*dx+dz*dz>maxDist*maxDist)continue;
            // Reject distant off-axis instances before the five ground probes.
            // Only use this bound for level, perspective cameras.
            float size=Math.Max(1,Botany.Height(s.Model))*p.Scale;
            if(vp.M24==0 && vp.M21==0 && vp.M44!=1){
                float w=p.X*vp.M14+p.Z*vp.M34+vp.M44;
                float x=p.X*vp.M11+p.Z*vp.M31+vp.M41;
                if(w < -size || MathF.Abs(x)>w+size*4)continue;
            }
            float footR = (s.Model < 8 ? 0.45f : 0.70f) * p.Scale;
            float yCenter = h.SampleHeight(p.X, p.Z);
            float yMin = MathF.Min(yCenter, MathF.Min(
                MathF.Min(h.SampleHeight(p.X - footR, p.Z), h.SampleHeight(p.X + footR, p.Z)),
                MathF.Min(h.SampleHeight(p.X, p.Z - footR), h.SampleHeight(p.X, p.Z + footR))));
            float baseSink = (s.Model < 8 ? 0.08f : 0.18f) * p.Scale;
            var pos = new Vector3(p.X, yMin - baseSink, p.Z);
            if(t.EntityId=="serra-vale"&&Math.Abs(p.X)<31 && (p.Z is <351 and >179 or < -469 and > -621))
                pos.Y=Serra.Roof(p.X)-.38f;
            float dist=Vector3.Distance(pos,eye);
            var c=Vector4.Transform(new Vector4(pos.X, pos.Y + size * 0.5f, pos.Z, 1),vp);
            if(dist>maxDist||c.W < -size||Math.Abs(c.X)>c.W+size*4||Math.Abs(c.Y)>c.W+size*4)continue;
            // Bound rotated crowns with a sphere, leaving a margin for sway.
            if(!s.Shadows || dist>size*4){
                float radius=size*1.12f;
                float sx=MathF.CopySign(1,c.X), sy=MathF.CopySign(1,c.Y);
                Vector3 px=new(vp.M11-sx*vp.M14,vp.M21-sx*vp.M24,vp.M31-sx*vp.M34);
                Vector3 py=new(vp.M12-sy*vp.M14,vp.M22-sy*vp.M24,vp.M32-sy*vp.M34);
                if(Math.Abs(c.X)>c.W+radius*px.Length() || Math.Abs(c.Y)>c.W+radius*py.Length())continue;
            }
            float fade = 1f;
            float fadeStart = maxDist * 0.80f;
            if (dist > fadeStart)
            {
                float tFade = Math.Clamp((maxDist - dist) / Math.Max(1f, maxDist - fadeStart), 0f, 1f);
                fade = tFade * tFade * (3f - 2f * tFade);
                if (fade < 0.02f) continue;
            }
            // Screen-size projected LOD 2.0 with stagger and hysteresis so large trees preserve detail at long range.
            float ratio=dist/(size*fovNorm*lodScale*(1+.065f*MathF.Sin(p.Angle*9+p.X)));
            var key=(p.Kind,(int)MathF.Round(p.X*4f),(int)MathF.Round(p.Z*4f));
            int prevLod=_lodHistory.GetValueOrDefault(key,-1);
            float t0=1.65f,t1=4.10f,t2=9.6f;
            int targetLod=ratio<t0?0:ratio<t1?1:ratio<t2?2:3;
            int lod;
            if(prevLod<0||Math.Abs(targetLod-prevLod)>1){
                lod=targetLod;
            }else{
                lod=prevLod switch{
                    0=>ratio>t0*1.10f?1:0,
                    1=>ratio<t0*0.90f?0:ratio>t1*1.10f?2:1,
                    2=>ratio<t1*0.90f?1:ratio>t2*1.10f?3:2,
                    _=>ratio<t2*0.90f?2:3,
                };
            }
            _lodHistory[key]=lod;
            if(!groups.TryGetValue((p.Kind,lod),out var data))groups[(p.Kind,lod)]=data=[];
            var n=p.Align?h.SampleNormal(p.X,p.Z):Vector3.UnitY;
            data.Add(new(pos,p.Scale*fade));
            data.Add(new(n.X/Math.Max(.01f,n.Y),n.Z/Math.Max(.01f,n.Y),p.Angle,s.Wind));
        }
        foreach(var ((kind,lod),data) in groups){
            var s=g.Palette[kind];
            string id=$"mega{s.Model}-{lod}";
            if(cache.Add(id))gpu.UploadOrUpdateMesh(id,lod==0?Botany.Model(s.Model,0):Botany.CrownModel(s.Model,lod));
            foreach(var batch in data.Chunk(512))
                yield return new SceneRenderable{EntityId=id,MeshId=id,Plants=batch,Material=new(){BaseColor=Colors[s.Model/4],IsCheckerboard=false,Roughness=.76f,CastShadows=s.Shadows&&lod<=maxShadowLod}};
        }
    }

    public static List<Plant> Scatter(Grove g,TerrainData t,Vector3? center,bool erase,bool preview,TerrainPaintMask? mask=null){
        var h=t.Heightmap;
        float r=g.Radius;
        var candidates=new List<Plant>();
        bool Inside(float x,float z)=>center is not {} v || (v.X-x)*(v.X-x)+(v.Z-z)*(v.Z-z)<=r*r;
        if(erase){
            var rand=new Random(g.Seed);
            if(!preview)g.Items.RemoveAll(p=>p.Terrain==t.EntityId&&Inside(p.X,p.Z)&&(!g.SelectedOnly||g.Palette[p.Kind].Selected)&&rand.NextDouble()<g.Strength);
            return candidates;
        }
        var choices=g.Palette.Select((s,i)=>(s,i,w:s.Density*s.Weight)).Where(a=>a.s.Selected&&a.w>0).ToArray();
        float total=choices.Sum(a=>a.w);
        if(total<=0||g.Density<=0)return candidates;
        float step=MathF.Sqrt(100/g.Density);
        float x0=h.WorldOffset.X-h.HalfWidth,z0=h.WorldOffset.Z-h.HalfLength;
        float x1=x0+h.WidthMeters,z1=z0+h.LengthMeters;
        if(center is {} b){x0=Math.Max(x0,b.X-r);x1=Math.Min(x1,b.X+r);z0=Math.Max(z0,b.Z-r);z1=Math.Min(z1,b.Z+r);}
        if((x1-x0)*(z1-z0)/step/step>2000000)throw new InvalidOperationException("Reduza a densidade para esta área.");
        float cell=Math.Max(.1f,Math.Max(g.Gap,g.Palette.Max(a=>a.Gap)));
        var grid=new Dictionary<(int,int),List<Plant>>();
        int Key(float x)=>(int)MathF.Floor(x/cell);
        void Add(Plant p){
            var k=(Key(p.X),Key(p.Z));
            if(!grid.TryGetValue(k,out var bucket))grid[k]=bucket=[];
            bucket.Add(p);
        }
        foreach(var p in g.Items)if(p.Terrain==t.EntityId&&p.X>=x0-cell&&p.X<=x1+cell&&p.Z>=z0-cell&&p.Z<=z1+cell)Add(p);
        for(int i=(int)MathF.Floor(x0/step);i*step<x1;i++)
        for(int j=(int)MathF.Floor(z0/step);j*step<z1;j++){
            var rng=new Random(unchecked(i*73856093 ^ j*19349663 ^ g.Seed ^ (i<0?1471:0)));
            float x=(i+rng.NextSingle())*step,z=(j+rng.NextSingle())*step;
            if(x<x0||x>x1||z<z0||z>z1||!Inside(x,z))continue;
            float roll=rng.NextSingle()*total;
            var a=choices[^1];
            foreach(var option in choices)if((roll-=option.w)<=0){a=option;break;}
            var s=a.s;
            float y=h.SampleHeight(x,z);
            if(y<s.Low||y>s.High||h.SampleSlopeDegrees(x,z)>Math.Min(g.Slope,s.Slope))continue;
            if(mask!=null){
                int n=mask.Resolution-1;
                int index=(int)Math.Clamp(((z-h.WorldOffset.Z)/h.LengthMeters+.5f)*n,0,n)*(n+1)+(int)Math.Clamp(((x-h.WorldOffset.X)/h.WidthMeters+.5f)*n,0,n);
                float w=0;
                for(int l=0;l<mask.Layers.Count;l++)if(mask.Layers[l].CategoryKey==g.Mask)w+=mask.Weights[l][index];
                if(rng.NextSingle()>=w)continue;
            }
            bool blocked=false;
            for(int u=Key(x)-1;u<=Key(x)+1&&!blocked;u++)
            for(int v=Key(z)-1;v<=Key(z)+1;v++)
            if(grid.TryGetValue((u,v),out var near))foreach(var p in near){
                float d=Math.Max(.05f,Math.Max(g.Gap,Math.Max(s.Gap,g.Palette[p.Kind].Gap)));
                if((x-p.X)*(x-p.X)+(z-p.Z)*(z-p.Z)<d*d){blocked=true;break;}
            }
            if(blocked)continue;
            float scale=(g.Min+(g.Max-g.Min)*rng.NextSingle())*(s.Min+(s.Max-s.Min)*rng.NextSingle());
            var plant=new Plant(a.i,x,z,scale,g.Rotate?rng.NextSingle()*MathF.Tau:0,g.Align,t.EntityId);
            Add(plant); candidates.Add(plant);
            if(preview&&candidates.Count>=128)return candidates;
        }
        if(!preview)g.Items.AddRange(candidates);
        return candidates;
    }
}
public sealed partial class EditorEngineController
{
    readonly HashSet<string> _floraMeshes=[];
    bool _floraOn,_erase,_stroke;
    Vector3? _cursor, _lastStamp;
    List<Plant> _dots=[];
    object Flora(JsonElement p){
        lock(_sceneLock){
            var scene=CurrentSceneLocked??throw new InvalidOperationException("Abra um projeto.");
            var g=scene.Grove;
            string? op=p.GetProperty("op").GetString();
            if(op=="open")_floraOn=true;
            if(op=="import"){
                var folder=Path.Combine(GetActiveOrValidationProjectDir(),"Assets","Vegetation");
                if(!Directory.Exists(folder))throw new InvalidOperationException("Instale um perfil de Vegetação na loja.");
                foreach(var file in Directory.EnumerateFiles(folder,"flora.mega.*.flora.json")){
                    var s=JsonSerializer.Deserialize<Species>(File.ReadAllText(file),EngineJsonOptions.Default);
                    if(s is {Model:>=0 and <Botany.Count}&&!g.Palette.Any(a=>a.Name==s.Name+" · projeto")){
                        s.Name+=" · projeto";g.Palette.Add(s);MarkDirtyLocked();
                    }
                }
            }
            if(op=="close"){_floraOn=false;_cursor=null;_stroke=false;}
            if(op=="config"){
                var config=p.GetProperty("config").Deserialize<Grove>(EngineJsonOptions.Default)!;
                if(config.Palette.Count<g.Palette.Count||config.Palette.Any(s=>s.Model<0||s.Model>=Botany.Count))throw new InvalidOperationException();
                config.Items=g.Items; scene.Grove=g=config;
                _erase=p.GetProperty("erase").GetBoolean();
                MarkDirtyLocked();
            }
            var t=ActivePaintTerrain();
            if(op is "clear" or "spread"){
                if(t==null)throw new InvalidOperationException("Crie ou selecione um terreno.");
                PushUndoSnapshotLocked(coalesce:false);
                var old=g.Items;
                g.Items=old.Where(v=>v.Terrain!=t.EntityId).ToList();
                try{if(op=="spread")Forest.Scatter(g,t,null,false,false,Mask(t,g));}
                catch{g.Items=old;throw;}
                MarkDirtyLocked();
            }
            if(op!="status")_overlaysDirty=true;
            return new {active=_floraOn,erase=_erase,count=g.Items.Count,radius=g.Radius,terrain=t!=null,config=op is "open" or "import"?new Grove{Palette=g.Palette,Radius=g.Radius,Density=g.Density,Min=g.Min,Max=g.Max,Seed=g.Seed,Rotate=g.Rotate,Align=g.Align,Strength=g.Strength,Slope=g.Slope,Gap=g.Gap,SelectedOnly=g.SelectedOnly,Mask=g.Mask}:null};
        }
    }
    TerrainPaintMask? Mask(TerrainData t,Grove g)=>g.Mask=="all"?null:_terrainEditor.GetOrCreatePaintMask(t,GetActiveOrValidationProjectDir());
    public bool FloraKey(bool exit,float delta=0){
        lock(_sceneLock){
            if(!_floraOn||CurrentSceneLocked is not {} scene)return false;
            if(exit){_floraOn=false;_cursor=null;_stroke=false;}
            else{scene.Grove.Radius=Math.Clamp(scene.Grove.Radius+Math.Sign(delta),.5f,80);MarkDirtyLocked();}
            _overlaysDirty=true;return true;
        }
    }
    bool FloraPointer(float x,float y,bool paint,bool start){
        var g=CurrentSceneLocked!.Grove;
        if(start){_stroke=true;_lastStamp=null;PushUndoSnapshotLocked(coalesce:false);}
        _overlaysDirty=true;
        ViewportGizmoController.BuildRayFromScreen(x,y,_lastViewportW,_lastViewportH,_camera.GetViewMatrix(),_camera.GetProjectionMatrix((float)_lastViewportW/_lastViewportH),_camera.Position,out var ro,out var rd);
        if(ActivePaintTerrain() is not {} t||!TerrainRaycaster.RaycastTerrain(t,ro,rd,60000,out var hit,out _)){_cursor=_lastStamp=null;return true;}
        _cursor=hit;
        bool erase=_erase||_inputState.IsKeyDown(Engine.Input.EngineKey.Control);
        var mask=Mask(t,g);
        if(_stroke&&paint){
            var from=_lastStamp??hit;
            float length=Vector3.Distance(from,hit);
            if(_lastStamp!=null&&length<g.Radius*.15f)return true;
            int count=Math.Clamp((int)Math.Ceiling(length/Math.Max(.1f,g.Radius*.4f)),1,256);
            for(int i=1;i<=count;i++)Forest.Scatter(g,t,Vector3.Lerp(from,hit,(float)i/count),erase,false,mask);
            _lastStamp=hit;MarkDirtyLocked();
        }
        _dots=Forest.Scatter(g,t,hit,erase,true,mask);
        return true;
    }
    void DrawBrush(List<EditorOverlayLineVertex> lines){
        if(!_floraOn||_cursor is not {} p||ActivePaintTerrain() is not {} t)return;
        float r=CurrentSceneLocked!.Grove.Radius;
        void Point(float x,float z)=>lines.Add(new(){Position=new(x,t.Heightmap.SampleHeight(x,z)+.06f,z),Color=_erase?new(1,.24f,.15f,1):new(.2f,1,.68f,1)});
        for(int i=0;i<96;i++)for(int j=i;j<=i+1;j++)Point(p.X+r*MathF.Cos(j*MathF.Tau/96),p.Z+r*MathF.Sin(j*MathF.Tau/96));
        void Cross(float x,float z,float d){Point(x-d,z);Point(x+d,z);Point(x,z-d);Point(x,z+d);}
        Cross(p.X,p.Z,r*.06f);
        foreach(var q in _dots)Cross(q.X,q.Z,r*.014f);
    }
}
