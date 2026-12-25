Shader "TetraWater/SimpleLit"
{
    Properties
    {
        _Color ("Color", Color) = (0.98, 0.50, 0.14, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 100
        Cull Back
        ZWrite On

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldNormal : TEXCOORD0;
            };

            fixed4 _Color;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.worldNormal);
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                if (dot(l, l) < 0.001) l = normalize(float3(0.45, 0.80, 0.35));
                float ndl = saturate(dot(n, l));
                float3 col = _Color.rgb * (0.42 + 0.65 * ndl);
                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
    FallBack "Sprites/Default"
}
