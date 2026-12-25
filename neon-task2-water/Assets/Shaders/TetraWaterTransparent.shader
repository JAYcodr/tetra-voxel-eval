Shader "TetraWater/WaterTransparent"
{
    Properties
    {
        _AlphaBoost ("Alpha Multiplier", Range(0, 2)) = 1.0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        LOD 100
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Back

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _AlphaBoost;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 color : COLOR;
                float3 worldNormal : TEXCOORD0;
            };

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
                float3 lightDir = normalize(float3(0.45, 0.85, 0.35));
                float ndl = saturate(dot(normalize(i.worldNormal), lightDir)) * 0.45 + 0.55;
                fixed4 col = i.color;
                col.rgb *= ndl;
                col.a = saturate(col.a * _AlphaBoost);
                return col;
            }
            ENDCG
        }
    }
    FallBack "Transparent/VertexLit"
}
