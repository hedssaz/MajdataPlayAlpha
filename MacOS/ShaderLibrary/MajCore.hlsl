// Replacement for the MajRenderPipeline/Library folder of MajdataPlay, which this repository does not contain.
// build.sh copies it into the working copy only while the original is missing.
#ifndef MAJ_CORE_INCLUDED
#define MAJ_CORE_INCLUDED

#include "UnityCG.cginc"
#include "MajMipSampling.hlsl"

// Compensates the render scale, set by MajCameraRenderer.
float2 _GlobalMipBias;

#define TEXTURE2D(name) Texture2D name
#define SAMPLER(name) SamplerState name
#define SAMPLE_TEXTURE2D(name, samplerName, uv) name.SampleBias(samplerName, uv, _GlobalMipBias.x + _MajTextureMipBias)

float3 TransformObjectToWorld(float3 positionOS)
{
    return mul(unity_ObjectToWorld, float4(positionOS, 1.0)).xyz;
}

float4 TransformWorldToHClip(float3 positionWS)
{
    return mul(UNITY_MATRIX_VP, float4(positionWS, 1.0));
}

float4 TransformObjectToHClip(float3 positionOS)
{
    return TransformWorldToHClip(TransformObjectToWorld(positionOS));
}

#endif
