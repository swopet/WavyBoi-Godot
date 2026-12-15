shader_type canvas_item;
// Ported from the Processing sketch "post" (the pass that bloomed the "tree" frames): every
// pixel spreads its light over a radius that grows with its own brightness, so dim pixels stay
// put and bright lines thicken and glow. Written as a gather: each output pixel adds up the
// neighbours whose radius reaches it, weighted by 1 - (distance / radius)^falloff.
// Added beyond the sketch: Color (the sketch was grayscale only), Gain, and the radius range.

uniform sampler2D texture0 : filter_nearest, repeat_disable;
uniform bool use_texture0;
uniform float min_radius = 1.0;  // radius of a black pixel, in pixels (the sketch: 1)
uniform float max_radius = 6.0;  // radius of a white pixel, in pixels (the sketch: 6)
uniform float curve = 0.9;       // brightness^curve sets the radius between the two
uniform float falloff = 0.2;     // lower keeps the glow flat to its edge (the sketch: 0.2)
uniform float gain = 1.0;
uniform int color_mode = 0;      // 0 grayscale like the sketch, 1 keep the source colours

const int MAX_REACH = 12;

void fragment()
{
	if (!use_texture0) { COLOR = vec4(0.0, 0.0, 0.0, 1.0); }
	else
	{
		ivec2 size = textureSize(texture0, 0);
		ivec2 p = ivec2(UV * vec2(size));
		float hi = clamp(max(min_radius, max_radius), 0.5, float(MAX_REACH));
		float lo = clamp(min(min_radius, max_radius), 0.0, hi);
		int reach = int(ceil(hi));
		vec3 total = vec3(0.0);
		for (int y = -MAX_REACH; y <= MAX_REACH; y++)
		{
			if (abs(y) > reach) continue;
			for (int x = -MAX_REACH; x <= MAX_REACH; x++)
			{
				if (abs(x) > reach) continue;
				ivec2 q = p + ivec2(x, y);
				if (q.x < 0 || q.y < 0 || q.x >= size.x || q.y >= size.y) continue;
				vec3 c = texelFetch(texture0, q, 0).rgb;
				float gray = dot(c, vec3(0.22, 0.71, 0.07));
				float radius = lo + pow(max(gray, 0.0), curve) * (hi - lo);
				float r = length(vec2(float(x), float(y)));
				float w = max(0.0, 1.0 - pow(r / max(radius, 1e-4), falloff));
				total += w * (color_mode == 1 ? c : vec3(gray));
			}
		}
		COLOR = vec4(clamp(total * gain, 0.0, 1.0), 1.0);
	}
}
