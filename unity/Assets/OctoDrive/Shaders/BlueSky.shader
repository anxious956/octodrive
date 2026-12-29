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
        _ClearSky ("Clear blue gradient", Range(0, 1)) = 0.5
        _Hills ("Far hills paled by the air", Range(0, 1)) = 1
        _Far ("Their colour", Color) = (0.76, 0.80, 0.86, 1)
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
            half _ClearSky;
            half _Hills;
            half4 _Far;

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
                // A clear summer sky: the photo's white haze above the hills gives way to a gradient, pale at the
                // horizon and a deep blue overhead. Its brightness follows the photo's, so clouds still show,
                // the horizon taking the photo's brightness and the zenith falling darker (critic, round 53).
                half3 horizon = GammaToLinearSpace(half3(0.75, 0.82, 0.90));
                half3 zenith = GammaToLinearSpace(half3(0.45, 0.57, 0.74)); // 0.30/0.48/0.80 came out royal blue
                half3 grad = lerp(horizon, zenith, smoothstep(0.08, 0.65, up));
                half lum = dot(c, half3(0.2126, 0.7152, 0.0722));
                half3 clear = grad * (lum / dot(horizon, half3(0.2126, 0.7152, 0.0722)));
                c = lerp(c, clear, smoothstep(0.07, 0.16, up) * _ClearSky);
                // The photo's hills are wooded and in the shade: from a street they stood over the city as black walls. Air pales what is
                // far away: whatever is much darker than the sky there goes most of the way to the horizon's colour, less so higher up.
                half l2 = dot(c, half3(0.2126, 0.7152, 0.0722));
                // (Never darker than that, rather than mixed by how dark it is: mixed, the ridge's own half-dark edge stayed as a blue outline.)
                // Only what is darker than the hills are to be: the blue of the sky above them is brighter, and stays.
                half3 far = _Far.rgb * (0.40 + 1.6 * min(l2, 0.14));
                half lf = dot(far, half3(0.2126, 0.7152, 0.0722));
                c = lerp(c, far, _Hills * saturate((lf - l2) / (0.25 * lf)) * (1 - smoothstep(0.30, 0.55, up)));
                return half4(c, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
