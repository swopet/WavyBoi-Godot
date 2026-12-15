shader_type canvas_item;
render_mode blend_disabled;
// Swirls the image around the centre wherever it is bright: brighter parts twist further and
// show a rotated, stretched, drifting copy. Phase turns and drifts it (one cycle = 16 s at the
// original's speed, and it loops); Bass (wire Audio Band) slides the copy sideways. Ported from
// the old shader lum_rotate.frag.

uniform vec2 viewport_size = vec2(1920.0, 1080.0);
uniform sampler2D source : filter_linear, repeat_disable;
uniform bool use_source;

// The original's coordinates: 0-1 across the frame with y up. Outside 0-1 it mirrors.
vec2 mirror(vec2 p)
{
	p = mod(p, 2.0);
	return vec2(p.x <= 1.0 ? p.x : 2.0 - p.x, p.y <= 1.0 ? p.y : 2.0 - p.y);
}

vec3 sample_source(vec2 p)
{
	if (!use_source) return vec3(0.0);
	p = mirror(p);
	return texture(source, vec2(p.x, 1.0 - p.y)).rgb;
}

float luma(vec3 c) { return dot(c, vec3(0.22, 0.71, 0.07)); }

uniform float phase = 0.0;
uniform float twist = 1.0;
uniform float stretch = 4.0;
uniform float bass = 0.0;

void fragment()
{
	vec2 p = vec2(UV.x, 1.0 - UV.y);
	vec2 uv = (p - 0.5) * 2.0 * vec2(viewport_size.x / viewport_size.y, 1.0);
	vec3 col = sample_source(p);
	float g = luma(col);
	float t = fract(phase) * 16.0;
	float r = length(uv);
	float angle = atan(uv.y, uv.x) + r * PI * twist * smoothstep(0.0, 1.0, g) - t * PI / 8.0 + PI / 4.0;
	vec2 q = r * vec2(cos(angle), sin(angle)) - vec2(t / 8.0 + uv.x * stretch + smoothstep(0.0, 0.5, bass), 1.0);
	COLOR = vec4(mix(col, sample_source(q), g), 1.0);
}
