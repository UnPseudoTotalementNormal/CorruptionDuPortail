// Bakes the shadow of a small piece of interface (the day's counters) in its own shape, once each time it changes: its
// silhouette, blurred copies of it falling down, and a soft veil around it. Never drawn on screen itself: ShapeShadow
// runs the passes, and the result (black, the shadow in alpha) is shown by a plain UI image.
Shader "Hidden/UI/ShapeShadowBake"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
    }

    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        CGINCLUDE
        #include "UnityCG.cginc"

        struct appdata
        {
            float4 vertex : POSITION;
            float4 color : COLOR;
            float2 uv : TEXCOORD0;
        };

        struct v2f
        {
            float4 vertex : SV_POSITION;
            float4 color : COLOR;
            float2 uv : TEXCOORD0;
        };

        sampler2D _MainTex;

        v2f vert(appdata v)
        {
            v2f o;
            o.vertex = UnityObjectToClipPos(v.vertex);
            o.color = v.color;
            o.uv = v.uv;
            return o;
        }
        ENDCG

        // 0: the silhouette of an image.
        Pass
        {
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target
            {
                return (tex2D(_MainTex, i.uv).a * i.color.a).xxxx;
            }
            ENDCG
        }

        // 1: the silhouette of a text (TextMesh Pro's distance field atlas).
        Pass
        {
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target
            {
                float d = tex2D(_MainTex, i.uv).a;
                float w = max(fwidth(d), 0.02);
                return (smoothstep(0.5 - w, 0.5 + w, d) * i.color.a).xxxx;
            }
            ENDCG
        }

        // 2: a Gaussian blur along _Axis (one texel, in uv), read _Shift further (uv).
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float2 _Axis;
            float2 _Shift;
            float _Sigma;
            float4 frag(v2f i) : SV_Target
            {
                const int Reach = 40;
                float sum = 0, weights = 0;
                [loop] for (int k = -Reach; k <= Reach; k++)
                {
                    float weight = exp(-(k * k) / (2 * _Sigma * _Sigma));
                    float2 uv = i.uv + _Shift + _Axis * k;
                    float inside = all(uv >= 0) && all(uv <= 1) ? 1 : 0;
                    sum += tex2Dlod(_MainTex, float4(uv, 0, 0)).r * weight * inside;
                    weights += weight;
                }
                return (sum / weights).xxxx;
            }
            ENDCG
        }

        // 3: laid over what is already there, _Strength strong.
        Pass
        {
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float _Strength;
            float4 frag(v2f i) : SV_Target
            {
                return (tex2D(_MainTex, i.uv).r * _Strength).xxxx;
            }
            ENDCG
        }

        // 4: the shadow to show: the shape's shadows (_MainTex) and the veil (_Veil, the wide blur of the shape), black.
        // _Gamma: strengths are chosen for a picture blended as displayed; in linear light the same black needs more alpha.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            sampler2D _Veil;
            float _VeilGain;
            float _VeilStrength;
            float _Gamma;
            float4 frag(v2f i) : SV_Target
            {
                float veil = (1 - exp(-_VeilGain * tex2D(_Veil, i.uv).r)) * _VeilStrength;
                float clear = (1 - saturate(tex2D(_MainTex, i.uv).r)) * (1 - veil);
                return float4(0, 0, 0, 1 - pow(max(clear, 0), _Gamma));
            }
            ENDCG
        }
    }
}
