shader_type canvas_item;
render_mode blend_disabled;
// Ported from the old shader recurse_2.frag. One pass of a feedback smear: Feedback (this node's
// last frame, through a Frame Buffer) is pulled in toward the centre (most in the middle), wobbled
// and lightly blurred, and its hue drifts. The middle of the frame shows the Source in gray; the
// smear shows toward the sides, and less where the Source just changed (Last Source is its
// previous frame). The built-in module "Recurse Smear" wires both loops.

uniform vec2 viewport_size = vec2(1920.0, 1080.0);
uniform sampler2D source : filter_linear, repeat_disable;
uniform bool use_source;
uniform sampler2D feedback : filter_linear, repeat_disable;
uniform bool use_feedback;
uniform float time = 0.0;          // seconds

// The original's coordinates: 0-1 across the frame with y up. Outside 0-1 it mirrors.
vec2 mirror(vec2 p)
{
	p = mod(p, 2.0);
	return vec2(p.x <= 1.0 ? p.x : 2.0 - p.x, p.y <= 1.0 ? p.y : 2.0 - p.y);
}

vec3 sample_at(sampler2D tex, vec2 p)
{
	p = mirror(p);
	return texture(tex, vec2(p.x, 1.0 - p.y)).rgb;
}

vec3 sample_source(vec2 p) { return use_source ? sample_at(source, p) : vec3(0.0); }
vec3 sample_feedback(vec2 p) { return use_feedback ? sample_at(feedback, p) : vec3(0.0); }

float luma(vec3 c) { return dot(c, vec3(0.22, 0.71, 0.07)); }
vec2 cs(float angle) { return vec2(cos(angle), sin(angle)); }

vec3 rgb2hsv(vec3 c)
{
	vec4 K = vec4(0.0, -1.0 / 3.0, 2.0 / 3.0, -1.0);
	vec4 p = mix(vec4(c.bg, K.wz), vec4(c.gb, K.xy), step(c.b, c.g));
	vec4 q = mix(vec4(p.xyw, c.r), vec4(c.r, p.yzx), step(p.x, c.r));
	float d = q.x - min(q.w, q.y);
	float e = 1.0e-10;
	return vec3(abs(q.z + (q.w - q.y) / (6.0 * d + e)), d / (q.x + e), q.x);
}

vec3 hsv2rgb(vec3 c)
{
	vec4 K = vec4(1.0, 2.0 / 3.0, 1.0 / 3.0, 3.0);
	vec3 p = abs(fract(c.xxx + K.xyz) * 6.0 - K.www);
	return c.z * mix(K.xxx, clamp(p - K.xxx, 0.0, 1.0), c.y);
}

uniform sampler2D last_source : filter_linear, repeat_disable;
uniform bool use_last_source;
uniform float rotate = 1.0;
uniform float shift = 1.0;

void fragment()
{
	vec2 p = vec2(UV.x, 1.0 - UV.y);
	vec2 uv = (p - 0.5) * 2.0 * vec2(viewport_size.x / viewport_size.y, 1.0);
	float g = use_source ? luma(sample_source(p)) : 0.5;
	float last_g = use_last_source ? luma(sample_at(last_source, p)) : 0.0;
	float zoom = pow(0.9, 1.0 - smoothstep(0.2, 3.0, abs(uv.x)));
	vec2 v = p - 0.5;
	float r = length(v);
	vec2 unit = cs(atan(v.y, v.x) + PI / 120.0 * cos(r * PI * 4.0 + time / 2.0) - rotate * PI / 120.0 * sin(r * PI * 5.0 - time / 3.0));
	vec3 last = sample_feedback(0.5 + r * zoom * unit);
	last += sample_feedback(0.5 + r * zoom * 0.999 * unit) * 0.5;
	last += sample_feedback(0.5 + r * zoom * 1.001 * unit) * 0.5;
	last /= 2.0;
	vec3 hsv = rgb2hsv(last);
	float change = 0.02 + 0.98 * abs(g - last_g);
	if (hsv.g < shift * change) hsv.r = mod(time / 10.0, 1.0);
	last = hsv2rgb(vec3(mod(hsv.r + shift * change / 10.0, 1.0), max(0.01, pow(hsv.g, pow(0.98, shift))), hsv.b));
	COLOR = vec4(mix(vec3(g), last, smoothstep(0.0, 0.5, abs(uv.x)) * (1.0 - change)), 1.0);
}
