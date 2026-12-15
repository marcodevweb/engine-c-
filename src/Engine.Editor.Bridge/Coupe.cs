using System.Numerics;
using Engine.Core;
using Engine.Graphics;
using Engine.Terrain;
using Engine.Scene;
using Engine.Input;
namespace Engine.Editor.Bridge;

public sealed class Coupe
{
    public bool SerraDeck;
    bool OnDeck(float x,float z)=>SerraDeck && Math.Abs(x)<=12 && z>=-440 && z<=140;
    public float Ground(TerrainHeightmap h,float x,float z)=>OnDeck(x,z)?0:h.SampleHeight(x,z);
    public const float Mass=1730, Wheelbase=2.45f;
    public VehiclePhysicsConfig Config { get; set; } = VehiclePhysicsConfig.Porsche911Default();
    public Func<float, float, float>? SampleSurfaceGrip { get; set; }
    public Vector3 Position;
    public float Speed,Side,Yaw,Steer,SteerLeft,SteerRight,Roll,Pitch,Rpm=850,Spin,Clock;
    float vy,pitchRate,rollRate,yawRate,accumulator,reverseDelay,ax,ay;
    Vector3 prevPosition;
    float prevYaw,prevPitch,prevRoll;
    readonly float[] prevTravel=new float[4];
    float interpAlpha=1f;
    public bool Brake,Lamps=true;
    public int Signal,Gear=1;
    public bool Flash=>Clock%0.78f<.39f;
    public bool IsFlipped=>Math.Abs(Roll)>.65f||Math.Abs(Pitch)>.72f;
    public Vector3 Forward=>new(-MathF.Sin(Yaw),0,-MathF.Cos(Yaw));
    public Vector3 Right=>new(MathF.Cos(Yaw),0,-MathF.Sin(Yaw));
    public readonly float[] Travel=new float[4];
    public Vector3 RenderPosition => initialized ? Vector3.Lerp(prevPosition, Position, interpAlpha) : Position;
    public float RenderYaw => initialized ? prevYaw + MathF.IEEERemainder(Yaw - prevYaw, MathF.Tau) * interpAlpha : Yaw;
    public Vector3 RenderForward => new(-MathF.Sin(RenderYaw), 0, -MathF.Cos(RenderYaw));
    public Vector3 RenderRight => new(MathF.Cos(RenderYaw), 0, -MathF.Sin(RenderYaw));
    public Matrix4x4 Body=>Matrix4x4.CreateRotationZ(Roll)*Matrix4x4.CreateRotationX(Pitch)*Matrix4x4.CreateRotationY(Yaw)*Matrix4x4.CreateTranslation(Position);
    public Matrix4x4 InterpolatedBody{
        get{
            if(!initialized)return Body;
            var pos=RenderPosition;
            float r=float.Lerp(prevRoll,Roll,interpAlpha),p=float.Lerp(prevPitch,Pitch,interpAlpha),y=RenderYaw;
            return Matrix4x4.CreateRotationZ(r)*Matrix4x4.CreateRotationX(p)*Matrix4x4.CreateRotationY(y)*Matrix4x4.CreateTranslation(pos);
        }
    }
    public static Vector3 Hub(int i)=>new((i%2==0?-1:1)*(i<2?.791f:.794f),i<2?.34f:.36f,i<2?-1.225f:1.225f);
    public void ResetUpright(TerrainHeightmap h){
        Pitch=Roll=pitchRate=rollRate=vy=Speed=Side=yawRate=0;
        Position.Y=Ground(h,Position.X,Position.Z)+.12f;
        prevPosition=Position;prevPitch=prevRoll=0;prevYaw=Yaw;
        initialized=false;
    }
    public void ResolveImpact(Vector3 normal,float penetration,float restitution=.22f){
        if(normal.LengthSquared()<1e-5f||!float.IsFinite(penetration))return;
        var n=Vector3.Normalize(normal);
        Position+=n*Math.Clamp(penetration,0f,2f);
        var vel=Forward*Speed+Right*Side;
        float vn=Vector3.Dot(vel,n);
        if(vn<0){
            var impulse=-(1f+Math.Clamp(restitution,0f,.6f))*vn*n;
            vel+=impulse*.9f;
            float nextSpeed=Vector3.Dot(vel,Forward);
            float nextSide=Vector3.Dot(vel,Right);
            float impactMag=Math.Clamp(-vn,0f,40f);
            float cross=Forward.X*n.Z-Forward.Z*n.X;
            yawRate=Math.Clamp(yawRate+cross*impactMag*.28f,-6f,6f);
            pitchRate=Math.Clamp(pitchRate+Math.Sign(Vector3.Dot(n,Forward))*impactMag*.08f,-4f,4f);
            rollRate=Math.Clamp(rollRate-cross*impactMag*.08f,-4f,4f);
            Speed=float.IsFinite(nextSpeed)?Math.Clamp(nextSpeed,-60f,95f):0f;
            Side=float.IsFinite(nextSide)?Math.Clamp(nextSide,-40f,40f):0f;
        }
        prevPosition=Position;prevYaw=Yaw;
    }
    public void Update(float dt,TerrainHeightmap h,bool gas,bool stop,int turn,bool hand,bool sport=false){
        accumulator+=Math.Clamp(dt,0,.2f);
        const float step=1f/120;
        while(accumulator>=step){
            prevPosition=Position;prevYaw=Yaw;prevPitch=Pitch;prevRoll=Roll;
            for(int k=0;k<4;k++)prevTravel[k]=Travel[k];
            Step(step,h,gas,stop,turn,hand,sport);
            accumulator-=step;
        }
        interpAlpha=initialized?Math.Clamp(accumulator/step,0f,1f):1f;
    }
    readonly float[] road=new float[4], roadVelocity=new float[4];
    // Preview the road in the direction of travel; ease off before sharp crests.
    float RoughRoadBrake(TerrainHeightmap h,float u){
        if(u<6||Speed<0)return 0;
        var dir=Forward;
        float Height(float d)=>Ground(h,Position.X+dir.X*d,Position.Z+dir.Z*d);
        float a=Height(-3),b=Height(0),decel=0;
        for(float d=0;d<u*1.4f;d+=3){
            float c=Height(d+3);
            float curvature=Math.Abs(c+b*(-2)+a)/9;
            float allowedSq=3.8f/Math.Max(.0001f,curvature)+2*3*d;
            decel=Math.Max(decel,(u*u-allowedSq)/(2*Math.Max(4,d)));
            a=b;b=c;
        }
        return Math.Clamp(decel,0,5.5f);
    }
    bool initialized;
    float throttle,brakePressure,roadControl;
    static readonly float[] gearRatio=[3.91f,2.29f,1.65f,1.30f,1.08f,.88f,.72f,.59f];
    void Step(float dt,TerrainHeightmap h,bool gas,bool stop,int turn,bool hand,bool sport){
        Clock+=dt;
        float u=Math.Abs(Speed);
        reverseDelay=stop&&!gas&&u<.15f?reverseDelay+dt:0;
        int drive=gas&&!stop&&Speed>=-.1f?1:stop&&!gas&&(Speed<-.1f||reverseDelay>.38f)?-1:0;
        bool service=stop&&drive==0||gas&&Speed<-.1f;
        Brake=hand||service;
        throttle+=Math.Clamp((drive==0?0:1)-throttle,-dt*9,dt*4);
        float mass = Math.Max(400f, Config.Mass);
        float wheelbase = Math.Max(1.2f, Config.Wheelbase);
        // Limit steering lock by lateral acceleration and progressively centre keyboard input.
        float targetSteer=turn*(Config.MaxSteerAngle/(1+.019f*u*u)+.016f/(1+.001f*u*u));
        Steer+=(targetSteer-Steer)*(1-MathF.Exp(-dt*(turn==0?9:5.5f)));
        if(Math.Abs(Steer)>1e-4f){
            float halfTrack=Config.TrackWidth*.5f*Config.AckermannFactor;
            float r=wheelbase/MathF.Tan(Math.Abs(Steer));
            float inner=MathF.Atan2(wheelbase,Math.Max(.4f,r-halfTrack));
            float outer=MathF.Atan2(wheelbase,r+halfTrack);
            float s=Math.Sign(Steer);
            SteerLeft=s*(s<0?inner:outer);
            SteerRight=s*(s>0?inner:outer);
        }else{SteerLeft=SteerRight=0;}
        float total=0,tx=0,tz=0,frontLoad=0;
        if(!initialized){
            var n=(OnDeck(Position.X,Position.Z)?Vector3.UnitY:h.SampleNormal(Position.X,Position.Z));
            Pitch=MathF.Atan2(-Vector3.Dot(n,Forward),n.Y);
            Roll=MathF.Atan2(-Vector3.Dot(n,Right),n.Y);
        }
        for(int i=0;i<4;i++){
            var hub=Hub(i);
            var point=Position+Right*hub.X-Forward*hub.Z;
            float ground=Ground(h,point.X,point.Z);
            float deflection=ground-(point.Y+Roll*hub.X-Pitch*hub.Z);
            Travel[i]=Math.Clamp(deflection,-Config.MaxDroop,Config.MaxCompression);
            float rawSpeed=initialized?Math.Clamp((ground-road[i])/dt,-24,24):0;
            float roadSpeed=roadVelocity[i]+=(rawSpeed-roadVelocity[i])*.36f;

            road[i]=ground;
            float damper=vy-roadSpeed+rollRate*hub.X-pitchRate*hub.Z;
            // Digressive high-speed damping limits kick on sharp terrain edges.
            float damping=(damper>0?Config.CompressionDamping:Config.ReboundDamping)*damper/(1+.48f*Math.Abs(damper));
            float force=deflection<-Config.MaxDroop?0:Math.Clamp(mass*9.81f*.25f+Config.SpringStiffness*deflection-damping+Math.Max(0,deflection-.11f)*48000,0,14000);
            total+=force;tx-=force*hub.Z;tz+=force*hub.X;
            if(i<2)frontLoad+=force;
        }
        initialized=true;
        vy+=(total/mass-9.81f)*dt;
        Position.Y+=vy*dt;
        pitchRate+=(tx-1800*pitchRate+mass*ax*Config.CenterOfGravityHeight)*dt/Config.PitchInertia;
        rollRate+=(tz-900*rollRate-mass*ay*Config.CenterOfGravityHeight)*dt/Config.RollInertia;
        Pitch=Math.Clamp(Pitch+pitchRate*dt,-.8f,.8f);
        Roll=Math.Clamp(Roll+rollRate*dt,-.7f,.7f);
        float traction=Math.Clamp(total/(mass*9.81f),0,1.25f);
        var normal=(OnDeck(Position.X,Position.Z)?Vector3.UnitY:h.SampleNormal(Position.X,Position.Z));
        float slope=Vector3.Dot(normal,Forward)*normal.Y*9.81f;
        float power=drive==1?Math.Min(9.2f,Config.MaxPowerWatts/(mass*Math.Max(1,u))):drive==-1&&u<12?-4:0;
        // Progressive keyboard pedal. Shift requests full engine torque or emergency braking.
        if(!sport&&drive==1)power=Math.Min(power,Math.Max(2.44f,5.95f-.16f*u));
        brakePressure+=Math.Clamp((service?(sport?.96f:.20f):0)-brakePressure,-dt*5,dt*3);
        float drag=.43f*u*u/mass+traction*(.14f+(drive==0?.42f:0));
        float old=Speed;
        float frontSlip=MathF.Atan2(Side+yawRate*1.225f,Math.Max(3,u))-Steer*Math.Clamp(Speed/3,-1,1);
        float rearSlip=MathF.Atan2(Side-yawRate*1.225f,Math.Max(3,u));
        float surfaceGrip=OnDeck(Position.X,Position.Z)?1.05f:Math.Clamp(SampleSurfaceGrip?.Invoke(Position.X,Position.Z)??1f,.35f,1.35f);
        // Shared friction budget for braking, AWD torque and lateral cornering.
        float frontLimit=Math.Min(frontLoad*Config.FrontGrip*surfaceGrip,mass*9*surfaceGrip);
        float rearLimit=Math.Min((total-frontLoad)*Config.RearGrip*surfaceGrip,mass*9*surfaceGrip);
        float effort=power*throttle*mass;
        if(!sport&&!hand&&!service&&traction>.1f){
            float control=roadControl+=Math.Clamp(RoughRoadBrake(h,u)-roadControl,-dt*8,dt*18);
            if(control>0){
                effort=effort*Math.Max(0,1-control*.75f)-mass*control;
                Brake|=effort<0;
            }
        }
        else roadControl=0;
        float sign=Math.Sign(Speed);
        float fxF=service?-sign*frontLimit*brakePressure:Math.Clamp(effort*Config.AwdFrontBias,-frontLimit,frontLimit);
        float fxR=hand?-sign*rearLimit*.99f:service?-sign*rearLimit*brakePressure:Math.Clamp(effort*(1f-Config.AwdFrontBias),-rearLimit,rearLimit);
        static float Lateral(float slip,float stiffness,float limit,float fx){
            float capacity=MathF.Sqrt(Math.Max(0,limit*limit-fx*fx));
            return capacity<1?0:-capacity*MathF.Tanh(stiffness*slip/capacity);
        }
        float frontF=Lateral(frontSlip,Config.FrontCorneringStiffness*surfaceGrip,frontLimit,fxF);
        float rearF=Lateral(rearSlip,Config.RearCorneringStiffness*surfaceGrip,rearLimit,fxR);
        ay=(frontF+rearF)/mass;
        float lateralSlope=Vector3.Dot(normal,Right)*normal.Y*9.81f*traction;
        float accel=(fxF+fxR-frontF*MathF.Sin(Steer))/mass+slope*traction+yawRate*Side;
        Speed+=dt*accel;
        Speed=MathF.CopySign(Math.Max(0,Math.Abs(Speed)-dt*drag),Speed);
        if(Brake&&sign*Speed<0)Speed=0;
        if(u<.12f&&drive==0&&traction>0&&(Brake||Math.Abs(slope)<.6f))Speed=0;
        ax=Math.Clamp((Speed-old)/dt-yawRate*Side-slope*traction,-14,14);
        float desired=Speed*MathF.Tan(Steer)/wheelbase;
        float yawLimit=10.5f/Math.Max(u,3);
        float correction=hand?0:(Math.Clamp(desired,-yawLimit,yawLimit)-yawRate)*Config.StabilityAssist*traction;
        yawRate+=dt*((frontF-rearF)*1.225f/Config.YawInertia-yawRate*.5f+correction);
        Side+=(ay-yawRate*Speed+lateralSlope)*dt;
        if(u<2&&traction>0){Side*=.92f;yawRate*=.9f;}
        // Static grip at rest prevents gravity from accumulating lateral creep on a bank.
        if(drive==0 && Math.Abs(Speed)<.12f && Math.Abs(Side)<.22f && traction>.4f
            && normal.Y>.86f && (Brake || Math.Abs(slope)<.6f)){
            Speed=Side=yawRate=0;
        }
        Yaw-=yawRate*dt;
        Position+=(Forward*Speed+Right*Side)*dt;
        float bx=Math.Max(0,h.HalfWidth-3),bz=Math.Max(0,h.HalfLength-3);
        var local=Position-h.WorldOffset;
        if(Math.Abs(local.X)>bx||Math.Abs(local.Z)>bz){
            Position.X=h.WorldOffset.X+Math.Clamp(local.X,-bx,bx);
            Position.Z=h.WorldOffset.Z+Math.Clamp(local.Z,-bz,bz);
            Speed=Side=yawRate=0;
        }
        Spin-=Speed*dt/.35f;
        if(Speed<-.1f)Gear=-1;
        else {
            Gear=Math.Max(1,Gear);
            float rpm=u*85*gearRatio[Gear-1];
            if(rpm>(sport?6900:5100)&&Gear<8)Gear++;
            else if(Gear>1&&rpm<(gas&&sport?3550:2100))Gear--;
        }
        float coupled=u*85*(Gear<0?3.5f:gearRatio[Gear-1]);
        Rpm+=(Math.Clamp(Math.Max(850+throttle*1900,coupled),850,7300)-Rpm)*dt*10;
    }
    record Part(int Group,int Lamp,Vector3 Color,float Rough,float Metal,MeshData Mesh);
    List<Part>? parts;
    static List<Part> Read(string? root){
        var local=Path.Combine(root??"","Assets","Carros","Porsche 911 Turbo S.mesh");
        using var r=new BinaryReader(File.OpenRead(root!=null&&File.Exists(local)?local:Path.Combine(EnginePaths.RootDirectory,"Assets","Vehicles","911","coupe.mesh")));
        int count=r.ReadInt32();var list=new List<Part>();
        Vector3 V()=>new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        for(int j=0;j<count;j++){
            int group=r.ReadInt32(),lamp=r.ReadInt32();var color=V();float rough=r.ReadSingle(),metal=r.ReadSingle();
            var vertices=new VertexPositionNormalUv[r.ReadInt32()];var ix=new uint[r.ReadInt32()];
            Vector3 min=new(99),max=new(-99);
            for(int i=0;i<vertices.Length;i++){
                var p=V();var n=V();
                min=Vector3.Min(min,p);max=Vector3.Max(max,p);
                vertices[i]=new(p,n.LengthSquared()>.01f?n:Vector3.UnitY,Vector2.Zero);
            }
            r.BaseStream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(ix.AsSpan()));
            list.Add(new(group,lamp,color,rough,metal,new MeshData{Id="coupe911-"+j,Vertices=vertices,Indices=ix,BoundsMin=min,BoundsMax=max}));
        }
        return list;
    }
    public void Draw(IViewportRenderer gpu,List<SceneRenderable> list,RenderSettings rs,HashSet<string> cache,string? project=null){
        var body=InterpolatedBody;
        if(Lamps){
            rs.CarLightLeft=new(Vector3.Transform(new Vector3(-.69f,.69f,-1.86f),body),1);
            rs.CarLightRight=new(Vector3.Transform(new Vector3(.69f,.69f,-1.86f),body),1);
            rs.CarBeam=new(Vector3.Normalize(Vector3.TransformNormal(new(0,-.085f,-1),body)),1);
        }
        foreach(var p in parts??=Read(project)){
            var id=p.Mesh.Id;
            if(cache.Add(id))gpu.UploadOrUpdateMesh(id,p.Mesh);
            var world=body;
            if(p.Group!=0){
                int i=(p.Group-1)%4;var hub=Hub(i);
                float wheelTravel=initialized?float.Lerp(prevTravel[i],Travel[i],interpAlpha):Travel[i];
                float wheelSteer=i<2?-(i==0?SteerLeft:SteerRight):0;
                world=Matrix4x4.CreateTranslation(-hub)*Matrix4x4.CreateRotationX(p.Group>4?0:Spin)*
                    Matrix4x4.CreateRotationY(wheelSteer)*Matrix4x4.CreateTranslation(hub+Vector3.UnitY*wheelTravel)*body;
            }
            Vector3 emit=p.Lamp switch{
                1 when Lamps=>new(135,150,165),
                2=>new(Brake?95:Lamps?12:1,.04f,.01f),
                3 or 4 when Flash&&(Signal==2||Signal==(p.Lamp==3?-1:1))=>new(140,36,.25f),
                _=>default};
            list.Add(new SceneRenderable{EntityId="Porsche911",MeshId=id,WorldMatrix=world,Material=new(){
                IsCheckerboard=false,IsStatic=false,BaseColor=p.Color,Metallic=p.Metal,Roughness=Math.Clamp(p.Rough,.13f,.9f),EmissiveColor=emit}});
        }
    }
}
