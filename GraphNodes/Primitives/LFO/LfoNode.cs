using Godot;

/// <summary>
/// Low-frequency oscillator: a 0-1 wave that runs on its own (not audio-reactive), for slow drift.
/// Free-running at Rate Hz, or synced to a tempo when BPM is above 0 (one cycle per Beats per Cycle).
/// Cycle counts completed cycles.
/// </summary>
public partial class LfoNode : ParamPrimitive
{
	public static readonly string[] Shapes = ["Sine", "Triangle", "Saw", "Square", "Random"];

	private readonly NumberParam shape = Choice("Shape", Shapes, 0, "Wave shape (Random holds a new value each cycle)");
	private readonly NumberParam rate = Number("Rate (Hz)", 0.25f, 0.05f, 4, "Cycles per second (used while BPM is 0)");
	private readonly NumberParam bpm = Number("BPM", 0.0f, 60, 180, "Tempo to sync to (0 = use Rate)");
	private readonly NumberParam beats = Number("Beats / Cycle", 4.0f, 1, 32, "Beats per cycle when synced to BPM");
	private readonly NumberParam phaseOffset = Number("Phase", 0.0f, 0, 1, "Shifts the wave along its cycle (0.5 = half a cycle)");
	private NumberParam[] parameters;

	private double phase;
	private int cycles;
	private float held = (float)GD.Randf();

	protected override string NodeTitle => "LFO";
	protected override OutputDef[] Outputs { get; } =
	[
		new("Value", SlotType.Float, Normalized: true),
		new("Cycle", SlotType.Integer),
	];
	protected override NumberParam[] Params => parameters ??= [shape, rate, bpm, beats, phaseOffset];

	/// <summary>Cycles per second: from the tempo when BPM is above 0, else Rate.</summary>
	public float CyclesPerSecond =>
		bpm.Effective > 0.0f ? bpm.Effective / 60.0f / Mathf.Max(beats.Effective, 0.0625f) : rate.Effective;

	/// <summary>The wave at a point in its cycle (0-1), each shape starting at 0.</summary>
	public static float Wave(int shapeIndex, float p, float randomHeld) => shapeIndex switch
	{
		0 => 0.5f - 0.5f * Mathf.Cos(p * Mathf.Tau),
		1 => p < 0.5f ? 2.0f * p : 2.0f - 2.0f * p,
		2 => p,
		3 => p < 0.5f ? 0.0f : 1.0f,
		_ => randomHeld,
	};

	protected override void Compute(float delta)
	{
		phase += CyclesPerSecond * delta;
		while (phase >= 1.0) { phase -= 1.0; cycles++; held = GD.Randf(); }
		while (phase < 0.0) { phase += 1.0; cycles--; held = GD.Randf(); }
		float p = Mathf.PosMod((float)phase + phaseOffset.Effective, 1.0f);
		OutputValues[0] = Wave(shape.OptionIndex, p, held);
		OutputValues[1] = cycles;
	}
}
