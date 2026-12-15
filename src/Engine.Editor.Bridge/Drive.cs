using Engine.Graphics;
using Engine.Scene;
using Engine.Input;
using Engine.Terrain;
using System.Numerics;
namespace Engine.Editor.Bridge;

public sealed partial class EditorEngineController
{
    Coupe? car;
    CarPose? pose;
    MotorAudio? audio;
    int viewMode;
    public bool Driving{get;private set;}
    public object DriveStatus()=>new {driving=Driving,speed=(int)MathF.Round(Math.Abs(car?.Speed??0)*3.6f),rpm=(int)(car?.Rpm??0),gear=car?.Gear,lights=car?.Lamps,signal=car?.Signal,brake=car?.Brake};
    void StopCar(){
        Driving=false;car=null;pose=null;audio?.Dispose();audio=null;
    }
    void LoadCar(CarPose p,TerrainHeightmap h){
        if(pose==p&&car!=null)return;
        StopCar();pose=p;
        TerrainPaintMask? paintMask=null;
        if(_terrainEditor.TryGetTerrainData(p.TerrainId) is {} td)
            paintMask=_terrainEditor.GetOrCreatePaintMask(td,GetActiveOrValidationProjectDir());
        car=new Coupe{
            SerraDeck=CurrentSceneLocked?.SerraRoad==true,
            Yaw=p.Yaw,
            SampleSurfaceGrip=(wx,wz)=>SampleSurfaceGripAt(paintMask,h,wx,wz)
        };
        car.Position=new(p.X,car.Ground(h,p.X,p.Z),p.Z);
        for(int i=0;i<6;i++)car.Update(.1f,h,false,false,0,true);
    }
    static float SampleSurfaceGripAt(TerrainPaintMask? mask,TerrainHeightmap h,float wx,float wz){
        if(mask==null||mask.Layers.Count==0||mask.Weights.Count==0)return 1f;
        int n=mask.Resolution-1;
        if(n<=0)return 1f;
        float u=((wx-h.WorldOffset.X)/Math.Max(1f,h.WidthMeters)+0.5f)*n;
        float v=((wz-h.WorldOffset.Z)/Math.Max(1f,h.LengthMeters)+0.5f)*n;
        int ix=Math.Clamp((int)u,0,n),iz=Math.Clamp((int)v,0,n);
        int idx=iz*(n+1)+ix;
        float bestW=0.15f;
        string? bestCat=null;
        int count=Math.Min(mask.Layers.Count,mask.Weights.Count);
        for(int l=0;l<count;l++){
            var arr=mask.Weights[l];
            if((uint)idx>=(uint)arr.Length)continue;
            float w=arr[idx];
            if(w>bestW){bestW=w;bestCat=mask.Layers[l].CategoryKey;}
        }
        return VehiclePhysicsConfig.SurfaceGripForCategory(bestCat);
    }
    void RenderCar(SceneDocument scene,List<SceneRenderable> list,RenderSettings rs){
        if(scene.Porsche911 is not {} p||_terrainEditor.TryGetTerrainData(p.TerrainId) is not {} t)return;
        LoadCar(p,t.Heightmap);
        car!.Draw(_renderer,list,rs,_floraMeshes,_activeProject?.ProjectDirectory);
    }
    Vector3 chaseDirection;
    float chaseY,lookY;
    bool resetChase;
    object PlaceCar(System.Text.Json.JsonElement payload){
        lock(_sceneLock){
            if(Driving||_activeProject==null||CurrentSceneLocked is not {} scene)
                throw new InvalidOperationException("Estacione antes de mover o Porsche.");
            float x=payload.GetProperty("x").GetSingle(),y=payload.GetProperty("y").GetSingle();
            if(x<0||y<0||x>1||y>1||_lastViewportW<1||_lastViewportH<1)throw new ArgumentException("Viewport inválido.");
            ViewportGizmoController.BuildRayFromScreen(x*_lastViewportW,y*_lastViewportH,_lastViewportW,_lastViewportH,
                _camera.GetViewMatrix(),_camera.GetProjectionMatrix((float)_lastViewportW/_lastViewportH),_camera.Position,out var ro,out var rd);
            float nearest=float.PositiveInfinity;
            CarPose? next=null;
            foreach(var e in scene.Entities){
                if(!e.Visible||e.Terrain==null||_terrainEditor.TryGetTerrainData(e.Id) is not {} t||
                    !TerrainRaycaster.RaycastTerrain(t,ro,rd,60000,out var hit,out _))continue;
                float d=Vector3.DistanceSquared(hit,ro);
                if(d>=nearest)continue;
                nearest=d;
                next=new(){TerrainId=e.Id,X=hit.X,Z=hit.Z,Yaw=MathF.Atan2(-_camera.Forward.X,-_camera.Forward.Z)};
            }
            if(next==null)throw new InvalidOperationException("Solte o carro sobre um terreno visível.");
            PushUndoSnapshotLocked(coalesce:false);
            scene.Porsche911=next;
            SyncRenderablesLocked();
            MarkDirtyLocked();
            return new {placed=true};
        }
    }
    public object ToggleDrive(){
        lock(_sceneLock){
            if(Driving){DriveKey("Escape");return DriveStatus();}
            var scene=CurrentSceneLocked??throw new InvalidOperationException("Abra uma cena.");
            var t=scene.Porsche911 is {} prev?_terrainEditor.TryGetTerrainData(prev.TerrainId):null;
            t??=ActivePaintTerrain()??throw new InvalidOperationException("Selecione um terreno para dirigir.");
            var h=t.Heightmap;
            if(scene.Porsche911?.TerrainId!=t.EntityId){
                var center=_camera.Position+_camera.Forward*9;
                float x=Math.Clamp(center.X-h.WorldOffset.X,-h.HalfWidth+4,h.HalfWidth-4)+h.WorldOffset.X;
                float z=Math.Clamp(center.Z-h.WorldOffset.Z,-h.HalfLength+4,h.HalfLength-4)+h.WorldOffset.Z;
                for(int i=0;i<200;i++){
                    float a=i*2.4f,r=3*MathF.Sqrt(i);
                    float u=x+r*MathF.Cos(a),v=z+r*MathF.Sin(a);
                    if(Math.Abs(u-h.WorldOffset.X)>h.HalfWidth-4||Math.Abs(v-h.WorldOffset.Z)>h.HalfLength-4||h.SampleSlopeDegrees(u,v)>9)continue;
                    x=u;z=v;break;
                }
                scene.Porsche911=new(){TerrainId=t.EntityId,X=x,Z=z,Yaw=MathF.Atan2(-_camera.Forward.X,-_camera.Forward.Z)};
            }
            LoadCar(scene.Porsche911,h);
            FloraKey(true);
            _terrainEditor.SetMode(LandscapeEditorMode.Select,scene,GetActiveOrValidationProjectDir());
            resetChase=true;chaseDirection=car!.Forward;Driving=true;viewMode=0;audio=new MotorAudio();_overlaysDirty=true;
            if(_activeProject!=null)MarkDirtyLocked();
            return DriveStatus();
        }
    }
    public void DriveKey(string key){
        lock(_sceneLock){
            if(!Driving||car==null)return;
            switch(key){
                case "Escape":
                    Driving=false;audio?.Dispose();audio=null;car.Speed=car.Side=0;
                    car.Brake=false;car.Signal=0;_overlaysDirty=true;
                    if(_activeProject!=null)MarkDirtyLocked();break;
                case "H":car.Lamps=!car.Lamps;break;
                case "V":resetChase=true;viewMode=(viewMode+1)%3;break;
                case "R":
                    if(pose!=null&&_terrainEditor.TryGetTerrainData(pose.TerrainId) is {} rt)car.ResetUpright(rt.Heightmap);
                    else car=new Coupe{Position=car.Position,Yaw=car.Yaw,SerraDeck=car.SerraDeck,SampleSurfaceGrip=car.SampleSurfaceGrip};
                    break;
                case "Z":case "X":case "C":
                    int code=key=="Z"?-1:key=="C"?1:2;car.Signal=car.Signal==code?0:code;break;
            }
        }
    }
    bool DriveFrame(float dt,int w,int h){
        if(!Driving)return false;
        if(car==null||pose==null||CurrentSceneLocked?.Porsche911!=pose||_terrainEditor.TryGetTerrainData(pose.TerrainId) is not {} t){StopCar();return false;}
        bool K(EngineKey k)=>_inputState.IsKeyDown(k);
        var hm=t.Heightmap;
        _terrainEditor.MarkNewRenderFrame();
        var old=car.Position;
        car.Update(dt,hm,K(EngineKey.W),K(EngineKey.S),(K(EngineKey.D)?1:0)-(K(EngineKey.A)?1:0),K(EngineKey.Space),K(EngineKey.Shift));
        foreach(var e in CurrentSceneLocked.Entities){
            if(!e.Visible||e.Primitive==null)continue;
            var d=car.Position-e.Transform.Position;
            var size=Vector3.Abs(e.Transform.Scale)*.5f;
            float penX=size.X+1f-Math.Abs(d.X);
            float penZ=size.Z+1f-Math.Abs(d.Z);
            float penY=size.Y+.6f-Math.Abs(d.Y+.6f);
            if(penX>0&&penZ>0&&penY>0&&size.Y>.1f){
                Vector3 impactNormal=penX<penZ?new(d.X>=0?1f:-1f,0f,0f):new(0f,0f,d.Z>=0?1f:-1f);
                car.ResolveImpact(impactNormal,Math.Min(penX,penZ));
            }
        }
        if(_activeProject!=null && (old.X!=car.Position.X||old.Z!=car.Position.Z||pose.Yaw!=car.Yaw))
            _hasUnsavedChanges=true;
        pose.X=car.Position.X;pose.Z=car.Position.Z;pose.Yaw=car.Yaw;
        if(audio!=null){audio.Rpm=car.Rpm;audio.Throttle=K(EngineKey.W)||K(EngineKey.S)&&car.Speed<0;}
        var f=car.RenderForward;
        var r=car.RenderRight;
        var carPos=car.RenderPosition;
        chaseDirection=Vector3.Normalize(Vector3.Lerp(chaseDirection,f,1-MathF.Exp(-dt*7)));
        var target=carPos+Vector3.UnitY*.82f;
        var eye=viewMode switch{
            1=>target+f*5.4f+r*3.2f+Vector3.UnitY*.8f,
            2=>target+f*1.15f+Vector3.UnitY*.47f,
            _=>target-chaseDirection*(5.55f+Math.Min(1,Math.Abs(car.Speed)*.025f))+Vector3.UnitY*1.5f};
        eye.Y=Math.Max(eye.Y,car.Ground(hm,eye.X,eye.Z)+.6f);
        if(viewMode==2)target=eye+f*10-Vector3.UnitY*.7f;
        if(viewMode==0){
            target+=f*1.2f;
            float rise=car.Ground(hm,target.X,target.Z)-car.Ground(hm,carPos.X,carPos.Z);
            target.Y+=Math.Clamp(rise,-.6f,.6f);
            float ground=car.Ground(hm,eye.X,eye.Z);
            chaseY=resetChase?eye.Y:float.Lerp(chaseY,Math.Max(eye.Y,ground+1.85f),1-MathF.Exp(-dt*7));
            lookY=resetChase?target.Y:float.Lerp(lookY,target.Y,1-MathF.Exp(-dt*9));
            resetChase=false;
            eye.Y=Math.Max(chaseY,ground+.8f);
            target.Y=lookY;
        }
        var dir=Vector3.Normalize(target-eye);
        _camera.Position=eye;_camera.YawDegrees=MathF.Atan2(dir.Z,dir.X)*180/MathF.PI;
        _camera.PitchDegrees=MathF.Asin(dir.Y)*180/MathF.PI;
        _renderer.SetCamera(_camera.GetViewMatrix(),_camera.GetProjectionMatrix((float)w/Math.Max(1,h)),eye);
        SyncRenderablesLocked();
        return true;
    }
}
