// The day's sky photo as the camera sees it: the same cube map as Skybox/Cubemap, shifted towards blue
// overhead and left as it is at the horizon, so the hills and the haze keep their colour. Only the main
// camera draws this; light and reflections still come from the untinted photo.
Shader "OctoDrive/Blue Sky"
{
    Properties
    {
        _Tint ("Tint", Color) = (0.5, 0.5, 0.5, 0.5)
        [Gamma] _Exposure ("Exposure", Range(0, 8)) = 1.0
        _Rotation ("Rotation", Range(0, 360)) = 0
        [NoScaleOffset] _Tex ("Cubemap (HDR)", Cube) = "grey" {}
        _Zenith ("Overhead colour shift", Color) = (0.54, 0.60, 1.0, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            samplerCUBE _Tex;
            half4 _Tex_HDR;
            half4 _Tint;
            half _Exposure;
            float _Rotation;
            half4 _Zenith;

            float3 RotateAroundY(float3 v, float degrees)
            {
                float a = degrees * UNITY_PI / 180.0;
                float s, c;
                sincos(a, s, c);
                float2x2 m = float2x2(c, -s, s, c);
                return float3(mul(m, v.xz), v.y).xzy;
            }

            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(RotateAroundY(v.vertex.xyz, _Rotation));
                o.dir = v.vertex.xyz;
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                half3 c = DecodeHDR(texCUBE(_Tex, i.dir), _Tex_HDR);
                c = c * _Tint.rgb * unity_ColorSpaceDouble.rgb * _Exposure;
                float up = normalize(i.dir).y;
                // Hills (just above the horizon) keep their colour; the sky over them is a pale blue rather than
                // the photo's white haze, deepening overhead.
                half3 low = lerp(half3(1, 1, 1), half3(0.80, 0.88, 1.0), smoothstep(0.035, 0.09, up));
                c *= lerp(low, _Zenith.rgb, smoothstep(0.06, 0.48, up));
                return half4(c, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
