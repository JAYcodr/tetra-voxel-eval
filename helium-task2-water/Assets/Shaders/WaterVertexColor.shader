Shader "TetraWater/WaterVertexColor"
{
    Properties
    {
        _Tint ("Tint", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        LOD 100
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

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
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldNormal : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                fixed4 color : COLOR;
            };

            fixed4 _Tint;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.color = v.color * _Tint;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.worldNormal);
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                if (dot(l, l) < 0.001) l = normalize(float3(0.45, 0.80, 0.35));

                float3 viewDir = normalize(_WorldSpaceCameraPos.xyz - i.worldPos);
                float3 halfDir = normalize(l + viewDir);
                float ndl = saturate(abs(dot(n, l)));
                float spec = pow(saturate(abs(dot(n, halfDir))), 24.0) * 0.32;
                float fresnel = pow(1.0 - saturate(abs(dot(n, viewDir))), 3.0) * 0.18;

                float3 rgb = i.color.rgb * (0.68 + 0.36 * ndl) + float3(0.85, 0.96, 1.0) * (spec + fresnel);
                return fixed4(rgb, saturate(i.color.a + fresnel * 0.25));
            }
            ENDCG
        }
    }
    FallBack "Sprites/Default"
}
