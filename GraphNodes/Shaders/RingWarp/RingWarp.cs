using Godot;
using System;

/// <summary>
/// Rings that warp the picture, ported from the Processing sketch "circles". Each ring grows at
/// the next of N positions around the frame's centre (radius picked by a seeded random number,
/// so the sequence repeats like the sketch's); outside it the picture is pushed outward and
/// turned, inside it is pulled inward and turned back. Each ring warps a snapshot taken when it
/// started, and the next snapshot includes the finished ring, so the layers build up.
/// Rings follow each other on their own every Ring Time seconds, or, with Trigger wired, start
/// when Trigger rises past 0.5 (wire Onset or a Beat Clock); a finished ring then holds.
/// An optional Source is mixed into what gets warped. Clear (rising past 0.5) wipes to black.
/// </summary>
public partial class RingWarp : ShaderNode
{
	private const float SketchSide = 1200f;

	private Parameter source, sourceMix, trigger, ringTime, positions, orbit, minRadius, maxRadius,
		ringWidth, twist, wobble, ringColor, clear;

	private SubViewport snapshot;
	private TextureRect snapshotCapture;
	private bool hasSnapshot;
	private Vector2I resolution = new(1920, 1080);

	private int counter;           // which position the current ring is at
	private double elapsed;        // seconds since the current ring started
	private float ringRadius;      // full-grown radius, as a share of the sketch's 1200 px side
	private float lastTrigger, lastClear;
	private bool started;

	/// <summary>The current ring's position index (0 to Positions - 1).</summary>
	public int Counter => counter;
	/// <summary>The current ring's full-grown radius in pixels of a 1200 px side, as the sketch drew it.</summary>
	public float RingRadius => ringRadius;
	/// <summary>The snapshot the current ring is warping.</summary>
	public Texture2D Snapshot => snapshot?.GetTexture();

	public override void _Ready()
	{
		source = new Parameter { Name = "Source", Type = SlotType.Texture, ShaderParameterName = "texture0", Description = "Optional image mixed into what each ring warps (none: rings build on themselves from black, like the sketch)" };
		sourceMix = new Parameter { Name = "Source Mix", Type = SlotType.Float, ShaderParameterName = "source_mix", Description = "How much of Source goes into the warp each frame", Min = 0f, Max = 1f, Value = 0.2f };
		trigger = new Parameter { Name = "Trigger", Type = SlotType.Float, ShaderParameterName = "", Description = "Starts the next ring when it rises past 0.5 (wire Onset or Beat Clock). Unwired: rings follow each other every Ring Time", Value = 0.0f };
		ringTime = new Parameter { Name = "Ring Time (s)", Type = SlotType.Float, ShaderParameterName = "", Description = "Seconds a ring takes to grow (the sketch: 9 frames)", Min = 0.02f, Max = 10f, Value = 0.15f };
		positions = new Parameter { Name = "Positions", Type = SlotType.Integer, ShaderParameterName = "", Description = "How many places around the circle the rings step through (the sketch: 17)", Min = 1f, Max = 64f, Value = 17 };
		orbit = new Parameter { Name = "Orbit", Type = SlotType.Float, ShaderParameterName = "", Description = "Distance of the ring positions from the centre, as a share of the frame's short side", Min = 0f, Max = 1f, Value = 1f / 6f };
		minRadius = new Parameter { Name = "Min Radius", Type = SlotType.Float, ShaderParameterName = "", Description = "Smallest full-grown ring radius, as a share of the short side", Min = 0.005f, Max = 1f, Value = 1f / 20f };
		maxRadius = new Parameter { Name = "Max Radius", Type = SlotType.Float, ShaderParameterName = "", Description = "Largest full-grown ring radius, as a share of the short side", Min = 0.005f, Max = 1f, Value = 1f / 6f };
		ringWidth = new Parameter { Name = "Ring Width", Type = SlotType.Float, ShaderParameterName = "", Description = "Width of the black band when fully grown, as a share of the short side", Min = 0f, Max = 0.2f, Value = 0.01f };
		twist = new Parameter { Name = "Twist", Type = SlotType.Float, ShaderParameterName = "", Description = "Degrees each ring turns the picture (outside one way, inside the other)", Min = -90f, Max = 90f, Value = 180f / 34f };
		wobble = new Parameter { Name = "Wobble", Type = SlotType.Float, ShaderParameterName = "wobble", Description = "How much noise roughens the ring's edges (1 = the sketch)", Min = 0f, Max = 10f, Value = 1.0f };
		ringColor = new Parameter { Name = "Ring Color", Type = SlotType.Color, ShaderParameterName = "ring_color", Description = "Colour of the ring's outline", Value = new Color(1f, 1f, 1f) };
		clear = new Parameter { Name = "Clear", Type = SlotType.Float, ShaderParameterName = "", Description = "Wipes the picture to black when it rises past 0.5", Value = 0.0f };
		Parameters = [source, sourceMix, trigger, ringTime, positions, orbit, minRadius, maxRadius, ringWidth, twist, wobble, ringColor, clear, new Parameter { Name = "Blend Space", Type = SlotType.Integer, ShaderParameterName = "blend_space", Description = "How colours blend: 0 OKLab (even), 1 HSV (round the hue wheel), 2 RGB (straight mix, the old look)", Min = 0f, Max = 2f, Value = 0 }];
		base._Ready();

		// Inside the render viewport: a nested viewport is drawn before its parent each frame, so
		// when it captures, it gets the parent's previous frame, before this frame overwrites it
		var main = GetNode<PanelContainer>(PreviewPanelPath).GetChild(0).GetChild(0) as SubViewport;
		resolution = main.Size;
		snapshot = new SubViewport
		{
			Size = resolution,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
			RenderTargetClearMode = SubViewport.ClearMode.Always,
		};
		snapshotCapture = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, Texture = main.GetTexture() };
		snapshotCapture.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		snapshot.AddChild(snapshotCapture);
		main.AddChild(snapshot);
	}

	public override void SetResolution(Vector2I newResolution)
	{
		base.SetResolution(newResolution);
		resolution = newResolution;
		if (snapshot != null) snapshot.Size = newResolution;
		hasSnapshot = false;   // the old picture doesn't fit; start over from black
	}

	private static float F(Parameter p, float fallback) => p.Value.VariantType switch
	{
		Variant.Type.Float => (float)p.Value,
		Variant.Type.Int => (int)p.Value,
		_ => fallback,
	};

	/// <summary>The sketch's random(lo, hi) right after randomSeed(seed): Java's Random.nextFloat.</summary>
	public static float SketchRandom(long seed, float lo, float hi)
	{
		const long multiplier = 0x5DEECE66DL, mask = (1L << 48) - 1;
		long state = (seed ^ multiplier) & mask;
		state = (state * multiplier + 0xBL) & mask;
		float next = (int)(state >> 24) / (float)(1 << 24);
		return hi <= lo ? lo : lo + next * (hi - lo);
	}

	private void NewRing()
	{
		int n = Math.Max(1, (int)F(positions, 17));
		counter = (counter + 1) % n;
		// The sketch: randomSeed(counter); radius = random(width / 20, width / 6), on a 1200 px side
		ringRadius = SketchRandom(counter, F(minRadius, 0.05f) * SketchSide, F(maxRadius, 1f / 6f) * SketchSide);
		elapsed = 0;
		// Retake the snapshot: this frame's warp starts from last frame's picture
		snapshot.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
		hasSnapshot = true;
	}

	public override void _Process(double delta)
	{
		if (Engine.IsEditorHint() || snapshot == null) { base._Process(delta); return; }

		// Read wired inputs before the base class clears their Updated flags
		bool triggerWired = trigger.Updated;
		float trig = F(trigger, 0f), clr = F(clear, 0f);
		if (clr > 0.5f && lastClear <= 0.5f) hasSnapshot = false;
		lastClear = clr;

		float time = Math.Max(F(ringTime, 0.15f), 0.001f);
		if (!started) { started = true; NewRing(); hasSnapshot = false; }   // the sketch's setup(): ring 1 over black
		else
		{
			elapsed += delta;
			bool rise = trig > 0.5f && lastTrigger <= 0.5f;
			if (triggerWired ? rise : elapsed > time) NewRing();
		}
		lastTrigger = trig;

		float t = (float)Math.Min(elapsed / time, 1.0);
		float prog = t * t * (3f - 2f * t);           // the sketch: smoothstep(0, target width, width)
		float side = Math.Min(resolution.X, resolution.Y);
		float s = side / SketchSide;
		int count = Math.Max(1, (int)F(positions, 17));
		float angle = counter * Mathf.Tau / count;
		var centre = new Vector2(resolution.X, resolution.Y) / 2f + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * F(orbit, 1f / 6f) * side;

		if (_shaderMaterial != null)
		{
			_shaderMaterial.SetShaderParameter("center", centre);
			_shaderMaterial.SetShaderParameter("radius", ringRadius * s);
			_shaderMaterial.SetShaderParameter("ring_width", t * F(ringWidth, 0.01f) * side);
			_shaderMaterial.SetShaderParameter("prog", prog);
			_shaderMaterial.SetShaderParameter("twist", Mathf.DegToRad(F(twist, 180f / 34f)));
			_shaderMaterial.SetShaderParameter("texture1", snapshot.GetTexture());
			_shaderMaterial.SetShaderParameter("use_texture1", hasSnapshot);
		}
		base._Process(delta);
	}
}
