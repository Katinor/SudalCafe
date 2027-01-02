Shader "Hidden/SudalCafe/RoastHouse/Screen Normals Lite"
{
    Properties
    {
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Pass
        {
            Cull [_Cull]
            ZWrite On
            ZTest LEqual

            CGPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ ROOM_HEIGHT_CUT
            #include "UnityCG.cginc"

            float4 _RoomCut;
            float _InkClassDraw;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 viewNormal : TEXCOORD0;
                float3 viewDir : TEXCOORD1;
            #if defined(ROOM_HEIGHT_CUT)
                float ceiling : TEXCOORD2;
            #endif
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.viewNormal = mul((float3x3)UNITY_MATRIX_V, UnityObjectToWorldNormal(v.normal));
                o.viewDir = lerp(-UnityObjectToViewPos(v.vertex), float3(0, 0, 1), unity_OrthoParams.w);
            #if defined(ROOM_HEIGHT_CUT)
                float worldY = mul(unity_ObjectToWorld, v.vertex).y;
                o.ceiling = abs(_InkClassDraw - 2) > .5 ? _RoomCut.y - worldY : 1;
            #endif

                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
            #if defined(ROOM_HEIGHT_CUT)
                clip(i.ceiling);
            #endif

                float3 normal = normalize(i.viewNormal);

                if (dot(normal, i.viewDir) < 0) normal = -normal;

                return float4(normal * 127 + 128, _InkClassDraw) / 255;
            }
            ENDCG
        }
    }
}
