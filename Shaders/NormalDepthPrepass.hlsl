// Engine C# - Normal & Roughness Prepass Shader (for SSAO, GTAO, SSGI)

cbuffer FrameCB : register(b0)
{
    row_major float4x4 gViewProj;
};

cbuffer ObjectCB : register(b1)
{
    row_major float4x4 gWorld;
    float4 gRoughnessPad; // x = roughness
    float4 gNormalMatrixRow0;
    float4 gNormalMatrixRow1;
    float4 gNormalMatrixRow2;
    float4 padPlants[8];
    float4 plants[512];
};

struct VSInput
{
    float3 Position   : POSITION;
    float3 Normal     : NORMAL;
    float2 TexCoord   : TEXCOORD0;
    float2 LightmapUv : TEXCOORD1;
    float4 Tangent    : TANGENT;
};

struct PSInput
{
    float2 canopy : TEXCOORD7;
    float2 maskUv : TEXCOORD6;
    float4 PositionH   : SV_POSITION;
    float3 WorldNormal : TEXCOORD0;
};

PSInput VSMain(VSInput input,uint iid:SV_InstanceID)
{
    PSInput output;
    output.canopy=gWorld._44<0 && input.TexCoord.y>=0 && input.LightmapUv.y<1.5 ? input.LightmapUv:float2(0,-1);
    output.maskUv=gWorld._44<0?input.TexCoord:float2(0,-1);
    float4 worldPos = mul(float4(input.Position, 1.0f), gWorld);
    if(gWorld._44 < 0){
        float4 p=plants[2*iid], q=plants[2*iid+1];
        float3 up=normalize(float3(q.x,1,q.y));
        float3 X=normalize(cross(up,float3(0,0,1))), Z=cross(X,up);
        float a=cos(q.z), b=sin(q.z);
        float3x3 basis=float3x3(X*a+Z*b,up,Z*a-X*b);
        float3 pos=mul(input.Position,basis)*p.w;
        pos.x+=sin(gWorld._14*1.8+p.x+0.6*p.z+pos.y)*pos.y*q.w*0.025;
        worldPos=float4(pos+p.xyz,1);
        input.Normal=mul(input.Normal,basis);
    }
    output.PositionH = mul(worldPos, gViewProj);
    float3x3 normalMat = float3x3(gNormalMatrixRow0.xyz, gNormalMatrixRow1.xyz, gNormalMatrixRow2.xyz);
    output.WorldNormal = normalize(mul(input.Normal, normalMat));
    return output;
}

float4 PSMain(PSInput input) : SV_TARGET
{
    float2 uv=input.maskUv; if(uv.y>=0 && uv.y<=1) clip(4*uv.y*(1-uv.y)-pow(abs(uv.x-.5),2)*3.75);
    if(input.canopy.y>=0){
        float3 bary=float3(input.canopy,1-input.canopy.x-input.canopy.y);
        float edge=dot(bary,bary);
        float2 cell=floor(input.canopy*15);
        float fleck=frac(52.982*frac(dot(cell,float2(.06711,.005837))));
        float detail=saturate(1-length(fwidth(input.canopy))*4);
        clip(.56-edge+detail*(fleck-.45)*.52);
    }
    float3 n = normalize(input.WorldNormal);
    return float4(n * 0.5f + 0.5f, gRoughnessPad.x);
}
