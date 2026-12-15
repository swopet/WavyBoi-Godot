shader_type canvas_item;
// Write colour and alpha as they are (nothing underneath to blend with)
render_mode blend_disabled;
// Crossfades A into B. With a Mask wired, each pixel blends by Amount x the mask's brightness,
// so bright parts of the mask show B. From the old shader fader.frag (which faded over a time
// range: drive Amount from Time through a Formula such as smoothstep(2, 8, t)) and the optional
// mask + second image of the old lum_* shaders (Amount 1, mask wired).

uniform vec2 viewport_size = vec2(1920.0, 1080.0);
uniform sampler2D texture_a : filter_linear, repeat_disable;
uniform bool use_texture_a;
uniform sampler2D texture_b : filter_linear, repeat_disable;
uniform bool use_texture_b;
uniform sampler2D mask : filter_linear, repeat_disable;
uniform bool use_mask;
uniform float amount = 0.5;
uniform int invert_mask = 0;

void fragment()
{
	vec4 a = use_texture_a ? texture(texture_a, UV) : vec4(0.0, 0.0, 0.0, 1.0);
	vec4 b = use_texture_b ? texture(texture_b, UV) : vec4(0.0, 0.0, 0.0, 1.0);
	float m = 1.0;
	if (use_mask)
	{
		m = dot(texture(mask, UV).rgb, vec3(0.22, 0.71, 0.07));
		if (invert_mask != 0) m = 1.0 - m;
	}
	COLOR = mix(a, b, clamp(amount, 0.0, 1.0) * m);
}
