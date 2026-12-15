shader_type canvas_item;
render_mode blend_disabled;
// Ripples the image with two sine waves: bright parts wave sideways, dark parts wave up and down,
// and the rippled copy shows through in proportion to brightness. Phase moves the waves (one
// cycle = 32 s at the original's speed, and it loops); Bass (wire Audio Band) shows the rippled
// copy everywhere. Ported from the old shader lum_wave.frag.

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
uniform float x_amount = 0.05;
uniform float y_amount = 0.04;
uniform float bass = 0.0;

void fragment()
{
	vec2 p = vec2(UV.x, 1.0 - UV.y);
	vec3 col = sample_source(p);
	float g = luma(col);
	float t = fract(phase) * 32.0;
	float x_shift = x_amount * cos(p.y * PI * (6.0 + 5.0 * cos(t * PI / 16.0)) + t * PI / 4.0) * g;
	float y_shift = y_amount * sin(p.x * PI * 4.0 + t * PI / 8.0) * (1.0 - g);
	vec3 shifted = sample_source(vec2(p.x - x_shift, p.y - y_shift));
	vec3 result = mix(col, shifted, g);
	COLOR = vec4(mix(result, shifted, smoothstep(0.0, 0.5, bass)), 1.0);
}
