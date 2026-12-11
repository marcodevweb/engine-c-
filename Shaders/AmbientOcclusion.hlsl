// Engine C# - Screen Space Ambient Occlusion (SSAO & GTAO) + Bilateral Blur

cbuffer AoParamsCB : register(b0)
{
    row_major float4x4 gInvProj;
    row_major float4x4 gView;
    row_major float4x4 gProj;
    float2 gInvResolution;
    float  gRadius;
    float  gIntensity;
    float  gFalloff;
    float  gBias;
    int    gMode; // 0=Off, 1=SSAO, 2=GTAO
    float  gTime;
};

Texture2D<float>  gDepthTex  : register(t0);
Texture2D<float4> gNormalTex : register(t1);
Texture2D<float>  gAoRawTex  : register(t2);
SamplerState gPointClamp     : register(s0);
SamplerState gLinearClamp    : register(s1);

struct PSInput
{
    float4 PositionH : SV_POSITION;
    float2 Uv        : TEXCOORD0;
};

PSInput VSMain(uint vid : SV_VertexID)
{
    PSInput o;
    float2 pos = float2((vid << 1) & 2, vid & 2);
    o.PositionH = float4(pos * float2(2.0f, -2.0f) + float2(-1.0f, 1.0f), 0.0f, 1.0f);
    o.Uv = pos;
    return o;
}

float3 ReconstructViewPos(float2 uv, float depth)
{
    float4 ndc = float4(uv.x * 2.0f - 1.0f, (1.0f - uv.y) * 2.0f - 1.0f, depth, 1.0f);
    float4 viewPos = mul(ndc, gInvProj);
    return viewPos.xyz / max(viewPos.w, 1e-6f);
}

float InterleavedGradientNoise(float2 pos)
{
    float3 magic = float3(0.06711056f, 0.00583715f, 52.9829189f);
    return frac(magic.z * frac(dot(pos, magic.xy)));
}

float ComputeSSAO(float2 uv, float3 viewPos, float3 viewNormal, float2 pixelPos)
{
    float noise = InterleavedGradientNoise(pixelPos);
    float occlusion = 0.0f;
    const int sampleCount = 12;

    float3 up = abs(viewNormal.z) < 0.99f ? float3(0, 0, 1) : float3(1, 0, 0);
    float3 tangent = normalize(cross(up, viewNormal));
    float3 bitangent = cross(viewNormal, tangent);

    for (int i = 0; i < sampleCount; i++)
    {
        float fi = (i + noise) / sampleCount;
        float angle = fi * 23.9996f;
        float r = sqrt(fi);
        float3 localDir = float3(cos(angle) * r, sin(angle) * r, sqrt(max(0.01f, 1.0f - r * r)));
        float3 sampleDir = normalize(tangent * localDir.x + bitangent * localDir.y + viewNormal * localDir.z);

        float scale = lerp(0.15f, 1.0f, fi * fi);
        float3 samplePos = viewPos + sampleDir * (gRadius * scale);

        float4 proj = mul(float4(samplePos, 1.0f), gProj);
        proj.xyz /= max(proj.w, 1e-6f);
        float2 sampleUv = float2(proj.x * 0.5f + 0.5f, 0.5f - proj.y * 0.5f);
        if (any(sampleUv < 0.0f) || any(sampleUv > 1.0f)) continue;

        float sampleDepth = gDepthTex.SampleLevel(gPointClamp, sampleUv, 0);
        if (sampleDepth >= 0.99999f) continue;

        float3 occPos = ReconstructViewPos(sampleUv, sampleDepth);
        float diff = occPos.z - samplePos.z;
        float rangeCheck = smoothstep(0.0f, 1.0f, gRadius / max(abs(viewPos.z - occPos.z), 0.001f));
        if (diff > gBias)
        {
            occlusion += rangeCheck;
        }
    }

    float ao = 1.0f - (occlusion / sampleCount) * gIntensity;
    return saturate(pow(saturate(ao), gFalloff));
}

// XeGTAO-inspired Ground-Truth Horizon Ambient Occlusion
float ComputeGTAO(float2 uv, float3 viewPos, float3 viewNormal, float2 pixelPos)
{
    float3 viewVec = normalize(-viewPos);
    float noise = InterleavedGradientNoise(pixelPos);
    float2 dirAngle = float2(noise * 3.14159265f, frac(noise * 17.3f));

    // Projected pixel radius in UV
    float projScale = abs(gProj[1][1]) * 0.5f;
    float screenRadius = clamp((gRadius * projScale) / max(-viewPos.z, 0.2f), 0.004f, 0.14f);

    const int slices = 3;
    const int stepsPerSide = 4;
    float visibility = 0.0f;

    for (int s = 0; s < slices; s++)
    {
        float phi = dirAngle.x + (s / (float)slices) * 3.14159265f;
        float2 omega = float2(cos(phi), sin(phi));
        float3 dirVec = float3(omega.x, -omega.y, 0.0f);

        float3 orthoDir = dirVec - dot(dirVec, viewVec) * viewVec;
        float3 axis = normalize(cross(dirVec, viewVec) + 1e-6f);
        float3 projNormal = viewNormal - axis * dot(viewNormal, axis);
        float projNormalLen = length(projNormal);
        float cosN = clamp(dot(projNormal / max(projNormalLen, 1e-5f), viewVec), -1.0f, 1.0f);
        float nAngle = sign(dot(orthoDir, projNormal)) * acos(cosN);

        float2 maxHorizon = float2(-1.0f, -1.0f);

        [unroll]
        for (int side = 0; side < 2; side++)
        {
            float sideSign = (side == 0) ? 1.0f : -1.0f;
            float maxCos = cos(nAngle + sideSign * 1.570796f);

            [unroll]
            for (int step = 1; step <= stepsPerSide; step++)
            {
                float t = ((step + dirAngle.y * 0.5f) / (stepsPerSide + 0.5f));
                float2 sampleUv = uv + omega * (sideSign * t * screenRadius);
                if (any(sampleUv < 0.0f) || any(sampleUv > 1.0f)) continue;

                float sampleDepth = gDepthTex.SampleLevel(gPointClamp, sampleUv, 0);
                if (sampleDepth >= 0.99999f) continue;

                float3 samplePos = ReconstructViewPos(sampleUv, sampleDepth);
                float3 delta = samplePos - viewPos;
                float dist = length(delta);
                if (dist < 1e-4f) continue;

                float falloff = saturate(1.0f - pow(dist / max(gRadius, 0.1f), 2.0f));
                float cosH = dot(delta / dist, viewVec) - gBias * 0.25f;
                cosH = lerp(maxCos, cosH, falloff);
                maxCos = max(maxCos, cosH);
            }

            maxHorizon[side] = maxCos;
        }

        float h1 = -acos(clamp(maxHorizon.x, -1.0f, 1.0f));
        float h2 =  acos(clamp(maxHorizon.y, -1.0f, 1.0f));
        h1 = nAngle + max(h1 - nAngle, -1.570796f);
        h2 = nAngle + min(h2 - nAngle,  1.570796f);

        float sliceVis = 0.25f * (
            (-cos(2.0f * h1 - nAngle) + cos(nAngle) + 2.0f * h1 * sin(nAngle)) +
            (-cos(2.0f * h2 - nAngle) + cos(nAngle) + 2.0f * h2 * sin(nAngle))
        );
        visibility += projNormalLen * saturate(sliceVis);
    }

    float ao = saturate(visibility / slices);
    ao = 1.0f - (1.0f - ao) * gIntensity;
    return saturate(pow(saturate(ao), gFalloff));
}

float4 PS_AoRaw(PSInput input) : SV_TARGET
{
    if (gMode == 0) return float4(1.0f, 1.0f, 1.0f, 1.0f);

    float depth = gDepthTex.SampleLevel(gPointClamp, input.Uv, 0);
    if (depth >= 0.99999f) return float4(1.0f, 1.0f, 1.0f, 1.0f);

    float3 viewPos = ReconstructViewPos(input.Uv, depth);
    float3 worldNormal = normalize(gNormalTex.SampleLevel(gPointClamp, input.Uv, 0).xyz * 2.0f - 1.0f);
    float3 viewNormal = normalize(mul(worldNormal, (float3x3)gView));
    float2 pixelPos = input.Uv / max(gInvResolution, 1e-6f);

    float ao = (gMode == 1)
        ? ComputeSSAO(input.Uv, viewPos, viewNormal, pixelPos)
        : ComputeGTAO(input.Uv, viewPos, viewNormal, pixelPos);

    return float4(ao, ao, ao, 1.0f);
}

float4 PS_AoBlur(PSInput input) : SV_TARGET
{
    if (gMode == 0) return float4(1.0f, 1.0f, 1.0f, 1.0f);

    float centerDepth = gDepthTex.SampleLevel(gPointClamp, input.Uv, 0);
    if (centerDepth >= 0.99999f) return float4(1.0f, 1.0f, 1.0f, 1.0f);

    float3 centerPos = ReconstructViewPos(input.Uv, centerDepth);
    float sum = 0.0f;
    float weightSum = 0.0f;

    [unroll]
    for (int y = -2; y <= 2; y++)
    {
        [unroll]
        for (int x = -2; x <= 2; x++)
        {
            float2 offsetUv = input.Uv + float2(x, y) * gInvResolution * 1.5f;
            float sDepth = gDepthTex.SampleLevel(gPointClamp, offsetUv, 0);
            float3 sPos = ReconstructViewPos(offsetUv, sDepth);
            float depthDiff = abs(sPos.z - centerPos.z);
            float w = exp(-(x * x + y * y) * 0.18f) * exp(-depthDiff * 1.5f);
            sum += gAoRawTex.SampleLevel(gLinearClamp, offsetUv, 0) * w;
            weightSum += w;
        }
    }

    float blurred = sum / max(weightSum, 1e-5f);
    return float4(blurred, blurred, blurred, 1.0f);
}
