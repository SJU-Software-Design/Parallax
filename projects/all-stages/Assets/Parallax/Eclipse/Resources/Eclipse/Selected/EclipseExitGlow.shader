Shader "Parallax/EclipseExitGlow"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha One
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; return o; }
            fixed4 frag(v2f i) : SV_Target
            {
                float2 p=abs(i.uv*2-1);
                float halo=pow(saturate(1-length(p)),2)*.32;
                float rays=pow(saturate(1-p.x*5),3)*pow(saturate(1-p.y),1.5)*.16;
                return fixed4(1, .98, .91, halo+rays);
            }
            ENDCG
        }
    }
}
