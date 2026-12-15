using System.Numerics;
namespace Engine.Editor.Bridge;
public sealed partial class Serra
{
    static void Hercilio(Batch[] b)
    {
        var iron=b[2];var concrete=b[1];var dark=b[8];
        const int mid=-150;
        b[9].Quad(new(-1100,-31,500),new(1100,-31,500),new(1100,-31,-800),new(-1100,-31,-800));
        dark.Beam(new(0,-.57f,140),new(0,-.57f,-440),24,1.1f);
        int[] signs=[-1,1];
        foreach(int j in signs){
            Vector3 P(float y,float z)=>new(j*10.75f,y,z);
            foreach(int z in new[]{-320,20}){
                concrete.Beam(P(-68,z),P(-26,z),6,6);
                iron.Beam(P(-26,z),P(0,z),2,2.4f);
                iron.Beam(P(0,z),new(j*8,49,z),1.25f,2);
                if(j<0)continue;
                for(int k=-3;k<=4;k++){
                    float y=k*10, w=10.75f-Math.Max(y,0)*.056f;
                    if(k==0)continue;
                    float next=y+10,v=w-(k>0?.56f:0);
                    iron.Beam(new(-w,y,z),new(w,y,z),1,.63f);
                    foreach(int side in signs)iron.Beam(new(side*w,y,z),new(-side*v,next,z),.54f,.44f);
                    dark.Beam(new(0,y+4.97f,z-.36f),new(0,y+4.97f,z+.36f),1.3f,1.3f);
                }
                foreach(int y in new[]{9,49}){
                    iron.Beam(new(-9,y,z),new(9,y,z),1.55f,.48f);
                    for(int x=-8;x<=8;x+=2)iron.Beam(new(x,y,z),new(x,y-1.7f,z),.4f,1);
                    iron.Beam(new(-9,y-1.7f,z),new(9,y-1.7f,z),1.35f,.36f);
                }
            }
            Vector3 Cable(int d){
                float t=Math.Abs(d)/170f;
                float y=t<=1?7+42*t*t:49-(Math.Abs(d)-170)*.4f;
                return new(j*(10.75f-2.75f*Math.Min(t,1)),y,mid+d);
            }
            for(int d=-290;d<290;d+=10){
                int z=mid+d;bool span=d>=-170&&d<170;
                var a=Cable(d);var c=Cable(d+10);
                iron.Beam(a,c,.43f,.38f);
                dark.Beam(a,Vector3.Lerp(a,c,.075f),.65f,.59f);
                iron.Beam(a,P(.2f,z),.095f,.095f);
                float y=span?6.2f:-6;
                dark.Beam(P(y,z),P(y,z+10),.46f,.52f);
                dark.Beam(P(y,z),P(0,z+5),.31f,.29f);
                dark.Beam(P(0,z+5),P(y,z+10),.31f,.29f);
                if(span){
                    iron.Beam(P(y,z),new(0,6.9f,z),.29f,.33f);
                    iron.Beam(P(y,z),P(0,z),.29f,.28f);
                }else if(d%40==0){
                    dark.Beam(P(-58,z),P(0,z),1.16f,1.16f);
                    dark.Beam(P(-30,z),new(-j*10.75f,-6,z),.36f,.36f);
                }
                iron.Beam(new(j*11.94f,1.29f,z),new(j*11.94f,1.29f,z+10),.1f,.1f);
                for(int k=0;k<20;k++)iron.Beam(new(j*11.94f,.1f,z+.5f*k),new(j*11.94f,1.29f,z+.5f*k),.036f,.036f);
                if(d%30==0){
                    iron.Beam(P(.15f,z+2),P(8,z+2),.14f,.14f);
                    iron.Beam(P(8,z+2),new(j*8,8.42f,z+2),.1f,.14f);
                    b[5].Beam(new(j*8,8.37f,z+2),new(j*7,8.37f,z+2),.38f,.15f);
                }
            }
        }
        var rand=new Random(583);
        foreach(int side in signs)for(int i=0;i<95;i++){
            float x=side*(124+29*(i%24)),z=mid+(i%2==0?1:-1)*(313+39*(i/24)+rand.Next(18));
            float top=rand.Next(60,106),w=rand.Next(13,22);
            concrete.Beam(new(x,-36,z),new(x,top,z),w,w);
            foreach(int face in signs)for(float y=1;y<top-1;y+=3.3f)
                dark.Beam(new(x-w*.43f,y,z-face*w*.504f),new(x+w*.43f,y,z-face*w*.504f),.21f,1.57f);
        }
    }
}
