Shader "TetraWater/LitVertexColor"
{
    Properties
    {
        _AmbientStrength ("Ambient Strength", Range(0, 1)) = 0.42
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 100
        Cull Back
        ZWrite On

        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldNormal : TEXCOORD0;
                fixed4 color : COLOR;
            };

            float _AmbientStrength;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.worldNormal);
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                if (dot(l, l) < 0.001) l = normalize(float3(0.45, 0.80, 0.35));

                float ndl = saturate(dot(n, l));
                float hemi = n.y * 0.5 + 0.5;
                float3 ambient = lerp(float3(0.24, 0.27, 0.32), float3(0.55, 0.59, 0.64), hemi) * _AmbientStrength;
                float3 light = ambient + float3(0.96, 0.94, 0.88) * (ndl * 0.78);
                return fixed4(i.color.rgb * light, 1.0);
            }
            ENDCG
        }
    }
    FallBack "Sprites/Default"
}
