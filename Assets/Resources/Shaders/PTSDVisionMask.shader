// ระบบจำกัดระยะการมองเห็นช่วง PTSD สไตล์ Darkwood (วางใน Resources เพื่อให้ติดไปกับ Build อัตโนมัติ)
Shader "Custom/PTSDVisionMask"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _DarknessColor ("Darkness Color", Color) = (0.015, 0.015, 0.03, 0.86)
        _PlayerUV ("Player Viewport UV", Vector) = (0.5, 0.5, 0, 0)
        _AimDir ("Aim Direction (Aspect Corrected)", Vector) = (0, 1, 0, 0)
        _Aspect ("Screen Aspect (W/H)", Float) = 1.7777
        _NearRadius ("Near Aura Radius (UV-Y)", Float) = 0.14
        _NearSoftness ("Near Aura Softness", Float) = 0.08
        _ConeRange ("Cone Range (UV-Y)", Float) = 0.52
        _ConeInnerCos ("Cone Inner Cos", Float) = 0.82
        _ConeOuterCos ("Cone Outer Cos", Float) = 0.60
        _Intensity ("Fade Intensity (0..1)", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            fixed4 _DarknessColor;
            float4 _PlayerUV;
            float4 _AimDir;
            float _Aspect;
            float _NearRadius;
            float _NearSoftness;
            float _ConeRange;
            float _ConeInnerCos;
            float _ConeOuterCos;
            float _Intensity;

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                if (_Intensity <= 0.001) return fixed4(0, 0, 0, 0);

                // แปลงระยะให้เป็นสัดส่วนจริงของหน้าจอ (วงกลมและมุมกรวยไม่เบี้ยวตามความกว้างจอ)
                float2 delta = i.uv - _PlayerUV.xy;
                delta.x *= _Aspect;
                float dist = length(delta);

                // 1) วงมองเห็นรอบตัวระยะใกล้ (มองเห็นตัวละครและของชิดตัวได้เสมอ)
                float nearVis = 1.0 - smoothstep(_NearRadius, _NearRadius + max(_NearSoftness, 0.001), dist);

                // 2) กรวยสายตาด้านหน้าสไตล์ Darkwood หันตามทิศเมาส์/การมอง
                float2 aim = normalize(_AimDir.xy + float2(0.0, 0.00001));
                float2 dir = dist > 0.0001 ? (delta / dist) : aim;
                float align = dot(dir, aim);
                float angleVis = smoothstep(_ConeOuterCos, _ConeInnerCos, align);
                float rangeVis = 1.0 - smoothstep(_ConeRange * 0.68, max(_ConeRange, 0.001), dist);
                float coneVis = angleVis * rangeVis;

                float visibility = saturate(max(nearVis, coneVis));
                float alpha = (1.0 - visibility) * _DarknessColor.a * _Intensity;
                return fixed4(_DarknessColor.rgb, alpha);
            }
            ENDCG
        }
    }
    Fallback Off
}
