shader_type canvas_item;
// Ported from the Processing sketch "circles". One ring at a time grows on top of a snapshot of
// the picture taken when the ring started: outside the ring the snapshot is pushed outward and
// turned one way, inside it is pulled inward and turned the other way, with a slight radial blur.
// The ring itself is a black band with a glowing outline whose edges wobble with noise. The node
// (RingWarp.cs) steps the rings around a circle of positions and retakes the snapshot each time,
// so the warps pile up into swirling layers. Sizes are in pixels of a 1200 px short side, like
// the sketch, scaled to the frame.

uniform vec2 viewport_size = vec2(1920.0, 1080.0);
uniform sampler2D texture0 : filter_nearest, repeat_disable;   // optional Source, mixed into the snapshot
uniform bool use_texture0;
uniform sampler2D texture1 : filter_nearest, repeat_disable;   // the snapshot (set by the node)
uniform bool use_texture1;
uniform float source_mix = 0.2;
uniform vec2 center = vec2(960.0, 540.0);   // pixels
uniform float radius = 100.0;               // the ring's full-grown radius, pixels
uniform float ring_width = 0.0;             // the band's current width, pixels
uniform float prog = 0.0;                   // eased growth, 0-1
uniform float twist = 0.0924;               // radians turned at full growth (the sketch: PI/34)
uniform float wobble = 1.0;
uniform vec4 ring_color : source_color = vec4(1.0);
#include "res://GraphNodes/Shaders/ColorBlend.gdshaderinc"


// value noise in the manner of Processing's noise(): 4 octaves, halving, cosine-eased, about 0-1
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float value_noise(vec2 p)
{
	vec2 i = floor(p);
	vec2 f = 0.5 - 0.5 * cos(fract(p) * PI);
	float a = hash(i), b = hash(i + vec2(1.0, 0.0)), c = hash(i + vec2(0.0, 1.0)), d = hash(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}
float noise(vec2 p)
{
	float total = 0.0, amp = 0.5;
	for (int o = 0; o < 4; o++) { total += amp * value_noise(p); p *= 2.0; amp *= 0.5; }
	return total;
}

vec3 feed(vec2 px)
{
	if (px.x < 0.0 || px.y < 0.0 || px.x >= viewport_size.x || px.y >= viewport_size.y) return vec3(0.0);
	vec2 uv = (floor(px) + 0.5) / viewport_size;
	vec3 c = use_texture1 ? texture(texture1, uv).rgb : vec3(0.0);
	if (use_texture0) c = mix(c, texture(texture0, uv).rgb, source_mix);
	return c;
}

void fragment()
{
	vec2 p = floor(UV * viewport_size);          // whole pixels, y down, like the sketch
	float s = min(viewport_size.x, viewport_size.y) / 1200.0;
	float temp_radius = radius / 2.0 + prog * radius / 2.0;
	float inner = temp_radius - ring_width / 2.0;
	float outer = temp_radius + ring_width / 2.0;
	vec2 d = p - center;
	float len = length(d);
	float r = len + noise(vec2(p.x / (5.0 * s), p.y / (15.0 * s))) * (5.0 + prog * 10.0) * s * wobble;

	float r_ = min(abs(r - inner), abs(r - outer));
	float edge = (0.4 + 2.0 * prog) * s;
	float glow = r_ <= edge ? 1.0 - smoothstep(0.0, edge, r_) : 0.0;

	vec3 col = vec3(0.0);   // inside the band: black
	if (r > outer || r < inner)
	{
		bool outside = r > outer;
		float scale = temp_radius / max(outside ? outer : inner, 1e-3);
		float d_mag = len * scale;
		float angle = atan(d.y, d.x) + (outside ? 1.0 : -1.0) * prog * twist;
		vec2 dir = vec2(cos(angle), sin(angle));
		vec3 c = feed(center + dir * d_mag);
		vec3 blur = mix(feed(center + dir * (d_mag - s)), feed(center + dir * (d_mag + s)), 0.5);
		col = mix(c, blur, 0.2);
	}
	COLOR = vec4(blend_colors(col, ring_color.rgb, glow), 1.0);
}
