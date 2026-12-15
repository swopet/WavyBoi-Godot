shader_type canvas_item;
render_mode blend_disabled;
// Ported from the old shader piano-11-21.frag: a colour key. Pixels whose hue is near Hue are
// replaced by Key Color (black in the original), and so are pixels whose saturation is near
// Saturation, whatever their hue; both with soft edges.

uniform vec2 viewport_size = vec2(1920.0, 1080.0);
uniform sampler2D source : filter_linear, repeat_disable;
uniform bool use_source;
uniform float hue = 0.1;               // 0-1 around the colour wheel (0.1 = orange)
uniform float hue_width = 0.05;        // how far from Hue is still (partly) keyed
uniform float saturation = 0.5;
uniform float saturation_width = 0.2;  // 0 turns the saturation key off
uniform vec4 key_color : source_color = vec4(0.0, 0.0, 0.0, 1.0);
#include "res://GraphNodes/Shaders/ColorBlend.gdshaderinc"


vec3 rgb2hsv(vec3 c)
{
	vec4 K = vec4(0.0, -1.0 / 3.0, 2.0 / 3.0, -1.0);
	vec4 p = mix(vec4(c.bg, K.wz), vec4(c.gb, K.xy), step(c.b, c.g));
	vec4 q = mix(vec4(p.xyw, c.r), vec4(c.r, p.yzx), step(p.x, c.r));
	float d = q.x - min(q.w, q.y);
	float e = 1.0e-10;
	return vec3(abs(q.z + (q.w - q.y) / (6.0 * d + e)), d / (q.x + e), q.x);
}

void fragment()
{
	vec3 col = use_source ? texture(source, UV).rgb : vec3(0.0);
	vec3 hsv = rgb2hsv(col);
	float h = mod(hsv.r, 1.0);
	// distance round the wheel, both ways (the original only wrapped one way, so a Hue near 1
	// missed the reds just past 0; at its 0.1 this is the same)
	float dist = abs(hue - h);
	dist = min(dist, 1.0 - dist);
	dist = mix(0.0, dist, smoothstep(0.0, saturation_width, abs(hsv.g - saturation)));
	COLOR = vec4(blend_colors(key_color.rgb, col, smoothstep(0.0, hue_width, dist)), 1.0);
}
