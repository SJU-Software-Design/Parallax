Shader "Parallax/EclipseDesertVertex"
{
    Properties { _SurfaceType ("Moon surface", Float) = 0 _SandTex ("Sand", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _SurfaceType;
            sampler2D _SandTex;
            struct appdata { float4 vertex:POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; };
            struct v2f { float4 pos:SV_POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; };
            v2f vert(appdata v)
            {
                v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.color=v.color; o.uv=v.uv; return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                if (_SurfaceType > .5)
                {
                    return i.color;
                }
                // Keep the sampled surface anchored to the dunes as the player walks.
                // Use luminance to retain the white, cool palette of the destination.
                float3 sand = tex2D(_SandTex, i.uv / 3.0).rgb;
                float grain = dot(sand, float3(.299, .587, .114));
                float detail = (grain - .78) * .65;
                return fixed4(saturate(i.color.rgb + detail),1);
            }
            ENDCG
        }
    }
}
