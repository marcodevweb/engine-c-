// Engine C# - Procedural 3D & 2D Cloud Noise Generators (Compute Shaders SM 5.0)
// Generates Perlin-Worley Base Shape (128^3), Worley Detail (32^3), Weather Map (512^2), Curl (128^2), Blue Noise (64^2)

cbuffer NoiseGenCB : register(b0)
{
    uint  gTexSize;
    float gSeed;
    float gWeatherCoverage;
    float gWeatherScale;
};

RWTexture3D<float4> gOutTex3D : register(u0);
RWTexture2D<float4> gOutTex2D : register(u0);

float3 Hash33(float3 p, float period)
{
    p = fmod(p, period);
    p += step(p, 0.0f) * period;
    float3 q = float3(
        dot(p, float3(127.1f, 311.7f, 74.7f)),
        dot(p, float3(269.5f, 183.3f, 246.1f)),
        dot(p, float3(113.5f, 271.9f, 124.6f))
    ) + gSeed * 13.37f;
    return frac(sin(q) * 43758.5453123f);
}

float2 Hash22(float2 p, float period)
{
    p = fmod(p, period);
    p += step(p, 0.0f) * period;
    float2 q = float2(
        dot(p, float2(127.1f, 311.7f)),
        dot(p, float2(269.5f, 183.3f))
    ) + gSeed * 19.19f;
    return frac(sin(q) * 43758.5453123f);
}

float TileableGradientNoise3D(float3 uvw, float period)
{
    float3 p = uvw * period;
    float3 i = floor(p);
    float3 f = frac(p);
    float3 u = f * f * (3.0f - 2.0f * f);

    float n000 = dot(Hash33(i + float3(0,0,0), period) * 2.0f - 1.0f, f - float3(0,0,0));
    float n100 = dot(Hash33(i + float3(1,0,0), period) * 2.0f - 1.0f, f - float3(1,0,0));
    float n010 = dot(Hash33(i + float3(0,1,0), period) * 2.0f - 1.0f, f - float3(0,1,0));
    float n110 = dot(Hash33(i + float3(1,1,0), period) * 2.0f - 1.0f, f - float3(1,1,0));
    float n001 = dot(Hash33(i + float3(0,0,1), period) * 2.0f - 1.0f, f - float3(0,0,1));
    float n101 = dot(Hash33(i + float3(1,0,1), period) * 2.0f - 1.0f, f - float3(1,0,1));
    float n011 = dot(Hash33(i + float3(0,1,1), period) * 2.0f - 1.0f, f - float3(0,1,1));
    float n111 = dot(Hash33(i + float3(1,1,1), period) * 2.0f - 1.0f, f - float3(1,1,1));

    float nx00 = lerp(n000, n100, u.x);
    float nx10 = lerp(n010, n110, u.x);
    float nx01 = lerp(n001, n101, u.x);
    float nx11 = lerp(n011, n111, u.x);
    float nxy0 = lerp(nx00, nx10, u.y);
    float nxy1 = lerp(nx01, nx11, u.y);
    return lerp(nxy0, nxy1, u.z) * 0.5f + 0.5f;
}

float PerlinFbm3D(float3 uvw, float baseFreq, int octaves)
{
    float amp = 0.5f;
    float sum = 0.0f;
    float norm = 0.0f;
    float freq = baseFreq;
    for (int o = 0; o < octaves; o++)
    {
        sum += TileableGradientNoise3D(uvw, freq) * amp;
        norm += amp;
        freq *= 2.0f;
        amp *= 0.5f;
    }
    return sum / max(norm, 1e-4f);
}

float TileableWorley3D(float3 uvw, float period)
{
    float3 p = uvw * period;
    float3 cell = floor(p);
    float3 fracP = frac(p);
    float minDist = 4.0f;

    for (int z = -1; z <= 1; z++)
    {
        for (int y = -1; y <= 1; y++)
        {
            for (int x = -1; x <= 1; x++)
            {
                float3 neighbor = float3(x, y, z);
                float3 pt = Hash33(cell + neighbor, period);
                float3 diff = neighbor + pt - fracP;
                minDist = min(minDist, dot(diff, diff));
            }
        }
    }
    return 1.0f - saturate(sqrt(minDist));
}

float WorleyFbm3D(float3 uvw, float baseFreq)
{
    float w0 = TileableWorley3D(uvw, baseFreq);
    float w1 = TileableWorley3D(uvw, baseFreq * 2.0f);
    float w2 = TileableWorley3D(uvw, baseFreq * 4.0f);
    return w0 * 0.625f + w1 * 0.25f + w2 * 0.125f;
}

float ValueNoise2D(float2 uv, float period)
{
    float2 p = uv * period;
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0f - 2.0f * f);

    float a = Hash22(i + float2(0,0), period).x;
    float b = Hash22(i + float2(1,0), period).x;
    float c = Hash22(i + float2(0,1), period).x;
    float d = Hash22(i + float2(1,1), period).x;
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float Fbm2D(float2 uv, float baseFreq, int octaves)
{
    float sum = 0.0f;
    float amp = 0.5f;
    float norm = 0.0f;
    float freq = baseFreq;
    for (int o = 0; o < octaves; o++)
    {
        sum += ValueNoise2D(uv, freq) * amp;
        norm += amp;
        freq *= 2.0f;
        amp *= 0.5f;
    }
    return sum / max(norm, 1e-4f);
}

[numthreads(4, 4, 4)]
void CS_GenerateBaseShape3D(uint3 tid : SV_DispatchThreadID)
{
    if (any(tid >= gTexSize)) return;
    float3 uvw = (tid + 0.5f) / (float)gTexSize;

    float perlin = PerlinFbm3D(uvw, 6.0f, 4);
    float worley0 = TileableWorley3D(uvw, 4.0f);
    float worley1 = WorleyFbm3D(uvw, 6.0f);
    float worley2 = WorleyFbm3D(uvw, 12.0f);
    float worley3 = WorleyFbm3D(uvw, 20.0f);

    // Classic Perlin-Worley blend (Horizon Zero Dawn / Schneider)
    float perlinWorley = saturate((perlin - (1.0f - worley0) * 0.55f) / max(1.0f - (1.0f - worley0) * 0.35f, 0.25f));
    perlinWorley = saturate(lerp(perlin, worley0, 0.35f) * 0.55f + perlinWorley * 0.55f);

    gOutTex3D[tid] = float4(perlinWorley, worley1, worley2, worley3);
}

[numthreads(4, 4, 4)]
void CS_GenerateDetail3D(uint3 tid : SV_DispatchThreadID)
{
    if (any(tid >= gTexSize)) return;
    float3 uvw = (tid + 0.5f) / (float)gTexSize;

    float w1 = WorleyFbm3D(uvw, 4.0f);
    float w2 = WorleyFbm3D(uvw, 8.0f);
    float w3 = WorleyFbm3D(uvw, 12.0f);
    gOutTex3D[tid] = float4(w1, w2, w3, 1.0f);
}

[numthreads(8, 8, 1)]
void CS_GenerateWeatherMap2D(uint3 tid : SV_DispatchThreadID)
{
    if (any(tid.xy >= gTexSize)) return;
    float2 uv = (tid.xy + 0.5f) / (float)gTexSize;

    // Domain warp for natural weather fronts
    float2 warp = float2(
        Fbm2D(uv + float2(0.17f, 0.31f), 4.0f, 3),
        Fbm2D(uv + float2(0.73f, 0.59f), 4.0f, 3)
    ) - 0.5f;

    float covNoise = Fbm2D(uv + warp * 0.16f, 5.0f, 5);
    float coverage = saturate((covNoise - 0.30f) / 0.58f);

    float cloudType = Fbm2D(uv * 1.0f + float2(0.41f, 0.13f), 3.0f, 4);
    float moisture = Fbm2D(uv + float2(0.83f, 0.27f), 5.0f, 4);
    float altVar = Fbm2D(uv + float2(0.29f, 0.91f), 6.0f, 3);

    gOutTex2D[tid.xy] = float4(coverage, cloudType, moisture, altVar);
}

[numthreads(8, 8, 1)]
void CS_GenerateCurlNoise2D(uint3 tid : SV_DispatchThreadID)
{
    if (any(tid.xy >= gTexSize)) return;
    float2 uv = (tid.xy + 0.5f) / (float)gTexSize;
    float eps = 1.0f / (float)gTexSize;

    float n1 = Fbm2D(uv + float2(0.0f, eps), 6.0f, 4);
    float n2 = Fbm2D(uv - float2(0.0f, eps), 6.0f, 4);
    float a = (n1 - n2) / (2.0f * eps);

    float n3 = Fbm2D(uv + float2(eps, 0.0f), 6.0f, 4);
    float n4 = Fbm2D(uv - float2(eps, 0.0f), 6.0f, 4);
    float b = (n3 - n4) / (2.0f * eps);

    float2 curl = float2(a, -b);
    float len = max(length(curl), 1e-4f);
    curl = (curl / len) * saturate(len * 0.06f);
    gOutTex2D[tid.xy] = float4(curl * 0.5f + 0.5f, 0.5f, 1.0f);
}

[numthreads(8, 8, 1)]
void CS_GenerateBlueNoise2D(uint3 tid : SV_DispatchThreadID)
{
    if (any(tid.xy >= gTexSize)) return;
    // R2 quasi-random + interleaved gradient noise approximation (fast, clean temporal dithering)
    float2 p = float2(tid.xy);
    float ign = frac(52.9829189f * frac(dot(p + gSeed * 0.1f, float2(0.06711056f, 0.00583715f))));
    float tri = frac(dot(p, float2(0.754877666f, 0.569840291f)));
    float v = frac(ign * 0.65f + tri * 0.35f);
    gOutTex2D[tid.xy] = float4(v, v, v, 1.0f);
}
