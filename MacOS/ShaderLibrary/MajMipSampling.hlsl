#ifndef MAJ_MIP_SAMPLING_INCLUDED
#define MAJ_MIP_SAMPLING_INCLUDED

// Texture quality bias, set by MajCameraRenderer.
float _MajTextureMipBias;

#define MAJ_SAMPLE_TEX2D(tex, uv) tex2Dbias(tex, float4((uv).xy, 0.0, _MajTextureMipBias))

#endif
