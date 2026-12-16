# Port queue

Old work to bring into WavyBoi-Godot, **one item at a time**: port it, test it, then stop for
questions and any re-architecture before starting the next. Edit this file freely: reorder items,
add notes or questions under an item, or move one to Skipped.

Status: `todo` · `in progress` · `review` (ported, waiting on your questions/OK) · `done` · `skipped`

Each item also gets a saved WavyBoi project, set up like the original (its own media, settings
and timeline, output to the main output bus), so you can see how it worked: Project menu >
"Original - NN Name (source)". Saved in user://projects.

Sources:
- Sketches: `C:\Users\Trevor\Stuff\Processing Sketches`
- Old shaders (SFML GLSL): `C:\Users\Trevor\Stuff\shaders`

## Queue

Old shaders (from the earlier comparison; order open):

## Example projects (saved so far)

- Original - 01 Brightness Bloom (post): the tree frames through Brightness Bloom
- Original - 02 Hemiarcs (bw_hemiarcs)
- Original - 03 Contour Lines (prog_lines): trev1_19_400x400.jpg
- Original - 04 HexDitherSpiral (hextool): moose_drawing.png
- Original - 05 Ring Warp (circles)
- Original - 06 Boids (Boids): the Boid Blobs module
- Original - 07 Lichtenberg (tree): greatwave.jpg
- Original - 08a-d LumaFlip / LumaSwirl / LumaWave / LumaReveal: greatwave.jpg (the original
  video isn't known); the old iTime ramps rebuilt from Time > Formula nodes; Bass from an Audio
  Band (20-250 Hz). No mask/second image: the original media isn't known (add a Mix after the
  shader, Amount 1, with a Mask, to get it).
- Original - 09a/b Recurse Boxes / Recurse Smear: greatwave.jpg; Boxes' Bass from an Audio Band
- Original - 10 Hue Key (piano-11-21): greatwave.jpg (the original video isn't known)
- Original - 11 Fader (fader): greatwave.jpg fading into moose_drawing.png from 2 s to 8 s
- Original - 12 Moire (moire): the original's three time swings from Time > Formula

## Done

1. **Brightness Bloom** (sketch `post`) · `done`
   - Bloom whose radius grows with each pixel's brightness, so thin bright lines thicken.
   - Target: shader `GraphNodes/Shaders/BrightnessBloom`, in Stylize.
   - Ported. On the sketch's last tree frame it matches the sketch's own output (mean brightness
     0.128 vs 0.126; side by side the same). About 16 ms per frame at 1600x1076 at the default
     Max Radius 6. Added Color mode, Gain, Min/Max Radius, Curve, Falloff as inputs.
2. **Hemiarcs** (sketch `bw_hemiarcs`) · `done`
   - Nested black/white half-discs rotating with eased motion while shrinking inward, looping.
   - Ported: shader `GraphNodes/Shaders/BwHemiArcs` (renamed from Hemiarcs), in Patterns. Inputs
     Phase (runs on its own, or wire Beat Phase), Speed, Rings, Stagger, Reverse Every, Line Width,
     Line Color, Color 0/1, Texture 0/1 (fill the halves in place of the colours when wired).
   - Matches the sketch's saved frames pixel for pixel at 7 points in the cycle; loops seamlessly;
     on wide frames the rings continue past the short side.
3. **Contour Lines** (sketch `prog_lines`) · `done`
   - Scrolling cosine contour stripes radiating from points, bent by the darkness of an image.
   - Ported: shader `GraphNodes/Shaders/ContourLines`, in Stylize. Inputs Source, Phase, Speed,
     Spacing, Steps, Blend, Base, Points (1-4), Point 1-4 X/Y, Color 0/1. No Source = plain rings.
   - On the sketch's own photo it matches frames 1/7/13/19 (mean difference 0.03, from JPEG
     decoding). About 17 ms per frame at 1920x1080 with 16 steps.
   - Kept nearest sampling like the sketch (low-res sources look blocky when upscaled); a smooth
     sampling toggle is an easy follow-up if wanted.
4. **HexDitherSpiral** (sketch `hextool`) · `done`
   - HexDither's hex pattern wrapped into a log-polar spiral winding into the centre, with a
     looping Phase and 4-sample edge smoothing.
   - First built as a Mode of HexDither; split out (your call) into its own shader
     `GraphNodes/Shaders/HexDitherSpiral`, in Stylize, so its inputs are independent. HexDither is
     back to its committed version, unchanged.
   - Inputs: Input, Color Texture, Phase, Speed, Spiral A, Spiral B, Steps, Line Width, Line Fade,
     Gamma, Color 0/1, Control, Invert. No Min Size: the lattice sets the hex size.
   - Renders identically to the mode version; loops seamlessly. The saved hextool frames came from
     other source images and settings, so there was no exact reference.
   - Not ported: the HSV highlight colouring. The sketch passed its colours as ints to vec3
     uniforms, which GL rejects, so they never did what the code says; the Color 0/1 choices are
     used instead. Open question: add real colour inputs?
5. **Ring Warp** (sketch `circles`) · `done`
   - A growing ring twists the previous frame one way outside and the other inside; rings step
     around 17 points with noisy outlines.
   - Built as one node (your call over shader + module): `GraphNodes/Shaders/RingWarp`, in
     Transform & Time. It keeps its own snapshot (taken when each ring starts, as the sketch did)
     and ring sequence. Inputs: Source, Source Mix, Trigger (rising edge = next ring; unwired =
     auto every Ring Time), Ring Time, Positions, Orbit, Min/Max Radius, Ring Width, Twist,
     Wobble, Ring Color, Clear.
   - Radii use the sketch's own seeded Java random, so the sequence matches; that turns out to
     make every ring about the same size (162 of 60-200), a quirk of Java's random with small
     seeds. Edge noise can't match exactly (the sketch's noise was unseeded).
   - Tests: the snapshot is exactly the frame before each ring; Trigger holds and advances; Clear
     works; after 1500 frames it looks like the sketch's frame 1500. Source mixing not checked
     visually.
6. **Boids** (sketch `Boids`) · `done`
   - 240 flocking boids drawn as merging blobs, with a forced seamless 24-frame loop; the blob
     field drives a subdividing hex grid.
   - Built as you chose: a built-in Scene `Scenes/Simulations/Boids` (GDScript simulation, blobs
     drawn by a shader) that outputs the blob field in grayscale, plus the built-in module
     `BuiltinModules/Boid Blobs.json` wiring it into HexDither with the sketch's settings
     (Steps 2, hex size 25 px at 1080p, 1 px black lines on white).
   - New Scenes menu in the graph's right-click menu: lists `res://Scenes/<Category>/<Name>/`
     (so Scenes > Simulations > Boids), plus "Open a Scene File...".
   - Scene inputs: count, speed, speed_limit, centering, avoidance, matching, boundary,
     blob_radius, merge, loop (seconds, 0 = off; the sketch: 0.4), flock_seed. Module inputs:
     Count, Speed, Centering, Avoidance, Matching, Boundary, Blob Radius, Merge, Loop (s), Seed,
     Hex Size, Hex Steps, Line Width, Line Fade, Line Color, Background, Invert.
   - The loop uses the sketch's simpler start-spot assignment (assign_start_positions_naive); its
     "slow" one is O(n^3) and would stall GDScript. Tests: with Loop 0.4 every boid is back within
     1.8 units of a start spot each 24 steps; the module's output looks like the sketch's frames.
7. **Lichtenberg** (sketch `tree`) · `done`
   - Branching Lichtenberg (electrical discharge) figure grown by walks weighted by an image's brightness.
   - Built as a C# Scene: `Scenes/Simulations/Lichtenberg` (Scenes > Simulations > Lichtenberg).
     Inputs: Source, Speed, Contrast (the sketch: 2), Exponent (display curve, 0.21), Resolution
     (grid width, 1600), StartX/StartY, Reset (rising edge regrows). Holds when full.
   - Faster than the sketch: each new cell remembers the neighbour it joined (same choice rule), and
     the counts are summed once a frame by one pass back through the fill order, on a worker thread,
     instead of walking every new cell down to the start. ~25x faster per step; looks the same as
     the exact walk. Fills 1600x1076 in ~6 s at Speed 1; main thread ~1-8 ms a frame.
   - The sketch's saved frames start at about (0.375, 0.59), not the centre its code uses: an
     earlier version. With that start the result matches them.
   - Scene node: C# scenes can now give tooltips through a WAVYBOI_INFO property.
   - Open: a moving Source (video, a shader) is re-read every half second, which reads it back from
     the GPU and may hitch; a compute-shader version (see notes in chat) could avoid that.
8. **lum_flip / lum_rotate / lum_wave / lum_gray** · `done` — brightness-weighted displacement
   - Four shaders, as you chose: LumaFlip, LumaSwirl, LumaWave (Transform & Time) and
     LumaReveal (Color). Each pixel's brightness decides how much of the displaced copy shows.
   - The performance timeline (iTime ramps at 88/128/144/240 s etc.) is now inputs: Flip has
     Phase/Speed (scroll), Step Size, Stepping, Shift; Swirl has Phase/Speed (16 s loop), Twist,
     Stretch, Bass; Wave has Phase/Speed (32 s loop), X Amount, Y Amount, Bass; Reveal has
     Gray Reveal and Color Reveal. Phases loop seamlessly.
   - The originals' optional Mask + second image is left out, to become a general Mix node with a
     Mask input in item 11.
   - Tests: every shader matches an independent re-computation of the original formula
     (mean difference under 0.4/255, no pixel off by more than 10/255).
9. **recurse_1 / recurse_2** · `done` — feedback tunnels (rotate, shift, scale, bass).
   - Two shaders, RecurseBoxes (recurse_1) and RecurseSmear (recurse_2), in Transform & Time.
     Each is one pass with a Feedback input (wire a Frame Buffer of its own output), as you
     suggested; RecurseSmear also has Last Source (a Frame Buffer of Source).
   - Two built-in modules, Recurse Boxes and Recurse Smear, wire those Frame Buffers, so in use
     each is one node. Module inputs: Boxes: Source, Speed, Scale, Rotate, Shift, Bass;
     Smear: Source, Speed, Rotate, Shift.
   - The old uniforms scale_val / rotate / shift had no saved values; defaults are 1. recurse_2's
     scale and bass were computed but never used, so they're left out.
   - Time runs on its own in seconds (Speed 1 = real time), as iTime did.
   - Tests: one pass of each matches an independent re-computation of the original formula (mean
     difference under 0.4/255, no pixel off by more than 10/255); both loops keep evolving.
   - Also new: Image Sequence opens a single still image (a file name without a frame number),
     used by the example projects.
10. **piano-11-21** · `done` — hue/saturation key that blacks out one hue.
    - One shader, Hue Key (Color). Pixels near Hue are replaced by Key Color, and so are pixels
      near Saturation whatever their hue, both with soft edges. Inputs: Source, Hue (0.1), Hue
      Width (0.05), Saturation (0.5), Saturation Width (0.2; 0 turns that key off), Key Color
      (black). The original's numbers are the defaults; its texture1/last_texture0 were unused.
    - One fix: the original measured hue distance only one way round the wheel, so a Hue near 1
      missed reds just past 0. Same result at its 0.1.
    - Tests: matches an independent re-computation of the formula (mean difference 0.07/255 with
      the original's settings, 0.11/255 with others); example project saved.
11. **fader** · `done` — crossfade between two textures.
    - Built as the general Mix node decided in item 8 (Color menu): A, B, Amount, optional Mask
      (its brightness scales Amount per pixel, so bright parts show B), Invert Mask. Unwired A or
      B is black (the old shaders used white for an unwired second image).
    - The original faded over a time range (smoothstep(fade_start, fade_end, iTime)); that's now
      Time > Formula > Amount, as in the example project (fade_start 2 s, fade_end 8 s: the old
      values weren't saved).
    - The lum_* shaders' optional mask + second image = a Mix after the Luma shader (Amount 1,
      Mask wired).
    - Tests: matches the formula (mean difference 0.38/255) plain, masked and with Invert Mask.
12. **moire** · `done` — camera-sensor vs display-grid moire simulation.
    - One shader, Moire (Patterns). Inputs: Sensor Fill, Display Fill, Resolution Ratio (display
      pixel spacing in camera pixels), Lens Warp (the original's 1.001 stretch, as 0.001).
    - The original summed ~20,000 sample points per pixel; both grids are rectangles, so the sum
      is now worked out exactly per axis (the infinitely-fine-sampling version of the same math).
      15 ms a frame at 1080p.
    - The original's time swings are in the example project, Time > Formula into each input:
      Sensor Fill 0.5 + 0.49 cos(12t/5), Display Fill 0.5 + 0.49 sin(12t/7), Ratio
      5 + 4.79 cos(12t/31).
    - Tests: against the original's own discrete loop at three times: no pixel off by more than
      10/255 (mean 0.2-2.6/255). The biggest gap is at a tiny Sensor Fill (0.01), where the
      original's coarse sampling still took 2 samples and came out about twice as bright.
    - Not ported: the original's sample_source() was a stub returning 1, maybe meant to show an
      image on the simulated display. Could be added as a Source input.

## Skipped

13. **raycast / raycast_1 / petoskey_raycast** · `skipped` (you may revisit) — ray-marched 3D
    built on IQ's MIT SDF primitives template: raycast = two pawns ("Trev", "Madison") breathing
    on a rounded checkerboard with noise shimmer; raycast_1 = a dark green octahedron with a
    bobbing camera; petoskey_raycast = two stones on black with a 3D Voronoi (Petoskey) texture
    and a noise_offset uniform. Options considered: three shaders sharing one include
    (recommended), one shader with a Scene picker, or rebuilt Godot 3D scenes.

- hair_dark (close to MotionExtract), trees_intro / lightdemo (fixed to one performance),
  draw_grid / empty (test pattern, template) — unless you want them.
