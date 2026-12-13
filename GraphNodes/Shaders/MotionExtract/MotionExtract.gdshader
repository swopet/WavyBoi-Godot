shader_type canvas_item;
// Motion extraction: the current frame at 50% opacity and the inverted frame from N frames ago
// at 50% opacity, combined with a blend mode. With Add, still areas cancel to flat grey
// (0.5 * x + 0.5 * (1 - x) = 0.5) and only what changed shows.
// The node feeds the delayed frame into texture1 itself.

uniform sampler2D texture0 : filter_linear, repeat_disable; // current frame
uniform bool use_texture0;
uniform sampler2D texture1 : filter_linear, repeat_disable; // frame from N frames ago
uniform bool use_texture1;
// 0 Add, 1 Subtract, 2 Difference, 3 Multiply, 4 Screen, 5 Overlay, 6 Lighten, 7 Darken
uniform int blend_mode = 0;

const float OPACITY = 0.5;

vec3 blend(vec3 a, vec3 b)
{
	switch (blend_mode)
	{
		case 1: return a - b;
		case 2: return abs(a - b);
		case 3: return a * b;
		case 4: return 1.0 - (1.0 - a) * (1.0 - b);
		case 5: return mix(2.0 * a * b, 1.0 - 2.0 * (1.0 - a) * (1.0 - b), step(0.5, a));
		case 6: return max(a, b);
		case 7: return min(a, b);
		default: return a + b;
	}
}

void fragment()
{
	vec4 current = use_texture0 ? texture(texture0, UV) : vec4(0.0, 0.0, 0.0, 1.0);
	vec4 past = use_texture1 ? texture(texture1, UV) : current;
	vec3 a = current.rgb * OPACITY;
	vec3 b = (1.0 - past.rgb) * OPACITY;
	COLOR = vec4(clamp(blend(a, b), 0.0, 1.0), 1.0);
}
