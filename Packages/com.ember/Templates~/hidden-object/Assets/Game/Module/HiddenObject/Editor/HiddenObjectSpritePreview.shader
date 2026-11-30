Shader "Hidden/Ember/HiddenObjectSpritePreview"
{
    Properties
    {
        _Tint ("Tint", Color) = (1,1,1,1)
        _MainTex ("Sprite", 2D) = "white" {}
        _AlphaTex ("External Alpha", 2D) = "white" {}
        _UseExternalAlpha ("Use External Alpha", Float) = 0
    }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always Blend Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            sampler2D _AlphaTex;
            float _UseExternalAlpha;
            float4 _Tint;
            float4x4 _PreviewProjection;
            struct Input { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct Output { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };
            Output vert(Input input)
            {
                Output output;
                output.vertex = mul(_PreviewProjection, mul(unity_ObjectToWorld, input.vertex));
                output.uv = input.uv;
                return output;
            }
            float4 frag(Output input) : SV_Target
            {
                float4 color = tex2D(_MainTex, input.uv);
                color.a = lerp(color.a, tex2D(_AlphaTex, input.uv).r, _UseExternalAlpha);
                return color*_Tint;
            }
            ENDHLSL
        }
        Pass
        {
            Cull Off ZWrite Off ZTest Always Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            sampler2D _AlphaTex;
            float _UseExternalAlpha;
            float4 _Tint;
            float4x4 _PreviewProjection;
            struct Input { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct Output { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };
            Output vert(Input input)
            {
                Output output;
                output.vertex = mul(_PreviewProjection, mul(unity_ObjectToWorld, input.vertex));
                output.uv = input.uv;
                return output;
            }
            float4 frag(Output input) : SV_Target
            {
                float4 color = tex2D(_MainTex, input.uv);
                color.a = lerp(color.a, tex2D(_AlphaTex, input.uv).r, _UseExternalAlpha);
                return color*_Tint;
            }
            ENDHLSL
        }
    }
}
