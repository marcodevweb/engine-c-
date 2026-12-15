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
        float t = gWorld._14;
        float phase = t * 1.8f + p.x * 0.13f + p.z * 0.17f + q.z;
        float swayH = max(pos.y, 0.0f);
        float trunkWave = sin(phase + pos.y * 0.45f);
        float gustWave = cos(phase * 0.73f + p.x * 0.05f);
        pos.x += (trunkWave * 0.022f + gustWave * 0.010f) * swayH * q.w;
        pos.z += (cos(phase * 1.15f + pos.y * 0.35f) * 0.015f) * swayH * q.w;
        if (input.TexCoord.y >= 2.0f)
        {
            float leafPhase = t * 4.6f + dot(pos.xyz, float3(2.3f, 3.1f, 2.7f));
            pos.y += sin(leafPhase) * 0.016f * q.w * p.w;
            pos.x += cos(leafPhase * 1.3f) * 0.012f * q.w * p.w;
        }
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

