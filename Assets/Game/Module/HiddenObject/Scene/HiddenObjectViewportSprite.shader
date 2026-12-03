Shader "Ember/HiddenObject/ViewportSprite"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture",2D)="white"{}
        [MaterialToggle] _ZWrite("ZWrite",Float)=0
        [HideInInspector] _Color("Tint",Color)=(1,1,1,1)
        [HideInInspector] PixelSnap("Pixel snap",Float)=0
        [HideInInspector] _RendererColor("RendererColor",Color)=(1,1,1,1)
        [HideInInspector] _AlphaTex("External Alpha",2D)="white"{}
        [HideInInspector] _EnableExternalAlpha("External Alpha Enabled",Float)=0
        [HideInInspector] _HiddenObjectClipWorld("World Clip",Vector)=(0,0,0,0)
        [HideInInspector] _HiddenObjectRenderGate("Render Gate",Float)=0
    }
    SubShader
    {
        Tags {"Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "CanUseSpriteAtlas"="True"}
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off ZWrite [_ZWrite]
        Pass
        {
            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #pragma vertex ClipVertex
            #pragma fragment ClipFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY SKINNED_SPRITE
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            struct Attributes {COMMON_2D_INPUTS half4 color:COLOR; UNITY_SKINNED_VERTEX_INPUTS};
            struct Varyings {COMMON_2D_OUTPUTS half4 color:COLOR; float2 clipWorld:TEXCOORD4;};
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"
            TEXTURE2D(_AlphaTex);SAMPLER(sampler_AlphaTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _HiddenObjectClipWorld;
                float _HiddenObjectRenderGate;
                float _EnableExternalAlpha;
            CBUFFER_END
            Varyings ClipVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS=UnityFlipSprite(input.positionOS,unity_SpriteProps.xy);
                Varyings output=CommonUnlitVertex(input);
                output.color=input.color*_Color*unity_SpriteColor;
                output.clipWorld=TransformObjectToWorld(input.positionOS).xy;
                return output;
            }
            half4 ClipFragment(Varyings input):SV_Target
            {
                clip(_HiddenObjectRenderGate>.5 && all(input.clipWorld>=_HiddenObjectClipWorld.xy) && all(input.clipWorld<_HiddenObjectClipWorld.zw)?1:-1);
                half4 color=CommonUnlitFragment(input,input.color);
                #if defined(ETC1_EXTERNAL_ALPHA)
                    color.a=lerp(color.a,input.color.a*SAMPLE_TEXTURE2D(_AlphaTex,sampler_AlphaTex,input.uv).r,_EnableExternalAlpha);
                #endif
                return color;
            }
            ENDHLSL
        }
    }
}
