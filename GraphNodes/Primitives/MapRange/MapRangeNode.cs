using Godot;

/// <summary>
/// Rescales a value: In Min-In Max becomes Out Min-Out Max, through a curve. Use it to turn a 0-1
/// signal (LFO, Loudness, Knob) into the range a shader input wants. Out Min above Out Max inverts.
/// </summary>
public partial class MapRangeNode : ParamPrimitive
{
	private readonly NumberParam value = Number("Value", 0.0f, 0, 1, "The value to rescale");
	private readonly NumberParam inMin = Number("In Min", 0.0f, null, null, "Value that maps to Out Min");
	private readonly NumberParam inMax = Number("In Max", 1.0f, null, null, "Value that maps to Out Max");
	private readonly NumberParam outMin = Number("Out Min", 0.0f, null, null, "Output at In Min");
	private readonly NumberParam outMax = Number("Out Max", 1.0f, null, null, "Output at In Max");
	private readonly NumberParam curve = Number("Curve", 1.0f, 0.25f, 4, "Exponent: above 1 eases in (slow start), below 1 eases out");
	private readonly NumberParam clamp = Choice("Clamp", ["Off", "On"], 1, "Keep the output between Out Min and Out Max");
	private NumberParam[] parameters;

	protected override string NodeTitle => "Map Range";
	protected override OutputDef[] Outputs { get; } = [new("Out", SlotType.Float)];
	protected override NumberParam[] Params => parameters ??= [value, inMin, inMax, outMin, outMax, curve, clamp];

	public static float Map(float v, float inLo, float inHi, float outLo, float outHi, float exponent, bool clampResult)
	{
		float t = inHi == inLo ? 0.0f : (v - inLo) / (inHi - inLo);
		if (clampResult) t = Mathf.Clamp(t, 0.0f, 1.0f);
		// Curve the magnitude only, so values outside 0-1 (unclamped) keep their side
		if (exponent > 0.0f && exponent != 1.0f) t = Mathf.Sign(t) * Mathf.Pow(Mathf.Abs(t), exponent);
		return outLo + (outHi - outLo) * t;
	}

	protected override void Compute(float delta)
	{
		OutputValues[0] = Map(value.Effective, inMin.Effective, inMax.Effective, outMin.Effective, outMax.Effective,
			curve.Effective, clamp.OptionIndex == 1);
	}
}
