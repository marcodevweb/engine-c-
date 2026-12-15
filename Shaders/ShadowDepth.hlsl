// Engine C# - Cascaded Shadow Map Depth-Only Shader

cbuffer ShadowFrameCB : register(b0)
{
    row_major float4x4 gLightViewProj;
    float3 gLightDir;
    float  gNormalBias;
};

cbuffer ObjectCB : register(b1)
{
    row_major float4x4 gWorld;
    float4 gNormalMatrixRow0;
    float4 gNormalMatrixRow1;
    float4 gNormalMatrixRow2;
    float4 padPlants[9];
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

float4 VSMain(VSInput input,uint iid:SV_InstanceID) : SV_POSITION
{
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
    float3x3 normalMat = float3x3(gNormalMatrixRow0.xyz, gNormalMatrixRow1.xyz, gNormalMatrixRow2.xyz);
    float3 worldNormal = normalize(mul(input.Normal, normalMat));
    float NdotL = saturate(dot(worldNormal, -gLightDir));
    float normalOffset = gNormalBias * (1.0f - NdotL * 0.5f);
    worldPos.xyz += worldNormal * normalOffset;
    return mul(worldPos, gLightViewProj);
}

