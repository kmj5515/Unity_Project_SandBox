// AvatarDress 재색칠 Lit 입력.
// URP 17 의 Shaders/LitInput.hlsl 을 복사해 아래 세 군데만 바꿨다(검색: "AvatarDress").
//   1) UnityPerMaterial 에 _DressSource1..3 / _DressColor1..3 / _DressPattern / _DressPatternColor 추가
//   2) _DressMask · 무늬 텍스처 + DressRecolor()
//   3) InitializeStandardLitSurfaceData 의 albedo 에 DressRecolor 적용
// URP 를 올리면 새 LitInput.hlsl 과 비교해 이 세 군데를 다시 옮긴다.
// 가드 이름을 원본과 같게 둬서, URP 패스 파일이 LitInput 을 다시 include 해도 중복 정의되지 않는다.
#ifndef UNIVERSAL_LIT_INPUT_INCLUDED
#define UNIVERSAL_LIT_INPUT_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/ParallaxMapping.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/DebugMipmapStreamingMacros.hlsl"

#if defined(_DETAIL_MULX2) || defined(_DETAIL_SCALED)
#define _DETAIL
#endif

// NOTE: Do not ifdef the properties here as SRP batcher can not handle different layouts.
CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
float4 _BaseMap_TexelSize;
float4 _DetailAlbedoMap_ST;
half4 _BaseColor;
half4 _SpecColor;
half4 _EmissionColor;
half _Cutoff;
half _Smoothness;
half _Metallic;
half _BumpScale;
half _Parallax;
half _OcclusionStrength;
half _ClearCoatMask;
half _ClearCoatSmoothness;
half _DetailAlbedoMapScale;
half _DetailNormalMapScale;
half _Surface;
// AvatarDress: 영역별 원래색(머티리얼)과 목표색(머티리얼 기본값, 런타임은 MaterialPropertyBlock).
half4 _DressSource1;
half4 _DressSource2;
half4 _DressSource3;
half4 _DressColor1;
half4 _DressColor2;
half4 _DressColor3;
// AvatarDress: 무늬(x = 모양 DressPatternShape, y = 1m 당 반복, z = 크기) 와 무늬 색. 메인(채널 1) 영역에만 그린다.
float4 _DressPattern;
half4 _DressPatternColor;
UNITY_TEXTURE_STREAMING_DEBUG_VARS;
CBUFFER_END

// NOTE: Do not ifdef the properties for dots instancing, but ifdef the actual usage.
// Otherwise you might break CPU-side as property constant-buffer offsets change per variant.
// NOTE: Dots instancing is orthogonal to the constant buffer above.
#ifdef UNITY_DOTS_INSTANCING_ENABLED

UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
    UNITY_DOTS_INSTANCED_PROP(float4, _BaseColor)
    UNITY_DOTS_INSTANCED_PROP(float4, _SpecColor)
    UNITY_DOTS_INSTANCED_PROP(float4, _EmissionColor)
    UNITY_DOTS_INSTANCED_PROP(float , _Cutoff)
    UNITY_DOTS_INSTANCED_PROP(float , _Smoothness)
    UNITY_DOTS_INSTANCED_PROP(float , _Metallic)
    UNITY_DOTS_INSTANCED_PROP(float , _BumpScale)
    UNITY_DOTS_INSTANCED_PROP(float , _Parallax)
    UNITY_DOTS_INSTANCED_PROP(float , _OcclusionStrength)
    UNITY_DOTS_INSTANCED_PROP(float , _ClearCoatMask)
    UNITY_DOTS_INSTANCED_PROP(float , _ClearCoatSmoothness)
    UNITY_DOTS_INSTANCED_PROP(float , _DetailAlbedoMapScale)
    UNITY_DOTS_INSTANCED_PROP(float , _DetailNormalMapScale)
    UNITY_DOTS_INSTANCED_PROP(float , _Surface)
UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)

// Here, we want to avoid overriding a property like e.g. _BaseColor with something like this:
// #define _BaseColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor0)
//
// It would be simpler, but it can cause the compiler to regenerate the property loading code for each use of _BaseColor.
//
// To avoid this, the property loads are cached in some static values at the beginning of the shader.
// The properties such as _BaseColor are then overridden so that it expand directly to the static value like this:
// #define _BaseColor unity_DOTS_Sampled_BaseColor
//
// This simple fix happened to improve GPU performances by ~10% on Meta Quest 2 with URP on some scenes.
static float4 unity_DOTS_Sampled_BaseColor;
static float4 unity_DOTS_Sampled_SpecColor;
static float4 unity_DOTS_Sampled_EmissionColor;
static float  unity_DOTS_Sampled_Cutoff;
static float  unity_DOTS_Sampled_Smoothness;
static float  unity_DOTS_Sampled_Metallic;
static float  unity_DOTS_Sampled_BumpScale;
static float  unity_DOTS_Sampled_Parallax;
static float  unity_DOTS_Sampled_OcclusionStrength;
static float  unity_DOTS_Sampled_ClearCoatMask;
static float  unity_DOTS_Sampled_ClearCoatSmoothness;
static float  unity_DOTS_Sampled_DetailAlbedoMapScale;
static float  unity_DOTS_Sampled_DetailNormalMapScale;
static float  unity_DOTS_Sampled_Surface;

void SetupDOTSLitMaterialPropertyCaches()
{
    unity_DOTS_Sampled_BaseColor            = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor);
    unity_DOTS_Sampled_SpecColor            = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SpecColor);
    unity_DOTS_Sampled_EmissionColor        = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _EmissionColor);
    unity_DOTS_Sampled_Cutoff               = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _Cutoff);
    unity_DOTS_Sampled_Smoothness           = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _Smoothness);
    unity_DOTS_Sampled_Metallic             = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _Metallic);
    unity_DOTS_Sampled_BumpScale            = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _BumpScale);
    unity_DOTS_Sampled_Parallax             = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _Parallax);
    unity_DOTS_Sampled_OcclusionStrength    = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _OcclusionStrength);
    unity_DOTS_Sampled_ClearCoatMask        = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _ClearCoatMask);
    unity_DOTS_Sampled_ClearCoatSmoothness  = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _ClearCoatSmoothness);
    unity_DOTS_Sampled_DetailAlbedoMapScale = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _DetailAlbedoMapScale);
    unity_DOTS_Sampled_DetailNormalMapScale = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _DetailNormalMapScale);
    unity_DOTS_Sampled_Surface              = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _Surface);
}

#undef UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES
#define UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES() SetupDOTSLitMaterialPropertyCaches()

#define _BaseColor              unity_DOTS_Sampled_BaseColor
#define _SpecColor              unity_DOTS_Sampled_SpecColor
#define _EmissionColor          unity_DOTS_Sampled_EmissionColor
#define _Cutoff                 unity_DOTS_Sampled_Cutoff
#define _Smoothness             unity_DOTS_Sampled_Smoothness
#define _Metallic               unity_DOTS_Sampled_Metallic
#define _BumpScale              unity_DOTS_Sampled_BumpScale
#define _Parallax               unity_DOTS_Sampled_Parallax
#define _OcclusionStrength      unity_DOTS_Sampled_OcclusionStrength
#define _ClearCoatMask          unity_DOTS_Sampled_ClearCoatMask
#define _ClearCoatSmoothness    unity_DOTS_Sampled_ClearCoatSmoothness
#define _DetailAlbedoMapScale   unity_DOTS_Sampled_DetailAlbedoMapScale
#define _DetailNormalMapScale   unity_DOTS_Sampled_DetailNormalMapScale
#define _Surface                unity_DOTS_Sampled_Surface

#endif

TEXTURE2D(_ParallaxMap);        SAMPLER(sampler_ParallaxMap);
TEXTURE2D(_OcclusionMap);       SAMPLER(sampler_OcclusionMap);
TEXTURE2D(_DetailMask);         SAMPLER(sampler_DetailMask);
TEXTURE2D(_DetailAlbedoMap);    SAMPLER(sampler_DetailAlbedoMap);
TEXTURE2D(_DetailNormalMap);    SAMPLER(sampler_DetailNormalMap);
TEXTURE2D(_MetallicGlossMap);   SAMPLER(sampler_MetallicGlossMap);
TEXTURE2D(_SpecGlossMap);       SAMPLER(sampler_SpecGlossMap);
TEXTURE2D(_ClearCoatMap);       SAMPLER(sampler_ClearCoatMap);

// AvatarDress: 마스크 R·G·B = 색 채널 1·2·3 의 영역(0~1). 검정이면 원본 그대로.
TEXTURE2D(_DressMask);          SAMPLER(sampler_DressMask);

// 영역 안의 텍셀을 "밝기 비율 × 목표색"으로 바꾼다.
// 원래색과 같은 텍셀은 정확히 목표색이 되고, 더 어둡거나 밝은 텍셀(음영·무늬)은 그 비율만큼 따라간다.
// 색이 다른 텍셀(볼터치 등)은 원래색과의 차이를 더해 색감을 남긴다.
// 채널별 나눗셈(목표/원래)과 달리 원래색에 0 인 성분이 있어도(빨강→파랑) 깨지지 않는다.
// 선형 색 공간 Rec.709 밝기.
half DressLuminance(half3 c)
{
    return dot(c, half3(0.2126, 0.7152, 0.0722));
}

half3 DressRecolorRegion(half3 albedo, half lum, half4 source, half4 target)
{
    half ratio = lum / max(DressLuminance(source.rgb), half(0.02));
    // 원래색 계열에서 벗어난 색 차이(볼터치의 분홍 등)는 그대로 얹는다. 원래색 계열 텍셀은 차이가 0 이라 결과가 같다.
    half3 detail = albedo - source.rgb * ratio;
    return saturate(target.rgb * ratio + detail);
}

// ── 무늬 ──
// 텍셀마다 구워 둔 기본 자세 위치(_DressPatternPos, 아바타 루트 기준 미터)와 법선(_DressPatternNormal)으로
// 삼면 투영해 무늬를 계산한다. 옷이 움직여도 무늬가 천에 붙어 따라간다.
// 식은 C# DressPatterns.Coverage 와 같다 — 한쪽을 바꾸면 다른 쪽도 바꾼다.
// 샘플러는 마스크 것을 같이 써서 샘플러 수를 늘리지 않는다.
TEXTURE2D(_DressPatternPos);
TEXTURE2D(_DressPatternNormal);

float DressStripeDistance(float x, float size)
{
    return abs(frac(x) - 0.5) - size * 0.5;
}

// 한 줄 걸러 반 칸 민 격자의 칸 안 좌표(-0.5~0.5).
float2 DressStaggered(float2 p)
{
    float shift = frac(floor(p.y) * 0.5);
    return float2(frac(p.x + shift) - 0.5, frac(p.y) - 0.5);
}

// 꽃잎 5장. cos(5θ) 를 각도 없이 계산해 atan2 이음매가 생기지 않는다.
float DressFlowerDistance(float2 c, float size)
{
    float r = length(c);
    float cs = r > 1e-5 ? c.y / r : 0.0;
    float cs5 = ((16.0 * cs * cs - 20.0) * cs * cs + 5.0) * cs;
    return r - size * (0.62 + 0.38 * cs5);
}

// 하트(뾰족한 쪽이 아래). 원 두 개 + 원에 접하는 V.
float DressHeartDistance(float2 c, float size)
{
    float2 p = c / size;
    p.x = abs(p.x);
    p.y -= 0.07;
    float circle = length(p - float2(0.24, 0.18)) - 0.27;
    float v = max(p.x * 0.8 - p.y * 0.6 - 0.354, p.y - 0.06);
    return min(circle, v) * size;
}

// 거리(칸 단위, 음수 = 안)를 화소 폭 w 로 부드럽게 0~1 로.
half DressEdge(float d, float w)
{
    return saturate(0.5 - d / w);
}

// 평면 좌표 q(미터, x = 가로, y = 높이) 한 장의 무늬.
half DressPatternPlane(float2 q, float4 pattern)
{
    float2 p = q * pattern.y;
    float s = pattern.z;
    // 연속 좌표에서 화소 폭을 잰다(frac 경계의 점프를 피함).
    float w = max(max(fwidth(p.x), fwidth(p.y)), 1e-4);
    int shape = (int)(pattern.x + 0.5);

    half cover;
    half average;
    if (shape == 1)
    {
        cover = DressEdge(DressStripeDistance(p.y, s), w);
        average = s;
    }
    else if (shape == 2)
    {
        cover = DressEdge(DressStripeDistance((p.x + p.y) * 0.70710678, s), w);
        average = s;
    }
    else if (shape == 3)
    {
        cover = 0.5 * (DressEdge(DressStripeDistance(p.x, s), w) + DressEdge(DressStripeDistance(p.y, s), w));
        average = s;
    }
    else if (shape == 4)
    {
        cover = max(DressEdge(DressStripeDistance(p.x, s), w), DressEdge(DressStripeDistance(p.y, s), w));
        average = s * (2.0 - s);
    }
    else
    {
        float2 c = DressStaggered(p);
        if (shape == 5)
        {
            cover = DressEdge(length(c) - s, w);
            average = 3.14159 * s * s;
        }
        else if (shape == 6)
        {
            cover = DressEdge(DressHeartDistance(c, s), w);
            average = 0.75 * s * s;
        }
        else
        {
            cover = DressEdge(DressFlowerDistance(c, s), w) * (1.0 - DressEdge(length(c) - s * 0.22, w));
            average = 1.1 * s * s;
        }
    }
    // 멀리서 한 칸이 화소 몇 개로 줄면 깜빡이지 않게 평균 덮임으로 바꾼다.
    return lerp(cover, average, saturate(w * 2.0 - 0.5));
}

half DressPatternCoverage(float2 uv)
{
    float3 pos = SAMPLE_TEXTURE2D(_DressPatternPos, sampler_DressMask, uv).xyz;
    float3 n = SAMPLE_TEXTURE2D(_DressPatternNormal, sampler_DressMask, uv).xyz * 2.0 - 1.0;
    float3 weight = pow(abs(n), 6.0);
    weight /= max(weight.x + weight.y + weight.z, 1e-4);
    // 옆면(z, y) · 위아래(x, z) · 앞뒤(x, y). 두 번째 값이 "높이" 축.
    return weight.x * DressPatternPlane(pos.zy, _DressPattern)
         + weight.y * DressPatternPlane(pos.xz, _DressPattern)
         + weight.z * DressPatternPlane(pos.xy, _DressPattern);
}

half3 DressRecolor(float2 uv, half3 albedo)
{
    half3 mask = SAMPLE_TEXTURE2D(_DressMask, sampler_DressMask, uv).rgb;
    half lum = DressLuminance(albedo);
    half3 result = albedo;
    half3 main = DressRecolorRegion(albedo, lum, _DressSource1, _DressColor1);
    if (_DressPattern.x > 0.5)
        main = lerp(main, DressRecolorRegion(albedo, lum, _DressSource1, _DressPatternColor), DressPatternCoverage(uv));
    result = lerp(result, main, mask.r);
    result = lerp(result, DressRecolorRegion(albedo, lum, _DressSource2, _DressColor2), mask.g);
    result = lerp(result, DressRecolorRegion(albedo, lum, _DressSource3, _DressColor3), mask.b);
    return result;
}

#ifdef _SPECULAR_SETUP
    #define SAMPLE_METALLICSPECULAR(uv) SAMPLE_TEXTURE2D(_SpecGlossMap, sampler_SpecGlossMap, uv)
#else
    #define SAMPLE_METALLICSPECULAR(uv) SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, uv)
#endif

half4 SampleMetallicSpecGloss(float2 uv, half albedoAlpha)
{
    half4 specGloss;

#ifdef _METALLICSPECGLOSSMAP
    specGloss = half4(SAMPLE_METALLICSPECULAR(uv));
    #ifdef _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
        specGloss.a = albedoAlpha * _Smoothness;
    #else
        specGloss.a *= _Smoothness;
    #endif
#else // _METALLICSPECGLOSSMAP
    #if _SPECULAR_SETUP
        specGloss.rgb = _SpecColor.rgb;
    #else
        specGloss.rgb = _Metallic.rrr;
    #endif

    #ifdef _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
        specGloss.a = albedoAlpha * _Smoothness;
    #else
        specGloss.a = _Smoothness;
    #endif
#endif

    return specGloss;
}

half SampleOcclusion(float2 uv)
{
    #ifdef _OCCLUSIONMAP
        half occ = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uv).g;
        return LerpWhiteTo(occ, _OcclusionStrength);
    #else
        return half(1.0);
    #endif
}


// Returns clear coat parameters
// .x/.r == mask
// .y/.g == smoothness
half2 SampleClearCoat(float2 uv)
{
#if defined(_CLEARCOAT) || defined(_CLEARCOATMAP)
    half2 clearCoatMaskSmoothness = half2(_ClearCoatMask, _ClearCoatSmoothness);

#if defined(_CLEARCOATMAP)
    clearCoatMaskSmoothness *= SAMPLE_TEXTURE2D(_ClearCoatMap, sampler_ClearCoatMap, uv).rg;
#endif

    return clearCoatMaskSmoothness;
#else
    return half2(0.0, 1.0);
#endif  // _CLEARCOAT
}

void ApplyPerPixelDisplacement(half3 viewDirTS, inout float2 uv)
{
#if defined(_PARALLAXMAP)
    uv += ParallaxMapping(TEXTURE2D_ARGS(_ParallaxMap, sampler_ParallaxMap), viewDirTS, _Parallax, uv);
#endif
}

// Used for scaling detail albedo. Main features:
// - Depending if detailAlbedo brightens or darkens, scale magnifies effect.
// - No effect is applied if detailAlbedo is 0.5.
half3 ScaleDetailAlbedo(half3 detailAlbedo, half scale)
{
    // detailAlbedo = detailAlbedo * 2.0h - 1.0h;
    // detailAlbedo *= _DetailAlbedoMapScale;
    // detailAlbedo = detailAlbedo * 0.5h + 0.5h;
    // return detailAlbedo * 2.0f;

    // A bit more optimized
    return half(2.0) * detailAlbedo * scale - scale + half(1.0);
}

half3 ApplyDetailAlbedo(float2 detailUv, half3 albedo, half detailMask)
{
#if defined(_DETAIL)
    half3 detailAlbedo = SAMPLE_TEXTURE2D(_DetailAlbedoMap, sampler_DetailAlbedoMap, detailUv).rgb;

    // In order to have same performance as builtin, we do scaling only if scale is not 1.0 (Scaled version has 6 additional instructions)
#if defined(_DETAIL_SCALED)
    detailAlbedo = ScaleDetailAlbedo(detailAlbedo, _DetailAlbedoMapScale);
#else
    detailAlbedo = half(2.0) * detailAlbedo;
#endif

    return albedo * LerpWhiteTo(detailAlbedo, detailMask);
#else
    return albedo;
#endif
}

half3 ApplyDetailNormal(float2 detailUv, half3 normalTS, half detailMask)
{
#if defined(_DETAIL)
#if BUMP_SCALE_NOT_SUPPORTED
    half3 detailNormalTS = UnpackNormal(SAMPLE_TEXTURE2D(_DetailNormalMap, sampler_DetailNormalMap, detailUv));
#else
    half3 detailNormalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_DetailNormalMap, sampler_DetailNormalMap, detailUv), _DetailNormalMapScale);
#endif

    // With UNITY_NO_DXT5nm unpacked vector is not normalized for BlendNormalRNM
    // For visual consistancy we going to do in all cases
    detailNormalTS = normalize(detailNormalTS);

    return lerp(normalTS, BlendNormalRNM(normalTS, detailNormalTS), detailMask); // todo: detailMask should lerp the angle of the quaternion rotation, not the normals
#else
    return normalTS;
#endif
}

inline void InitializeStandardLitSurfaceData(float2 uv, out SurfaceData outSurfaceData)
{
    half4 albedoAlpha = SampleAlbedoAlpha(uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap));
    outSurfaceData.alpha = Alpha(albedoAlpha.a, _BaseColor, _Cutoff);

    half4 specGloss = SampleMetallicSpecGloss(uv, albedoAlpha.a);
    outSurfaceData.albedo = DressRecolor(uv, albedoAlpha.rgb) * _BaseColor.rgb; // AvatarDress
    outSurfaceData.albedo = AlphaModulate(outSurfaceData.albedo, outSurfaceData.alpha);

#if _SPECULAR_SETUP
    outSurfaceData.metallic = half(1.0);
    outSurfaceData.specular = specGloss.rgb;
#else
    outSurfaceData.metallic = specGloss.r;
    outSurfaceData.specular = half3(0.0, 0.0, 0.0);
#endif

    outSurfaceData.smoothness = specGloss.a;
    outSurfaceData.normalTS = SampleNormal(uv, TEXTURE2D_ARGS(_BumpMap, sampler_BumpMap), _BumpScale);
    outSurfaceData.occlusion = SampleOcclusion(uv);
    outSurfaceData.emission = SampleEmission(uv, _EmissionColor.rgb, TEXTURE2D_ARGS(_EmissionMap, sampler_EmissionMap));

#if defined(_CLEARCOAT) || defined(_CLEARCOATMAP)
    half2 clearCoat = SampleClearCoat(uv);
    outSurfaceData.clearCoatMask       = clearCoat.r;
    outSurfaceData.clearCoatSmoothness = clearCoat.g;
#else
    outSurfaceData.clearCoatMask       = half(0.0);
    outSurfaceData.clearCoatSmoothness = half(0.0);
#endif

#if defined(_DETAIL)
    half detailMask = SAMPLE_TEXTURE2D(_DetailMask, sampler_DetailMask, uv).a;
    float2 detailUv = uv * _DetailAlbedoMap_ST.xy + _DetailAlbedoMap_ST.zw;
    outSurfaceData.albedo = ApplyDetailAlbedo(detailUv, outSurfaceData.albedo, detailMask);
    outSurfaceData.normalTS = ApplyDetailNormal(detailUv, outSurfaceData.normalTS, detailMask);
#endif
}

#endif // UNIVERSAL_INPUT_SURFACE_PBR_INCLUDED
