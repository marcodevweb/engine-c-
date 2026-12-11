// Engine C# - Shared Physical Atmosphere Functions (Hillaire 2020 / Bruneton 2017 inspired)
// Units: kilometers for scattering/planet math; meters converted by 0.001f.

#ifndef ATMOSPHERE_COMMON_HLSLI
#define ATMOSPHERE_COMMON_HLSLI

static const float PI = 3.14159265359f;
static const float PLANET_RADIUS_KM = 6360.0f;

cbuffer AtmosphereParamsCB : register(b2)
{
    float3 gRayleighScattering;   // per km
    float  gRayleighDensityKm;
    float  gMieScattering;        // per km
    float  gMieAbsorption;        // per km
    float  gMieAnisotropy;        // phase g in [-0.99, 0.99]
    float  gAtmosphereHeightKm;   // top of atmosphere above surface
    float3 gOzoneAbsorption;      // per km
    float  gSkyIntensity;
    float3 gGroundAlbedo;
    float  gAerialPerspective;
    float3 gSunDirToSky;          // unit vector pointing FROM ground TOWARD sun
    float  gSunAngularDiameterRad;
    float3 gSunIlluminance;       // linear sun disk color * relative intensity
    int    gAtmoQuality;          // 1=Low/Opt, 2=Med/High, 3=Ultra
};

float2 RaySphereIntersect(float3 ro, float3 rd, float radius)
{
    float b = dot(ro, rd);
    float c = dot(ro, ro) - radius * radius;
    float d = b * b - c;
    if (d < 0.0f) return float2(-1.0f, -1.0f);
    float sd = sqrt(d);
    return float2(-b - sd, -b + sd);
}

void GetAtmosphereMedium(float altitudeKm, out float3 sigmaS, out float3 sigmaT)
{
    float h = max(altitudeKm, 0.0f);
    float rayleighDens = exp(-h / max(gRayleighDensityKm, 0.5f));
    float mieDens = exp(-h / 1.2f);
    float ozoneDens = max(0.0f, 1.0f - abs(h - 25.0f) / 15.0f);

    float3 rayleighS = gRayleighScattering * rayleighDens;
    float mieS = gMieScattering * mieDens;
    float mieA = gMieAbsorption * mieDens;
    float3 ozoneA = gOzoneAbsorption * ozoneDens;

    sigmaS = rayleighS + mieS;
    sigmaT = rayleighS + (mieS + mieA) + ozoneA;
}

void GetAtmosphereMediumSplit(float altitudeKm, out float3 rayleighS, out float3 mieS, out float3 sigmaT)
{
    float h = max(altitudeKm, 0.0f);
    float rayleighDens = exp(-h / max(gRayleighDensityKm, 0.5f));
    float mieDens = exp(-h / 1.2f);
    float ozoneDens = max(0.0f, 1.0f - abs(h - 25.0f) / 15.0f);

    rayleighS = gRayleighScattering * rayleighDens;
    float mS = gMieScattering * mieDens;
    float mA = gMieAbsorption * mieDens;
    mieS = float3(mS, mS, mS);
    float3 ozoneA = gOzoneAbsorption * ozoneDens;

    sigmaT = rayleighS + (mS + mA) + ozoneA;
}

float RayleighPhase(float cosTheta)
{
    return (3.0f / (16.0f * PI)) * (1.0f + cosTheta * cosTheta);
}

float MiePhaseHG(float cosTheta, float g)
{
    float g2 = g * g;
    float denom = max(1.0f + g2 - 2.0f * g * cosTheta, 1e-4f);
    return (1.0f / (4.0f * PI)) * ((1.0f - g2) / pow(denom, 1.5f));
}

float2 TransmittanceParamsToUv(float r, float mu, float topRadius)
{
    float H = sqrt(max(0.0001f, topRadius * topRadius - PLANET_RADIUS_KM * PLANET_RADIUS_KM));
    float rho = sqrt(max(0.0f, r * r - PLANET_RADIUS_KM * PLANET_RADIUS_KM));
    float discriminant = r * r * (mu * mu - 1.0f) + topRadius * topRadius;
    float d = max(0.0f, -r * mu + sqrt(max(0.0f, discriminant)));
    float dMin = topRadius - r;
    float dMax = rho + H;
    float xMu = (d - dMin) / max(dMax - dMin, 1e-4f);
    float xR = rho / max(H, 1e-4f);
    return float2(saturate(xMu), saturate(xR));
}

void UvToTransmittanceParams(float2 uv, float topRadius, out float r, out float mu)
{
    float xMu = uv.x;
    float xR = uv.y;
    float H = sqrt(max(0.0001f, topRadius * topRadius - PLANET_RADIUS_KM * PLANET_RADIUS_KM));
    float rho = H * xR;
    r = sqrt(rho * rho + PLANET_RADIUS_KM * PLANET_RADIUS_KM);
    float dMin = topRadius - r;
    float dMax = rho + H;
    float d = dMin + xMu * (dMax - dMin);
    mu = (d == 0.0f) ? 1.0f : (H * H - rho * rho - d * d) / (2.0f * r * d);
    mu = clamp(mu, -1.0f, 1.0f);
}

float2 SkyViewDirToUv(float3 viewDir, float3 sunDir)
{
    float viewZenithCos = clamp(viewDir.y, -1.0f, 1.0f);
    float lat = asin(viewZenithCos); // [-PI/2, PI/2]

    // Non-linear horizon concentration (Hillaire 2020)
    float s = sign(lat);
    float v = 0.5f + 0.5f * s * sqrt(abs(lat) / (PI * 0.5f));

    // Relative azimuth around sun azimuth so sun glow peak stays well-sampled
    float2 horView = float2(viewDir.x, viewDir.z);
    float2 horSun = float2(sunDir.x, sunDir.z);
    float lenV = length(horView);
    float lenS = length(horSun);
    float az = 0.0f;
    if (lenV > 1e-5f && lenS > 1e-5f)
    {
        horView /= lenV;
        horSun /= lenS;
        float cosA = clamp(dot(horView, horSun), -1.0f, 1.0f);
        float sinA = horView.x * horSun.y - horView.y * horSun.x;
        az = atan2(sinA, cosA); // [-PI, PI]
    }
    float u = (az + PI) / (2.0f * PI);
    return float2(u, v);
}

float3 SkyViewUvToDir(float2 uv, float3 sunDir)
{
    float az = uv.x * (2.0f * PI) - PI;
    float vNorm = (uv.y - 0.5f) * 2.0f;
    float lat = sign(vNorm) * (vNorm * vNorm) * (PI * 0.5f);

    float sinLat = sin(lat);
    float cosLat = cos(lat);

    float2 horSun = float2(sunDir.x, sunDir.z);
    float lenS = length(horSun);
    horSun = (lenS > 1e-5f) ? (horSun / lenS) : float2(0.0f, 1.0f);

    float cosA = cos(az);
    float sinA = sin(az);
    // Inverse rotation of atan2(x*sy - y*sx, x*sx + y*sy)
    float2 horDir = float2(
        horSun.x * cosA + horSun.y * sinA,
        horSun.y * cosA - horSun.x * sinA
    );

    return normalize(float3(horDir.x * cosLat, sinLat, horDir.y * cosLat));
}

#endif
