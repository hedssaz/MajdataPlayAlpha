#ifndef MAJ_BLIT_INCLUDED
#define MAJ_BLIT_INCLUDED

#include "MajCore.hlsl"

#define SAMPLE_TEXTURE2D_X(name, samplerName, uv) name.Sample(samplerName, uv)

TEXTURE2D(_BlitTexture);
SAMPLER(sampler_LinearClamp);
float4 _BlitScaleBias;

struct Attributes
{
    uint vertexID : SV_VertexID;
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float2 texcoord : TEXCOORD0;
    UNITY_VERTEX_OUTPUT_STEREO
};

// One triangle that covers the viewport.
Varyings Vert(Attributes input)
{
    Varyings output = (Varyings)0;
    float2 uv = float2((input.vertexID << 1) & 2, input.vertexID & 2);
    output.positionCS = float4(uv * 2.0 - 1.0, UNITY_NEAR_CLIP_VALUE, 1.0);
#if UNITY_UV_STARTS_AT_TOP
    uv.y = 1.0 - uv.y;
#endif
    output.texcoord = uv * _BlitScaleBias.xy + _BlitScaleBias.zw;
    return output;
}

#endif
