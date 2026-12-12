Shader "Parallax/EclipseDesertSky"
{
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" }
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 direction : TEXCOORD0; };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.direction = v.vertex.xyz;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float elevation = normalize(i.direction).y;
                float3 peach = float3(.96, .85, .86);
                float3 pale = float3(.91, .96, .94);
                float3 mint = float3(.67, .84, .82);
                float3 horizon = lerp(peach, pale, smoothstep(-.10, .15, elevation));
                return fixed4(lerp(horizon, mint, smoothstep(.10, .55, elevation)), 1);
            }
            ENDCG
        }
    }
}
