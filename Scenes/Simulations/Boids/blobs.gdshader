shader_type canvas_item;
// Draws the flock as soft blobs that merge where boids crowd (a smooth minimum of the distances
// to every boid), as the Processing sketch "Boids" did. Black on the boids, white away from them.
// Works in the sketch's 512-unit world, fitted to the frame's short side.

const int MAX_BOIDS = 512;
uniform vec2 boids[512];
uniform int count = 0;
uniform vec2 size = vec2(1920.0, 1080.0);
uniform float blob_radius = 12.0;
uniform float merge = 36.0;

float smin(float a, float b, float k)
{
	if (k <= 0.0) return min(a, b);
	float h = clamp(0.5 + 0.5 * (b - a) / k, 0.0, 1.0);
	return mix(b, a, h) - k * h * (1.0 - h);
}

void fragment()
{
	float scale = min(size.x, size.y) / 512.0;
	vec2 offset = (size - vec2(512.0 * scale)) / 2.0;
	vec2 p = (UV * size - offset) / scale;
	float dist = 1e10;
	for (int i = 0; i < MAX_BOIDS; i++)
	{
		if (i >= count) break;
		dist = smin(dist, length(p - boids[i]) - blob_radius, merge);
	}
	// the sketch: smoothstep(-24, 16, distance) for 12-unit blobs
	float field = smoothstep(-2.0 * blob_radius, 4.0 / 3.0 * blob_radius, dist);
	COLOR = vec4(vec3(field), 1.0);
}
