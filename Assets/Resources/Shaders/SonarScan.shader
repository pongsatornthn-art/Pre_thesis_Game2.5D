// [2026-12-18 นา] คลื่นโซนาตอนกด Q สแกน (มุม FPS) — วงคลื่นวิ่งออกจากกล้องไปตามพื้นผิวจริงในฉาก (อ่าน Depth Texture ของ URP)
// แปะบน Quad หน้ากล้อง (SonarScanEffect จัดตำแหน่งให้) · ต้องเปิด Depth Texture ใน PC_RPAsset (เปิดอยู่แล้ว)
Shader "Custom/SonarScan"
{
    Properties
    {
        [HDR] _Color ("Wave Color", Color) = (0.6, 0.85, 1.0, 1.0)
        _Radius ("Radius (m)", Float) = 0
        _Band ("Wave Front Width (m)", Float) = 0.25
        _Trail ("Trail Length (m)", Float) = 1.2
        _TrailStrength ("Trail Strength", Range(0, 1)) = 0.2
        _MaxRange ("Max Range (m)", Float) = 10
        _Fade ("Fade", Range(0, 1)) = 1
        _Origin ("Origin (world)", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+100" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "SonarScan"
            ZWrite Off
            ZTest Always
            Cull Off
            Blend One One   // บวกแสง — ห้องมืดก็เห็นคลื่น

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Radius;
                float _Band;
                float _Trail;
                float _TrailStrength;
                float _MaxRange;
                float _Fade;
                float4 _Origin;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos  : TEXCOORD1;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.screenPos = ComputeScreenPos(o.positionCS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.screenPos.xy / i.screenPos.w;
                float rawDepth = SampleSceneDepth(uv);
                float eyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);

                // ตำแหน่งจริงของพื้นผิวที่พิกเซลนี้มองเห็น (เทียบจากระยะลึก)
                float3 ray = i.positionWS - _WorldSpaceCameraPos;
                float3 camForward = -UNITY_MATRIX_V[2].xyz;
                float3 surfaceWS = _WorldSpaceCameraPos + ray * (eyeDepth / dot(ray, camForward));

                float d = distance(surfaceWS, _Origin.xyz);
                if (d > _MaxRange) return 0;

                float behind = _Radius - d;                                    // > 0 = คลื่นผ่านไปแล้ว
                float front = saturate(1.0 - abs(behind) / max(_Band, 0.001)); // ขอบคลื่นคมๆ
                front *= front;
                float trail = behind > 0 ? saturate(1.0 - behind / max(_Trail, 0.001)) * _TrailStrength : 0;
                float edgeFade = saturate((_MaxRange - d) / (_MaxRange * 0.3)); // ใกล้สุดระยะ = จางลง

                float a = (front + trail) * edgeFade * _Fade;
                return half4(_Color.rgb * a, a);
            }
            ENDHLSL
        }
    }
}
