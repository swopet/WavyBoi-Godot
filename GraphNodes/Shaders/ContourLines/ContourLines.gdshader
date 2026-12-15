shader_type canvas_item;
// Ported from the Processing sketch "prog_lines": stripes that ripple outward from a few points,
// spaced by how dark the Source image is on the way there. Each pixel walks a straight line to
// every point, averaging the image's darkness at Steps + 1 places along it (each a 3x3 average);
// darkness x distance is its "dark distance" to that point. The points' distances are blended
// with a smooth minimum, and the result is striped with a scrolling cosine. Dark areas squeeze
// the stripes together and bright areas spread them out, so the ripples bend around features.
// Distances are in units of the frame's short side, so the look holds at any resolution
// (the sketch: a 400x400 frame, so its 20-pixel stripe period is Spacing 0.05).
// Added beyond the sketch: a fourth point, Base (darkness added everywhere, so bright areas
// still get stripes), colours, and running without an image (then it is plain distance rings).

uniform vec2 viewport_size = vec2(1920.0, 1080.0);
uniform sampler2D texture0 : filter_nearest, repeat_disable;
uniform bool use_texture0;
uniform float phase = 0.0;      // stripe scroll; one stripe per 1.0
uniform float spacing = 0.05;   // dark distance per stripe
uniform int steps = 2;          // places sampled along each walk, minus one
uniform float blend = 0.005;    // smooth-minimum width between the points' ripples
uniform float base = 0.0;       // darkness added everywhere
uniform int point_count = 3;
uniform vec2 point1 = vec2(0.39375, 0.47125);   // the sketch's eyes and mouth
uniform vec2 point2 = vec2(0.65625, 0.48875);
uniform vec2 point3 = vec2(0.51625, 0.78625);
uniform vec2 point4 = vec2(0.5, 0.25);
uniform vec4 color0 : source_color = vec4(0.0, 0.0, 0.0, 1.0);
uniform vec4 color1 : source_color = vec4(1.0, 1.0, 1.0, 1.0);
#include "res://GraphNodes/Shaders/ColorBlend.gdshaderinc"


const int MAX_STEPS = 64;

// Processing's HSB brightness (the largest channel), averaged over the 3x3 texels around pos
float darkness_at(vec2 pos_px)
{
	if (!use_texture0) return 1.0 + base;
	ivec2 size = textureSize(texture0, 0);
	vec2 tp = pos_px * vec2(size) / viewport_size;
	ivec2 c = ivec2(floor(tp + 0.5));   // Java's Math.round
	float total = 0.0;
	float n = 0.0;
	for (int j = -1; j <= 1; j++)
		for (int i = -1; i <= 1; i++)
		{
			ivec2 q = c + ivec2(i, j);
			if (q.x < 0 || q.y < 0 || q.x >= size.x || q.y >= size.y) continue;
			vec3 col = texelFetch(texture0, q, 0).rgb;
			total += max(col.r, max(col.g, col.b));
			n += 1.0;
		}
	return 1.0 - (n > 0.0 ? total / n : 0.0) + base;
}

float dark_distance(vec2 p, vec2 origin, float n_steps, float unit)
{
	vec2 dir = (origin - p) / n_steps;
	float total = 0.0;
	for (int d = 0; d <= MAX_STEPS; d++)
	{
		if (float(d) > n_steps) break;
		total += darkness_at(p + dir * float(d));
	}
	return total * length(p - origin) / unit / n_steps;
}

// polynomial smooth minimum
float smin(float a, float b, float k)
{
	if (k <= 0.0) return min(a, b);
	float h = clamp(0.5 + 0.5 * (b - a) / k, 0.0, 1.0);
	return mix(b, a, h) - k * h * (1.0 - h);
}

void fragment()
{
	vec2 p = floor(UV * viewport_size);   // whole pixels, like the sketch's loop
	float unit = min(viewport_size.x, viewport_size.y);
	float n_steps = float(clamp(steps, 1, MAX_STEPS));
	vec2 points[4] = { point1, point2, point3, point4 };
	float v = 1e10;
	for (int i = 0; i < 4; i++)
	{
		if (i >= point_count) break;
		v = smin(v, dark_distance(p, points[i] * viewport_size, n_steps, unit), blend);
	}
	float stripe = 0.5 - 0.5 * cos(2.0 * PI * (v / max(spacing, 1e-5) - phase));
	COLOR = vec4(blend_colors(color0.rgb, color1.rgb, stripe), 1.0);
}
