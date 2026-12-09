Shader "Pactkeeper/UI/HoverSilhouette"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255

        _ColorMask ("Color Mask", Float) = 15

        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0

        _HoverBoost ("Hover Brightness Lift", Range(0, 1)) = 0
        _HoverWarmTint ("Hover Warm Tint", Color) = (1.0, 0.96, 0.85, 1.0)
        _SheenProgress ("Sheen Progress", Range(-0.5, 1.5)) = 1.5
        _SheenStrength ("Sheen Strength", Range(0, 1)) = 0.24
        _LocalRect ("Local Rect (xMin, yMin, width, height)", Vector) = (-50, -25, 100, 50)
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex        : SV_POSITION;
                fixed4 color         : COLOR;
                float2 texcoord      : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                float2 localPos      : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float4 _MainTex_ST;

            half _HoverBoost;
            fixed4 _HoverWarmTint;
            float _SheenProgress;
            half _SheenStrength;
            float4 _LocalRect;

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.localPos = v.vertex.xy;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                OUT.color = v.color * _Color;
                return OUT;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                half4 color = (tex2D(_MainTex, IN.texcoord) + _TextureSampleAdd) * IN.color;

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif

                // Brighten strictly inside opaque sprite silhouette (preserves irregular pixel-art edges & outlines)
                half opaqueMask = step(0.1, color.a) * color.a;
                half lift = saturate(_HoverBoost);
                color.rgb = color.rgb * (1.0 + lift * 0.20) + (_HoverWarmTint.rgb * (lift * 0.04 * opaqueMask));

                // Optional subtle diagonal sheen sweep strictly masked to alpha > 0.1
                if (_SheenStrength > 0.001 && _SheenProgress > -0.45 && _SheenProgress < 1.45 && color.a > 0.1)
                {
                    float2 rectSize = max(_LocalRect.zw, float2(1.0, 1.0));
                    float2 normUV = saturate((IN.localPos - _LocalRect.xy) / rectSize);
                    float diag = normUV.x * 0.78 + normUV.y * 0.22;
                    float band = 1.0 - smoothstep(0.0, 0.14, abs(diag - _SheenProgress));
                    color.rgb += _HoverWarmTint.rgb * (band * _SheenStrength * opaqueMask);
                }

                return color;
            }
            ENDCG
        }
    }
}
