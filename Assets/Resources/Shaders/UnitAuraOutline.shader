// Glowing edge around a sprite: a solid 1-step ring plus a fainter second ring. Draws only outside the sprite's own pixels.
// Colour comes from the SpriteRenderer. Needs empty margin inside the sprite frame (the unit sheets have ~8 px).
Shader "Pactkeeper/Unit/AuraOutline"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Thickness ("Ring Thickness (sprite pixels)", Range(0.5, 3)) = 1
        _OuterAlpha ("Outer Ring Strength", Range(0, 1)) = 0.45
        [HideInInspector] _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex SpriteVert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnitySprites.cginc"

            float4 _MainTex_TexelSize;
            float _Thickness;
            fixed _OuterAlpha;

            // Strongest alpha among the 8 neighbours at distance `d` (in sprite pixels)
            fixed Ring(float2 uv, float d)
            {
                float2 t = _MainTex_TexelSize.xy * d;
                fixed a = tex2D(_MainTex, uv + float2(t.x, 0)).a;
                a = max(a, tex2D(_MainTex, uv - float2(t.x, 0)).a);
                a = max(a, tex2D(_MainTex, uv + float2(0, t.y)).a);
                a = max(a, tex2D(_MainTex, uv - float2(0, t.y)).a);
                a = max(a, tex2D(_MainTex, uv + t).a);
                a = max(a, tex2D(_MainTex, uv - t).a);
                a = max(a, tex2D(_MainTex, uv + float2(t.x, -t.y)).a);
                a = max(a, tex2D(_MainTex, uv + float2(-t.x, t.y)).a);
                return a;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                fixed own = tex2D(_MainTex, IN.texcoord).a;
                fixed glow = max(Ring(IN.texcoord, _Thickness), Ring(IN.texcoord, _Thickness * 2) * _OuterAlpha);
                fixed a = glow * (1 - own) * IN.color.a;
                return fixed4(IN.color.rgb * a, a);
            }
            ENDCG
        }
    }
}
