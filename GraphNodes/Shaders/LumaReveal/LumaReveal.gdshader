shader_type canvas_item;
render_mode blend_disabled;
// Reveals the image by brightness: at 0 only pure white shows; raising Gray Reveal brings in
// darker parts as a white key, and raising Color Reveal lets their real colours through.
// The original faded both from 0 to 1 (gray over 208 s, colour over 144 s) to bring a picture
// in from black. Ported from the old shader lum_gray.frag.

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

uniform float gray_reveal = 1.0;
uniform float color_reveal = 1.0;
#include "res://GraphNodes/Shaders/ColorBlend.gdshaderinc"


void fragment()
{
	vec2 p = vec2(UV.x, 1.0 - UV.y);
	vec3 col = sample_source(p);
	float g = luma(col);
	vec3 key = vec3(smoothstep(1.0 - gray_reveal, 1.0, g));
	COLOR = vec4(blend_colors(key, col, smoothstep(1.0 - color_reveal, 1.0, g)), 1.0);
}
