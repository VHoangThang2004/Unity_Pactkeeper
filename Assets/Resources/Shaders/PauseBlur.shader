// The pause overlay's background (PauseBlur.cs): a small copy of the board, blurred and shown most on the sides, darker sides,
// a faint team haze. Masks are ovals like the mockup's (radius 1 = half the screen's width, 0.6 as tall).
Shader "Pactkeeper/UI/PauseBlur"
{
    Properties
    {
        [PerRendererData] _MainTex ("Board copy", 2D) = "black" {}
        _Sigma ("Blur, in texels of the copy", Float) = 2
        _MidBlur ("Blur in the middle", Range(0, 1)) = 0.15
        _Clear ("Size of the clear middle", Float) = 0.54
        _SideDark ("Darkness on the sides", Range(0, 1)) = 0.5
        _MidDark ("Darkness in the middle", Range(0, 1)) = 0.12
        _Haze ("Team haze", Range(0, 0.5)) = 0.1
        _Aspect ("Screen height / width", Float) = 0.5625
        _HasCopy ("Board copy available", Float) = 1
        _AllyHaze ("Ally haze", Color) = (0.302, 0.502, 1, 1)
        _EnemyHaze ("Enemy haze", Color) = (1, 0.349, 0.302, 1)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha // premultiplied: three layers in one

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Sigma, _MidBlur, _Clear, _SideDark, _MidDark, _Haze, _Aspect, _HasCopy;
            float4 _AllyHaze, _EnemyHaze;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            // 5x5 gaussian taps, 0.8 sigma apart
            float3 Blur(float2 uv)
            {
                float3 sum = 0;
                float total = 0;
                float2 step = max(_Sigma, 0.01) * 0.8 * _MainTex_TexelSize.xy;
                for (int y = -2; y <= 2; y++)
                    for (int x = -2; x <= 2; x++)
                    {
                        float w = exp(-(x * x + y * y) * 0.32);
                        sum += tex2D(_MainTex, uv + float2(x, y) * step).rgb * w;
                        total += w;
                    }
                return sum / total;
            }

            float4 frag(v2f IN) : SV_Target
            {
                float fade = IN.color.a; // the panel's CanvasGroup
                float2 p = float2((IN.uv.x - 0.5) * 2, (IN.uv.y - 0.5) * 2 * _Aspect / 0.6);
                float d = length(p), inner = _Clear * 0.5;

                float blurA = _HasCopy * lerp(_MidBlur, 1, saturate((d - inner) / (inner + 0.35))) * fade;
                float darkA = lerp(_MidDark, _SideDark, saturate((d - inner) / (inner + 0.45))) * fade;
                darkA = 1 - pow(1 - darkA, 2.2); // darkens like the mockup (blended in gamma) in this linear project
                float allyA = _Haze * saturate(1 - 2 * IN.uv.x) * fade, enemyA = _Haze * saturate(2 * IN.uv.x - 1) * fade;

                float3 c = Blur(IN.uv) * blurA;
                float a = blurA;
                c *= 1 - darkA;                  a = darkA + a * (1 - darkA);
                c = _AllyHaze.rgb * allyA + c * (1 - allyA);   a = allyA + a * (1 - allyA);
                c = _EnemyHaze.rgb * enemyA + c * (1 - enemyA); a = enemyA + a * (1 - enemyA);
                return float4(c, a);
            }
            ENDCG
        }
    }
}
