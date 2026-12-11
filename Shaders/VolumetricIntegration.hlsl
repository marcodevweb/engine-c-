// Engine C# - Front-to-Back Froxel Volumetric Radiance & Transmittance Integration (Compute Shader SM 5.0)

#include "VolumetricCommon.hlsli"

Texture3D<float4>   gFroxelScattering : register(t0);
RWTexture3D<float4> gOutIntegrated    : register(u0); // rgb = accumulated scattering, a = transmittance

[numthreads(8, 8, 1)]
void CS_VolumetricIntegrate(uint3 tid : SV_DispatchThreadID)
{
    uint3 dims = (uint3)gVolFroxelDims;
    if (tid.x >= dims.x || tid.y >= dims.y) return;

    float3 accumScatter = 0.0f;
    float accumTrans = 1.0f;
    float prevDepth = gVolNearZ;

    [loop]
    for (uint z = 0; z < dims.z; z++)
    {
        float nextDepth = SliceToLinearDepth((z + 1.0f) / (float)dims.z, gVolNearZ, gVolFarZ);
        float ds = max(nextDepth - prevDepth, 0.01f);
        prevDepth = nextDepth;

        if (gVolEnabled > 0.5f || gVolFogVolumeCount > 0)
        {
            float4 voxel = gFroxelScattering.Load(int4(tid.xy, z, 0));

            // 3D isotropic Gaussian-like spatial pre-filter (eliminates grid cell discontinuities & jitter noise before integration)
            if (gVolIntegrationQuality >= 1 && gVolSpatialSmoothing > 0.005f)
            {
                int3 id = int3(tid.xy, z);
                int3 maxId = int3(dims) - 1;
                float4 vL  = gFroxelScattering.Load(int4(clamp(id + int3(-1,  0,  0), int3(0,0,0), maxId), 0));
                float4 vR  = gFroxelScattering.Load(int4(clamp(id + int3( 1,  0,  0), int3(0,0,0), maxId), 0));
                float4 vD  = gFroxelScattering.Load(int4(clamp(id + int3( 0, -1,  0), int3(0,0,0), maxId), 0));
                float4 vU  = gFroxelScattering.Load(int4(clamp(id + int3( 0,  1,  0), int3(0,0,0), maxId), 0));
                float4 vTL = gFroxelScattering.Load(int4(clamp(id + int3(-1,  1,  0), int3(0,0,0), maxId), 0));
                float4 vTR = gFroxelScattering.Load(int4(clamp(id + int3( 1,  1,  0), int3(0,0,0), maxId), 0));
                float4 vBL = gFroxelScattering.Load(int4(clamp(id + int3(-1, -1,  0), int3(0,0,0), maxId), 0));
                float4 vBR = gFroxelScattering.Load(int4(clamp(id + int3( 1, -1,  0), int3(0,0,0), maxId), 0));
                float4 vB  = gFroxelScattering.Load(int4(clamp(id + int3( 0,  0, -1), int3(0,0,0), maxId), 0));
                float4 vF  = gFroxelScattering.Load(int4(clamp(id + int3( 0,  0,  1), int3(0,0,0), maxId), 0));

                float4 filtered = (voxel * 4.0f + (vL + vR + vD + vU + vB + vF) * 2.0f + (vTL + vTR + vBL + vBR) * 1.0f) / 20.0f;
                voxel = lerp(voxel, filtered, saturate(gVolSpatialSmoothing));
            }

            if (any(isnan(voxel)) || any(isinf(voxel))) voxel = 0.0f;
            float3 S = max(voxel.rgb, 0.0f);
            float sigmaE = max(voxel.a, 0.0f);

            // Analytical exponential Beer-Lambert integration over slice step ds
            float stepTrans = exp(-sigmaE * ds);
            float3 stepScatter = (sigmaE > 1e-6f)
                ? (S - S * stepTrans) / sigmaE
                : S * ds;
            if (any(isnan(stepScatter)) || any(isinf(stepScatter))) stepScatter = 0.0f;

            accumScatter += accumTrans * stepScatter;
            accumTrans *= stepTrans;
        }

        gOutIntegrated[uint3(tid.xy, z)] = float4(accumScatter, accumTrans);
    }
}
