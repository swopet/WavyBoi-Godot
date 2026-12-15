// Blending between two colours, in one of three spaces chosen by blend_space:
//   0 OKLab: perceptually even (no muddy or over-dark middles). The default.
//   1 HSV:   sweeps round the hue wheel the short way.
//   2 RGB:   a straight mix of the sRGB values (the look before OKLab).
// OKLab is Björn Ottosson's (2020, https://bottosson.github.io/posts/oklab/); the constants
// match color-space.io's oklab.js (CC0).
// Colours are taken as sRGB (gamma-encoded), as canvas_item shaders see them.

uniform int blend_space = 0;

vec3 cb_srgb_to_linear(vec3 c)
{
	c = max(c, vec3(0.0));
	return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

vec3 cb_linear_to_srgb(vec3 c)
{
	c = max(c, vec3(0.0));
	return mix(c * 12.92, 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055, step(vec3(0.0031308), c));
}

vec3 cb_srgb_to_oklab(vec3 c)
{
	c = cb_srgb_to_linear(c);
	vec3 lms = vec3(
		0.4122214708 * c.r + 0.5363325363 * c.g + 0.0514459929 * c.b,
		0.2119034982 * c.r + 0.6806995451 * c.g + 0.1073969566 * c.b,
		0.0883024619 * c.r + 0.2817188376 * c.g + 0.6299787005 * c.b);
	lms = sign(lms) * pow(abs(lms), vec3(1.0 / 3.0));
	return vec3(
		0.2104542553 * lms.x + 0.7936177850 * lms.y - 0.0040720468 * lms.z,
		1.9779984951 * lms.x - 2.4285922050 * lms.y + 0.4505937099 * lms.z,
		0.0259040371 * lms.x + 0.7827717662 * lms.y - 0.8086757660 * lms.z);
}

vec3 cb_oklab_to_srgb(vec3 lab)
{
	vec3 lms = vec3(
		lab.x + 0.3963377774 * lab.y + 0.2158037573 * lab.z,
		lab.x - 0.1055613458 * lab.y - 0.0638541728 * lab.z,
		lab.x - 0.0894841775 * lab.y - 1.2914855480 * lab.z);
	lms = lms * lms * lms;
	return cb_linear_to_srgb(vec3(
		 4.0767416621 * lms.x - 3.3077115913 * lms.y + 0.2309699292 * lms.z,
		-1.2684380046 * lms.x + 2.6097574011 * lms.y - 0.3413193965 * lms.z,
		-0.0041960863 * lms.x - 0.7034186147 * lms.y + 1.7076147010 * lms.z));
}

vec3 cb_rgb_to_hsv(vec3 c)
{
	vec4 K = vec4(0.0, -1.0 / 3.0, 2.0 / 3.0, -1.0);
	vec4 p = mix(vec4(c.bg, K.wz), vec4(c.gb, K.xy), step(c.b, c.g));
	vec4 q = mix(vec4(p.xyw, c.r), vec4(c.r, p.yzx), step(p.x, c.r));
	float d = q.x - min(q.w, q.y);
	float e = 1.0e-10;
	return vec3(abs(q.z + (q.w - q.y) / (6.0 * d + e)), d / (q.x + e), q.x);
}

vec3 cb_hsv_to_rgb(vec3 c)
{
	vec4 K = vec4(1.0, 2.0 / 3.0, 1.0 / 3.0, 3.0);
	vec3 p = abs(fract(c.xxx + K.xyz) * 6.0 - K.www);
	return c.z * mix(K.xxx, clamp(p - K.xxx, 0.0, 1.0), c.y);
}

vec3 blend_colors(vec3 a, vec3 b, float t)
{
	if (blend_space == 2) return mix(a, b, t);
	if (blend_space == 1)
	{
		vec3 ha = cb_rgb_to_hsv(a);
		vec3 hb = cb_rgb_to_hsv(b);
		// A grey has no hue of its own: borrow the other's, so grey to red doesn't pass through other
		// hues. Black has no saturation either: black to red goes through dark red, not dull pink.
		if (ha.z < 1e-4) ha.y = hb.y;
		if (hb.z < 1e-4) hb.y = ha.y;
		if (ha.y < 1e-4) ha.x = hb.x;
		if (hb.y < 1e-4) hb.x = ha.x;
		float dh = hb.x - ha.x;
		dh -= round(dh);   // the short way round
		return cb_hsv_to_rgb(vec3(fract(ha.x + dh * t), mix(ha.yz, hb.yz, t)));
	}
	return cb_oklab_to_srgb(mix(cb_srgb_to_oklab(a), cb_srgb_to_oklab(b), t));
}

vec4 blend_colors(vec4 a, vec4 b, float t)
{
	return vec4(blend_colors(a.rgb, b.rgb, t), mix(a.a, b.a, t));
}
