shader_type canvas_item;
// Ported from the Processing sketch "bw_hemiarcs": nested discs, each half Texture 0 (black if
// unwired) and half Texture 1 (white if unwired), alternating ring to ring, shrinking inward by
// one ring per cycle while each turns half a revolution, so every cycle ends where the next begins. The turn is eased, and inner
// rings start later (Stagger). Every Nth ring turns the other way. Thin lines outline the rings
// and each disc's dividing diameter, like the sketch's grey stroke.
// The sketch drew the discs one over another; here each pixel works out which disc is on top.

uniform vec2 viewport_size = vec2(1920.0, 1080.0);
uniform float phase = 0.0;        // position in the cycle; only the fraction counts
uniform float rings = 10.0;       // rings from the centre to the edge of the frame's short side
uniform float stagger = 1.1;      // each ring inward eases this much later (1 = all together)
uniform int reverse_every = 5;    // every Nth ring turns the other way (0 = none)
uniform float line_width = 1.0;   // in pixels; 0 hides the lines
uniform vec4 line_color : source_color = vec4(0.5, 0.5, 0.5, 1.0);
uniform sampler2D texture0;
uniform bool use_texture0;
uniform sampler2D texture1;
uniform bool use_texture1;
#include "res://GraphNodes/Shaders/ColorBlend.gdshaderinc"


void fragment()
{
	vec2 p = (UV - 0.5) * viewport_size;      // pixels from the centre, y down like Processing
	float step_px = 0.5 * min(viewport_size.x, viewport_size.y) / max(rings, 0.5);
	float prog = fract(phase);
	float r = length(p);

	// disc i has radius (rings - i - prog) rings; the one on top is the smallest that still covers p
	float i_f = floor(rings - prog - r / step_px);
	float radius_outer = (rings - i_f - prog) * step_px;
	float radius_inner = radius_outer - step_px;

	// the sketch's smoothstep(0, 60, prog) ^ 1.1^(i + 6), with i counted so the centre ring is 10
	float eased = smoothstep(0.0, 1.0, prog);
	float power = pow(max(stagger, 0.01), i_f - floor(rings) + 16.0);
	// float mod, not %: GLSL leaves % undefined for negative numbers (outer rings have i < 0)
	bool reversed = reverse_every > 0 && mod(i_f, float(reverse_every)) < 0.5;
	float angle = (reversed ? -1.0 : 1.0) * pow(eased, power) * PI;

	vec2 facing = vec2(cos(angle), sin(angle));
	bool first_half = dot(p, facing) >= 0.0;
	bool even = mod(i_f, 2.0) < 0.5;
	vec4 c0 = use_texture0 ? texture(texture0, UV) : vec4(0.0, 0.0, 0.0, 1.0);
	vec4 c1 = use_texture1 ? texture(texture1, UV) : vec4(1.0);
	vec4 col = (first_half == even) ? c1 : c0;

	if (line_width > 0.0)
	{
		float d = min(abs(r - radius_outer), abs(r - radius_inner));
		d = min(d, abs(dot(p, facing)));  // the diameter between the two halves
		float half_w = 0.5 * line_width;
		float a = 1.0 - smoothstep(half_w - 0.5, half_w + 0.5, d);
		col = blend_colors(col, line_color, a * line_color.a);
	}
	COLOR = vec4(col.rgb, 1.0);
}
