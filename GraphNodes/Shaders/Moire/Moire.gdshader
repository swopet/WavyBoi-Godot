shader_type canvas_item;
render_mode blend_disabled;
// Ported from the old shader moire.frag: a camera filming a screen. Each output pixel is a camera
// sensor pixel whose light-gathering part covers Sensor Fill of it (as a fraction of its side);
// it looks at a grid of display pixels, Resolution Ratio camera pixels apart, each lit over
// Display Fill of its side. The picture is stretched more toward the edges (Lens Warp, per pixel
// from the centre). Where the two grids beat against each other you get moire.
// The original added up ~20,000 sample points per pixel (every 0.007 of a sensor pixel); both
// grids are rectangles, so here the same sum is worked out exactly, one axis at a time.

uniform vec2 viewport_size = vec2(1920.0, 1080.0);
uniform float sensor_fill = 0.5;
uniform float display_fill = 0.5;
uniform float resolution_ratio = 5.0;
uniform float lens_warp = 0.001;

// How much of [0, u] lies on lit parts of a grid with period 1 lit over [0, fill):
// floor(u) * fill + min(fract(u), fill). Taken as a difference to keep precision for large u.
float lit_between(float u0, float u1, float fill)
{
	return (floor(u1) - floor(u0)) * fill + min(fract(u1), fill) - min(fract(u0), fill);
}

void fragment()
{
	// the original's gl_FragCoord, from the centre, y up
	vec2 p = vec2(UV.x, 1.0 - UV.y) * viewport_size - viewport_size / 2.0;
	vec2 warped = p * pow(vec2(1.0 + lens_warp), abs(p));
	float r = max(resolution_ratio, 0.0001);
	float fs = clamp(sensor_fill, 0.0001, 1.0);
	float fd = clamp(display_fill, 0.0001, 1.0);
	// lit length (in camera pixels) seen across the sensor's open part, per axis
	float lx = r * lit_between(warped.x / r, (warped.x + fs) / r, fd);
	float ly = r * lit_between(warped.y / r, (warped.y + fs) / r, fd);
	// the original's normalisation: / (fill_display^2 x fill_sensor), and its sample spacing
	// (0.007, with floor(1 / 0.007) = 142 steps) in place of a plain average
	const float SPACING = 0.007 * 142.0;
	float val = lx * ly / (fd * fd * fs) / (SPACING * SPACING);
	COLOR = vec4(vec3(val), 1.0);
}
