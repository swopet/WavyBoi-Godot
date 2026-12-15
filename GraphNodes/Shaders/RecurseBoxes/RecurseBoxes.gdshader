shader_type canvas_item;
render_mode blend_disabled;
// Ported from the old shader recurse_1.frag. One pass of a feedback tunnel: Feedback (this node's
// last frame, through a Frame Buffer) is zoomed in a little and wobbled, then shown through a grid
// of swirled boxes sized by the Source's brightness: inside a box bright parts show the tunnel,
// outside dark parts do. The tunnel's hue drifts where the Source is bright.
// The built-in module "Recurse Boxes" wires the loop.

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

uniform float scale_amount = 1.0;  // the original's scale_val
uniform float rotate = 1.0;
uniform float shift = 1.0;
uniform float bass = 0.0;

float sdBox(vec2 p, vec2 b)
{
	vec2 d = abs(p) - b;
	return length(max(d, 0.0)) + min(max(d.x, d.y), 0.0);
}

void fragment()
{
	vec2 p = vec2(UV.x, 1.0 - UV.y);
	vec2 uv = (p - 0.5) * 2.0 * vec2(viewport_size.x / viewport_size.y, 1.0);
	float scale = max(0.5 + scale_amount + scale_amount * cos(time / 8.0), 0.0001);
	float g = use_source ? luma(sample_source(p)) : 0.5;
	vec2 m = mod(uv * scale, 2.0) - 1.0;
	m = length(m) * cs(atan(m.y, m.x) + bass * PI + length(uv) / scale * 4.0 * PI);
	float d = sdBox(m, vec2(g));
	float zoom = 1.0 + (0.01 + 0.009999 * cos(time));
	vec2 v = p - 0.5;
	vec2 unit = cs(atan(v.y, v.x) + rotate * PI / 30.0 * sin(bass * PI + length(v) * PI * 2.0 + time / 10.0));
	vec3 col = mix(sample_source(p), sample_feedback(0.5 + length(v) * zoom * unit), d < 0.0 ? g : 1.0 - g);
	vec3 hsv = rgb2hsv(col);
	col = hsv2rgb(vec3(mod(hsv.r + shift * (0.5 - 0.5 * cos(g * PI)) / (60.0 - bass * 58.0), 1.0), hsv.gb));
	COLOR = vec4(col, 1.0);
}
