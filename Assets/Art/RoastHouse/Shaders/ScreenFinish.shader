Shader "Hidden/SudalCafe/RoastHouse/Screen Finish"
{
    Properties
    {
        _MainTex ("Source", 2D) = "black" {}
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    #include "RoomLight.cginc"

    sampler2D _MainTex;
    float4 _MainTex_TexelSize;
    sampler2D _InkNormals;
    UNITY_DECLARE_DEPTH_TEXTURE(_InkDepth);
    float4x4 _InkProjInv;
    float4x4 _InkCamToWorld;
    float4 _InkCamPos;
    float4 _InkRes;
    float _InkOrtho;

    float4 ReadInk(float2 uv)
    {
        float4 ink = tex2Dlod(_InkNormals, float4(uv, 0, 0)) * 255;

        return float4(ink.xyz - 128, ink.a);
    }

    float2 ViewDepth(float2 uv)
    {
        float raw = SAMPLE_DEPTH_TEXTURE_LOD(_InkDepth, float4(uv, 0, 0));

    #if !defined(UNITY_REVERSED_Z)
        raw = raw * 2 - 1;
    #endif

        return _InkProjInv._m22_m32 * raw + _InkProjInv._m23_m33;
    }

    float3 ViewPosition(float2 uv)
    {
        float2 zw = ViewDepth(uv);
        float2 xy = (uv * 2 - 1) * _InkProjInv._m00_m11 + _InkProjInv._m03_m13;

        return float3(xy, zw.x) / zw.y;
    }

    float3 PaintView(float2 uv)
    {
        return ViewPosition(uv) * _RoomUnit;
    }

    float4 _BlurDirection;

    float2 BlurShade(float2 centerUV)
    {
        float2 center = tex2D(_MainTex, centerUV).rg;
        float d0 = center.g;
        float depthScale = 30 / max(abs(d0), .2);
        float sum = center.r;
        float weights = 1;

        UNITY_UNROLL
        for (int s = -4; s <= 4; s++)
        {
            if (s == 0) continue;

            float2 uv = centerUV + _BlurDirection.xy * s;
            float2 tap = tex2D(_MainTex, uv).rg;
            float dz = (tap.g - d0) * depthScale;
            float w = exp(-0.1 * s * s - dz * dz);
            sum += tap.r * w;
            weights += w;
        }

        return float2(sum / weights, d0);
    }

    float Noise(float2 pixel)
    {
        return frac(52.9829189 * frac(dot(pixel, float2(.06711056, .00583715))));
    }
    ENDCG

    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment frag

            float _ProjScale;
            float _AOOtter;

            float4 frag(v2f_img i) : SV_Target
            {
                float4 nc = ReadInk(i.uv);

                float3 p = PaintView(i.uv);

                if (nc.a < .5) return float4(1, p.z, 0, 1);

                float3 n = normalize(nc.xyz);
                float r = .42;
                float rPix = _InkOrtho > .5 ? r * _ProjScale : r * _ProjScale / max(-p.z, .1);
                rPix = min(rPix, .12);
                float phi = Noise(i.pos.xy) * 6.2831;
                const float angle = 2.39996;
                const float2x2 turn = float2x2(cos(angle), -sin(angle), sin(angle), cos(angle));
                float2 direction = float2(cos(phi), sin(phi));
                float2 radius = rPix * float2(_InkRes.y / _InkRes.x, 1);
                float occ = 0;

            #if defined(SHADER_API_MOBILE)
                const int maxSamples = 8;
            #else
                const int maxSamples = 12;
            #endif

                int samples = _InkOrtho > .5 ? 6 : maxSamples;

                UNITY_UNROLL
                for (int s = 0; s < maxSamples; s++)
                {
                    if (s >= samples) break;

                    float k = (s + .5) / samples;
                    float2 o = direction * sqrt(k) * radius;
                    direction = mul(turn, direction);
                    float3 v = PaintView(i.uv + o) - p;
                    float d2 = dot(v, v);
                    occ += max(0, dot(n, v) - .012 * (-p.z * .02 + 1)) / (d2 + .02) *
                           (1 - smoothstep(r * r * .6, r * r * 1.4, d2));
                }

                float ao = saturate(1 - occ / samples * .55);

                if (abs(nc.a - 3) < .5) ao = lerp(1, ao, .3);

                if (abs(nc.a - 2) < .5) ao = lerp(1, ao, _AOOtter);

                return float4(ao, p.z, 0, 1);
            }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment frag

            float4 frag(v2f_img i) : SV_Target
            {
                return float4(BlurShade(i.uv), 0, 1);
            }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma multi_compile_local_fragment _ SEPARATE_CONTACT_SHADE LIGHTWEIGHT_FINISH

            float4 _RoomMin;
            float4 _RoomMax;
            float4 _Haze;
            float _ShaftDensity;
            float _ShaftForward;
            float _ShaftBias;

            float2 WindowClearance(float3 world)
            {
                float2 wall = lerp(_RoomMin.xz, _RoomMax.xz, step(0, _RoomSunDir.xz));
                float2 toWall = abs(wall - world.xz);

                return (_RoomCeilingHeight - world.y) * abs(_RoomSunDir.xz) - toWall * _RoomSunDir.y;
            }

            float SunLit(float3 c)
            {
                if (c.x < 0 || c.y < 0 || c.x > 1 || c.y > 1 || c.z > 1) return 0;

                return step(c.z - _ShaftBias, tex2Dlod(_RoomSunDepth, float4(c.xy, 0, 0)).r);
            }

            float3 RoomFog(v2f_img i)
            {
                if (_RoomSunDepthReady < .5) return 0;

                float4 nc = ReadInk(i.uv);
                float3 pv = ViewPosition(i.uv);
                float3 pw = mul(_InkCamToWorld, float4(pv, 1)).xyz;
                float3 ro = _InkOrtho > .5 ? mul(_InkCamToWorld, float4(pv.xy, 0, 1)).xyz : _InkCamPos.xyz;
                float3 rd = pw - ro;
                float tMax = length(rd);
                rd /= tMax;

                if (nc.a < .5) tMax = 60 / _RoomUnit;

                float gap = .08 / _RoomUnit;
                float3 inv = 1 / rd;
                float3 t0 = (_RoomMin.xyz + float3(gap, 0, gap) - ro) * inv;
                float3 t1 = (_RoomMax.xyz - gap - ro) * inv;
                float3 tn = min(t0, t1);
                float3 tf = max(t0, t1);
                float a = max(max(tn.x, tn.y), max(tn.z, 0));
                float b = min(min(tf.x, tf.y), min(tf.z, tMax));

                if (b <= a) return 0;

                float cover = RoomCeilingWeight();
                float3 haze = _Haze.rgb * (b - a) * _RoomUnit;
            #if defined(SHADER_API_MOBILE)
                const int steps = 8;
            #else
                const int steps = 16;
            #endif

                float dt = (b - a) / steps;
                float jitter = Noise(i.pos.xy);
                float3 start = ro + rd * (a + jitter * dt);
                float2 opening = 0;
                float2 last = 0;

                UNITY_BRANCH
                if (cover > 0)
                {
                    opening = WindowClearance(ro + rd * a);
                    last = WindowClearance(ro + rd * b);
                }

                const float scatter = .68;
                float acc = steps * scatter;

                UNITY_BRANCH
                if (cover < 1 || any(max(opening, last) > 0))
                {
                    float2 openingStep = (last - opening) / steps;
                    opening += openingStep * jitter;
                    float3 sunStart = mul(_RoomSunMatrix, float4(start, 1)).xyz;
                    float3 sunStep = mul((float3x3)_RoomSunMatrix, rd * dt);
                    acc = 0;

                    UNITY_UNROLL
                    for (int s = 0; s < steps; s++)
                    {
                        float2 gapToRoof = opening + s * openingStep;
                        float blocked = saturate(1 - max(gapToRoof.x, gapToRoof.y) * 8);
                        acc += lerp(SunLit(sunStart + s * sunStep), scatter, blocked * cover);
                    }
                }

                float mu = dot(rd, _RoomSunDir.xyz);
                float g = _ShaftForward;
                float phaseBase = 1 + g * g - 2 * g * mu;
                float hg = (1 - g * g) * rsqrt(phaseBase) / (phaseBase * 12.566);
                float phase = lerp(.0796, hg, .75);
                float3 shafts = _RoomSunColor.rgb * acc * dt * _RoomUnit * _ShaftDensity * phase * 12.566;

                return shafts + haze;
            }

            float4 frag(v2f_img i) : SV_Target
            {
            #if defined(SEPARATE_CONTACT_SHADE) || defined(LIGHTWEIGHT_FINISH)
                return float4(RoomFog(i), 1);
            #else
                return float4(RoomFog(i), BlurShade(i.uv).r);
            #endif
            }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag

            float _Threshold;

            float4 frag(v2f_img i) : SV_Target
            {
                float3 c = tex2D(_MainTex, i.uv).rgb;
                float l = max(c.r, max(c.g, c.b));
                float k = clamp(l - _Threshold, 0, 1.2);
                k = k * k / (4 * 1.2 + 1e-4) + max(l - _Threshold - 1.2, 0);

                return float4(c * k / max(l, 1e-4), 1);
            }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag

            float4 frag(v2f_img i) : SV_Target
            {
                float2 t = _MainTex_TexelSize.xy;
            #if defined(SHADER_API_MOBILE)
                float2 d = t * (7.0 / 6.0);
                float3 c = tex2D(_MainTex, i.uv).rgb;
                c += tex2D(_MainTex, i.uv - d).rgb + tex2D(_MainTex, i.uv + d).rgb;
                d.x = -d.x;
                c += tex2D(_MainTex, i.uv - d).rgb + tex2D(_MainTex, i.uv + d).rgb;
                c *= .2;
            #else
                float3 c = tex2D(_MainTex, i.uv).rgb * .25;
                c += (tex2D(_MainTex, i.uv + t * float2(-1, -1)).rgb + tex2D(_MainTex, i.uv + t * float2(1, -1)).rgb +
                      tex2D(_MainTex, i.uv + t * float2(-1, 1)).rgb + tex2D(_MainTex, i.uv + t * float2(1, 1)).rgb) *
                     .125;
                c += (tex2D(_MainTex, i.uv + t * float2(-2, 0)).rgb + tex2D(_MainTex, i.uv + t * float2(2, 0)).rgb +
                      tex2D(_MainTex, i.uv + t * float2(0, -2)).rgb + tex2D(_MainTex, i.uv + t * float2(0, 2)).rgb) *
                     .0625;
            #endif

                return float4(c, 1);
            }
            ENDCG
        }

        Pass
        {
            Blend One One

            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag

            float4 frag(v2f_img i) : SV_Target
            {
                float2 phase = frac(i.uv * _MainTex_TexelSize.zw - 0.5);
                float2 weight = 1 + 2 * phase;
                float2 low = i.uv - (phase + (1 - phase) / (4 - weight)) * _MainTex_TexelSize.xy;
                float2 high = i.uv + (1 - phase + phase / weight) * _MainTex_TexelSize.xy;
                weight *= 0.25;

                float3 top = lerp(tex2D(_MainTex, low).rgb, tex2D(_MainTex, float2(high.x, low.y)).rgb, weight.x);
                float3 bottom = lerp(tex2D(_MainTex, float2(low.x, high.y)).rgb, tex2D(_MainTex, high).rgb, weight.x);

                return float4(lerp(top, bottom, weight.y), 1);
            }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma multi_compile_local_fragment _ SEPARATE_CONTACT_SHADE LIGHTWEIGHT_FINISH

            static const float BACKGROUND_INK_CLASS = 6;
            static const float GUEST_INK_CLASS = 8;

            sampler2D _ShadeTex;
            sampler2D _FogTex;
            sampler2D _GlowTex;
            float _LineWidth;
            float _Lines;
            float _AOStrength;
            float _Exposure;
            float _Glow;
            float _Saturation;
            float _Knee;
            float _Vignette;
            float _OtterClean;
            float4 _OtterTint;
            float4 _LineTone;
            float4 _ShadowTint;
            float4 _LiftTint;
            float4 _GainTint;
            float4 _AOTint;
            float4 _Backdrop;

            float3 Shoulder(float3 x)
            {
                float3 k = _Knee;

                return lerp(x, k + (1 - k) * (1 - exp(-(x - k) / (1 - k))), step(k, x));
            }

            float4 frag(v2f_img i) : SV_Target
            {
                float3 col = tex2D(_MainTex, i.uv).rgb;
                float2 uv = i.uv;

            #if UNITY_UV_STARTS_AT_TOP
                if (_MainTex_TexelSize.y < 0) uv.y = 1 - uv.y;
            #endif

                float4 nc = ReadInk(uv);
                float cls = round(nc.a);

                if (cls == GUEST_INK_CLASS) return float4(col, 1);

                UNITY_BRANCH
                if (cls > .5 && cls != BACKGROUND_INK_CLASS && cls != 2 && _Lines > 0)
                {
                    float3 p0 = PaintView(uv);
                    float3 n0 = normalize(nc.xyz);
                    float dist = length(p0);

                    float2 px = _LineWidth * _InkRes.zw;
                    float2 planeStep = 2 * px * _InkProjInv._m00_m11 * n0.xy * _RoomUnit;
                    float2 center = (uv * 2 - 1) * _InkProjInv._m00_m11 + _InkProjInv._m03_m13;
                    float planeCenter = dot(center, n0.xy) * _RoomUnit;
                    float planeDistance = dot(p0, n0);
                    float maxOffset = 0;
                    float crease = 0;

                    float2 threshold = cls > 6.5 ? float2(.05, .11) : float2(.006, .02);
                    float depthScale = rcp(max(-p0.z, .3));

                #if defined(LIGHTWEIGHT_FINISH)
                    const int stepSize = 2;
                #else
                    const int stepSize = 1;
                #endif

                    UNITY_UNROLL
                    for (int s = 0; s < 8; s += stepSize)
                    {
                        float a = s * .7853982;
                        float2 direction = float2(cos(a), sin(a));
                        float2 o = direction * px;
                        float4 ni = ReadInk(uv + o);
                        float ci = round(ni.a);
                        bool excluded = ci == GUEST_INK_CLASS || ci == 2;

                        float2 zw = ViewDepth(uv + o);
                        float invW = rcp(zw.y);
                        float z = zw.x * invW * _RoomUnit;
                        float plane = planeCenter + dot(planeStep, direction);
                        float offset = abs(plane * invW + z * n0.z - planeDistance);
                        float edge = ci == cls ? offset : abs(p0.z) + 1;
                        bool outer = ci == 0 || z <= p0.z - 1e-4;
                        maxOffset = max(maxOffset, outer && !excluded ? edge : 0);

                        if (s == 0 || s == 2)
                        {
                            float c = 1 - dot(n0, normalize(ni.xyz));
                            crease = max(crease, ci == 0 || excluded ? 0 : c);
                        }
                    }

                    float sil = smoothstep(threshold.x, threshold.y, maxOffset * depthScale);
                    crease = smoothstep(.16, .36, crease);
                    float creaseWeight = cls > 3.5 && cls < 4.5 ? 0 : (cls > 6.5 ? 0 : cls > 4.5 ? .35 : .78);
                    float silWeight = cls > 2.5 && cls < 3.5 ? .55 : (cls > 6.5 ? .55 : cls > 4.5 ? .5 : 1);

                    float fade = smoothstep(7, 22, dist);
                    float ink = max(sil * silWeight, crease * creaseWeight) * lerp(1, .5, fade) * _Lines;
                    col = lerp(col, col * _LineTone.rgb, ink);
                }

                float4 fog = tex2D(_FogTex, uv);

            #if !defined(LIGHTWEIGHT_FINISH)
                if (cls > .5 && cls != BACKGROUND_INK_CLASS)
                {
                #if defined(SEPARATE_CONTACT_SHADE)
                    float ao = tex2D(_ShadeTex, uv).r;
                #else
                    float ao = fog.a;
                #endif
                    col *= lerp(_AOTint.rgb, 1, lerp(1, ao, _AOStrength));
                }
            #endif

                if (cls < .5)
                {
                    col = _Backdrop.rgb * (1 - .18 * length(uv - .5));
                }

                float3 raw = col;
                col += fog.rgb;

            #if !defined(LIGHTWEIGHT_FINISH)
                col += tex2D(_GlowTex, uv).rgb * _Glow;
            #endif

                col *= _Exposure;
                col = Shoulder(col);
                float l = dot(col, float3(.2126, .7152, .0722));
                col = lerp(l, col, _Saturation);
                col *= lerp(_ShadowTint.rgb, 1, smoothstep(0, .45, l));
                col = col * _GainTint.rgb + _LiftTint.rgb * (1 - l);

                UNITY_BRANCH
                if (cls == 2 && _OtterClean > 0)
                {
                    col = lerp(col, Shoulder(raw * _Exposure) * _OtterTint.rgb, _OtterClean);
                }

                col *= 1 - _Vignette * smoothstep(.35, 1.05,
                    length((uv - .5) * float2(_InkRes.x / _InkRes.y, 1) * 1.05));
                col = saturate(col);

            #if defined(LIGHTWEIGHT_FINISH)
                return float4(col, 1);
            #else
                float3 display = LinearToGammaSpace(col) + (Noise(i.pos.xy) - .5) / 255;

                return float4(GammaToLinearSpace(saturate(display)), 1);
            #endif
            }
            ENDCG
        }
    }
}
