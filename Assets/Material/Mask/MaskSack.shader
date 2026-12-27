// The inside of the cat mask: a burlap sack with two small eye holes and hand-sewn seams,
// drawn over the whole screen. Sizes are in screen heights, so the eyes stay round on any screen.
// MaskFilter sets the _MaskSack... globals every frame; everything else is a look setting.
Shader "UI/MaskSack"
{
	Properties
	{
		[HideInInspector] _MainTex ("Unused (set by the UI)", 2D) = "white" {}
		[Header(Eye holes)]
		_EyeWidth ("Eye width", Range(0.1, 1)) = 0.52
		_EyeHeight ("Eye height", Range(0.1, 1)) = 0.45
		_EyeGap ("Cloth between the eyes", Range(0, 0.4)) = 0.08
		_EyeTilt ("Tilt (outer corners up, degrees)", Range(-30, 30)) = 9
		_EyeY ("Vertical position", Range(-0.3, 0.3)) = 0.01
		_Ragged ("Uneven cut", Range(0, 0.1)) = 0.012
		_Fray ("Loose thread length", Range(0, 0.1)) = 0.006
		_Outline ("Dark edge width", Range(0, 0.03)) = 0.007
		_EdgeShadow ("Shadow inside the holes", Range(0, 1)) = 0.55

		[Header(Cloth)]
		_ClothTex ("Cloth texture (optional)", 2D) = "white" {}
		_ClothColor ("Cloth colour", Color) = (0.66, 0.49, 0.30, 1)
		_Threads ("Threads per screen height", Range(20, 160)) = 74
		_WeaveStrength ("Weave strength (0 = texture only)", Range(0, 1)) = 1
		_Brush ("Brush strokes", Range(0, 1)) = 0
		_StitchColor ("Stitches and dark edge colour", Color) = (0.27, 0.11, 0.05, 1)
		_Stitches ("Stitches", Range(0, 1)) = 0.9
		_Folds ("Folds", Range(0, 1)) = 0.6
		_LightLeak ("Light through the weave", Range(0, 1)) = 0.35

		[Header(Light)]
		_Inside ("Brightness far from the eyes", Range(0, 1)) = 0.13
		_Rim ("Brightness at the eyes", Range(0, 2)) = 0.72
		_RimWidth ("Rim light width", Range(0.02, 0.6)) = 0.16
	}

	SubShader
	{
		Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
		Cull Off
		ZWrite Off
		ZTest [unity_GUIZTestMode]
		Blend SrcAlpha OneMinusSrcAlpha

		Pass
		{
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0
			#include "UnityCG.cginc"

			sampler2D _ClothTex;
			float4 _ClothTex_ST;
			float4 _ClothColor, _StitchColor;
			float _EyeWidth, _EyeHeight, _EyeGap, _EyeTilt, _EyeY, _Ragged, _Fray, _Outline, _EdgeShadow;
			float _Brush, _Stitches;
			float _Threads, _WeaveStrength, _Folds, _LightLeak, _Inside, _Rim, _RimWidth;

			float _MaskSackWear;	// 0 = above the screen, 1 = on
			float4 _MaskSackSway;	// xy: drift in screen heights
			float4 _MaskSackView;	// x: aspect, y: breath

			// Worn, the sack's open end hangs this far below the middle: just out of view.
			static const float HemY = -0.64;
			// How far the sack is lifted when it is off: its open end is then above the screen.
			static const float Lift = 1.24;

			struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

			v2f vert(appdata_base v)
			{
				v2f o;
				o.pos = UnityObjectToClipPos(v.vertex);
				o.uv = v.texcoord.xy;
				return o;
			}

			float hash(float2 p)
			{
				float3 q = frac(float3(p.xyx) * 0.1031);
				q += dot(q, q.yzx + 33.33);
				return frac((q.x + q.y) * q.z);
			}

			float noise(float2 at)
			{
				// precise: otherwise floor and fraction can round differently on a cell border,
				// which draws a thin line across the cloth.
				precise float2 p = at;
				precise float2 i = floor(p);
				precise float2 f = saturate(p - i);
				f = f * f * (3 - 2 * f);
				return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x),
					lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y);
			}

			// Hanging cloth: folds run mostly up and down, with a few slanted ones.
			float folds(float2 p)
			{
				float n = noise(float2(p.x * 5 + p.y * 0.9, p.y * 0.8 + 3));
				n += 0.5 * noise(float2(p.x * 11 - p.y * 2.6, p.y * 1.7 + 11));
				n += 0.25 * noise(float2(p.x * 23 + p.y * 3, p.y * 4 + 27));
				return n / 1.75;
			}

			// Distance to a line from a to b.
			float segment(float2 p, float2 a, float2 b)
			{
				float2 pa = p - a, ba = b - a;
				return length(pa - ba * saturate(dot(pa, ba) / dot(ba, ba)));
			}

			// Hand-sewn thread: a dashed seam down the middle of the face, and a mended spot on a cheek and an ear.
			float stitches(float2 c)
			{
				// Down the middle, but not over the narrow cloth between the eyes.
				float period = 0.085;
				float id = floor(c.y / period);
				float2 p = float2(c.x + 0.01 * sin(c.y * 8) + (hash(float2(id, 8)) - 0.5) * 0.008, (frac(c.y / period) - 0.5) * period);
				float slant = (hash(float2(id, 9)) - 0.5) * 0.014;
				float d = segment(p, float2(-slant, -0.022), float2(slant, 0.022));
				d += 1 - step(0.17, abs(c.y - _EyeY));

				d = min(d, segment(c, float2(0.63, -0.30), float2(0.70, -0.27)));
				d = min(d, segment(c, float2(0.61, -0.345), float2(0.69, -0.32)));
				d = min(d, segment(c, float2(0.64, -0.385), float2(0.70, -0.37)));
				d = min(d, segment(c, float2(-0.60, 0.43), float2(-0.53, 0.34)));
				d = min(d, segment(c, float2(-0.55, 0.45), float2(-0.49, 0.37)));
				return d;
			}

			float4 frag(v2f i) : SV_Target
			{
				float aspect = max(_MaskSackView.x, 0.1);
				float off = 1 - _MaskSackWear;

				// c: position on the cloth, in screen heights from its middle.
				float2 c = (i.uv - 0.5) * float2(aspect, 1) - _MaskSackSway.xy;
				c.y -= off * Lift;
				// Bunched up while it is pulled down, smooth once it is on.
				float bunch = saturate(off * 1.6);
				c.x += (noise(float2(c.x * 3, c.y * 5 + 40)) - 0.5) * 0.12 * bunch;

				// --- Eye holes: signed distance, negative inside. One eye, mirrored to the other side.
				float2 radius = 0.5 * float2(_EyeWidth, _EyeHeight) * (1 + _MaskSackView.y);
				float side = c.x < 0 ? -1 : 1;
				float2 h = float2(abs(c.x) - 0.5 * (_EyeWidth + _EyeGap), c.y - _EyeY);
				radius *= lerp(1, float2(0.9, 0.75), bunch);
				float tiltSin, tiltCos;
				sincos(radians(_EyeTilt), tiltSin, tiltCos);
				float2 eye = float2(h.x * tiltCos + h.y * tiltSin, h.y * tiltCos - h.x * tiltSin);
				float2 e = abs(eye) / radius;
				float hole = (pow(pow(e.x, 2.2) + pow(e.y, 2.2), 1 / 2.2) - 1) * min(radius.x, radius.y);
				// Noise from the cloth position, so the two eyes are cut differently.
				hole += (noise(c * 5 + 7) - 0.5) * _Ragged * 2 + (noise(c * 17 + 3) - 0.5) * _Ragged * 0.6;

				// --- Open end of the sack: positive below it.
				float hem = HemY + 0.05 * c.x * c.x + (noise(float2(c.x * 4, 5)) - 0.5) * 0.06;
				float hemDist = hem - c.y;

				// Distance into the cloth from its nearest edge; negative where there is none.
				float cloth = min(hole, -hemDist);

				// --- Weave: threads going over and under each other.
				float2 q = c * _Threads + (float2(noise(c * 7), noise(c * 7 + 50)) - 0.5) * 1.6;
				float2 cell = floor(q);
				float2 f = (frac(q) - 0.5) * 2;
				float2 thread = saturate(1 - f * f);
				float over = 0.5 + 0.5 * cos(UNITY_PI * (q.y + cell.x - 0.5));
				float under = 0.5 + 0.5 * cos(UNITY_PI * (q.x + cell.y + 0.5));
				float up = thread.x * (0.35 + 0.65 * over) * lerp(0.75, 1.1, hash(float2(cell.x, 1)));
				float across = thread.y * (0.35 + 0.65 * under) * lerp(0.75, 1.1, hash(float2(cell.y, 2)));
				float weave = max(up, across);

				// --- Cut edge: single threads stick out past it, each by its own length.
				float2 outward = normalize(eye / (radius * radius) + 1e-5);
				float2 loose = _Fray * float2(hash(float2(cell.y, h.x > 0 ? 3 * side : 4 * side)), hash(float2(cell.x, h.y > 0 ? 5 : 6)));
				loose *= loose / max(_Fray, 1e-4);
				float aa = fwidth(c.y) * 1.2;
				float solid = smoothstep(-aa, aa, cloth);
				float sideways = smoothstep(-aa, aa, cloth + loose.x * abs(outward.x)) * smoothstep(0.35, 0.7, thread.y);
				float upright = smoothstep(-aa, aa, cloth + max(loose.y * abs(outward.y), hole > 0 ? loose.y : 0)) * smoothstep(0.35, 0.7, thread.x);
				float cover = max(solid, max(sideways, upright));

				// --- Light: comes in through the eyes and the open end, and catches the folds.
				float depth = max(cloth, 0);
				float light = lerp(_Inside, _Rim, exp(-depth / _RimWidth));
				float fold = folds(c);
				float slope = (folds(c + float2(0.012, 0.004)) - fold) * 14;
				light *= lerp(1, clamp(saturate(0.25 + fold * 1.1) + slope, 0.12, 1.5), _Folds * lerp(1, 1.3, bunch));
				// The cut itself is thick: a bright lip, then a crease behind it.
				light *= 1 + 0.45 * smoothstep(0.012, 0.002, depth) - 0.3 * smoothstep(0.012, 0.02, depth) * smoothstep(0.045, 0.02, depth);

				float3 col = _ClothColor.rgb * tex2D(_ClothTex, TRANSFORM_TEX(c, _ClothTex)).rgb;
				col *= lerp(1, 0.25 + 0.95 * weave, _WeaveStrength);
				col *= lerp(0.8, 1.15, noise(c * 9 + 90));
				// Slanted dry-brush strokes, like the painted menu art.
				float strokes = noise(float2(c.x * 9 + c.y * 5, (c.y - c.x * 0.5) * 95)) * 0.6 + noise(float2(c.x * 21 + c.y * 9, (c.y - c.x * 0.5) * 210)) * 0.4;
				col *= 1 + (strokes - 0.5) * 0.55 * _Brush;
				col *= max(light, 0);

				// Dark drawn line around each edge, a little thicker in places, and the stitches.
				float ink = _Outline * lerp(0.5, 1.5, noise(c * 6 + 60));
				float dark = 1 - smoothstep(ink - aa, ink + aa, depth);
				dark = max(dark * step(1e-5, _Outline) * 0.85, _Stitches * smoothstep(0.0065, 0.0035, stitches(c)));
				col = lerp(col, _StitchColor.rgb * lerp(0.5, 1, saturate(light)), dark);

				float gap = smoothstep(0.42, 0.12, weave) * _WeaveStrength;
				float clothAlpha = cover * (1 - gap * _LightLeak * solid);

				// --- Soft shadow the cloth throws over the view, just past its edges.
				float shadow = _EdgeShadow * exp(min(cloth, 0) / 0.05) * (1 - clothAlpha);
				// Gaps in the cloth show the scene, not the shadow.
				shadow *= 1 - solid;

				float alpha = clothAlpha + shadow;
				return float4(col * clothAlpha / max(alpha, 1e-4), alpha);
			}
			ENDCG
		}
	}
}
