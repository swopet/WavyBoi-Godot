shader_type canvas_item;
render_mode blend_disabled;
// Mixes in an upside-down copy of the image wherever it is bright, so bright parts show the
// flipped picture. Phase scrolls the copy (one cycle = one full mirror period, so it loops),
// Stepping slices it into vertical strips, and Shift (wire bass) pushes it sideways in the dark
// parts and diagonally in the bright parts. Ported from the old shader lum_flip.frag; its
// performance timeline is now inputs.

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
uniform float step_size = 0.11;
uniform float stepping = 0.0;
uniform float shift = 0.0;

void fragment()
{
	vec2 p = vec2(UV.x, 1.0 - UV.y);
	vec3 col = sample_source(p);
	float g = luma(col);
	float s = max(step_size, 0.0001);
	float x_shift = mix(0.0, floor(p.x / s) * s, stepping);
	vec3 flipped = sample_source(vec2(p.x - x_shift / 2.0 + (1.0 - g) * shift, 1.0 - p.y + fract(phase) * 2.0) + g * shift);
	COLOR = vec4(mix(col, flipped, g), 1.0);
}
