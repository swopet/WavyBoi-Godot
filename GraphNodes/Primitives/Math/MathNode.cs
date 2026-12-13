using Godot;

/// <summary>
/// Combines two numbers (e.g. blend an LFO with an audio level, or wrap a count with Modulo).
/// Result comes out as a Float and, rounded, as an Integer for Integer inputs.
/// </summary>
public partial class MathNode : ParamPrimitive
{
	public static readonly string[] Operations = ["Add", "Subtract", "Multiply", "Divide", "Min", "Max", "Modulo", "Power", "Mix"];

	private readonly NumberParam a = Number("A", 0.0f, null, null, "First value");
	private readonly NumberParam b = Number("B", 1.0f, null, null, "Second value");
	private readonly NumberParam operation = Choice("Operation", Operations, 0, "How A and B combine (Mix blends A to B by T)");
	private readonly NumberParam t = Number("T (Mix)", 0.5f, 0, 1, "Mix only: 0 gives A, 1 gives B");
	private NumberParam[] parameters;

	protected override string NodeTitle => "Math";
	protected override OutputDef[] Outputs { get; } =
	[
		new("Result", SlotType.Float),
		new("Integer", SlotType.Integer),
	];
	protected override NumberParam[] Params => parameters ??= [a, b, operation, t];

	public static float Apply(int op, float x, float y, float mix) => op switch
	{
		0 => x + y,
		1 => x - y,
		2 => x * y,
		3 => y == 0.0f ? 0.0f : x / y,
		4 => Mathf.Min(x, y),
		5 => Mathf.Max(x, y),
		6 => y == 0.0f ? 0.0f : x - y * Mathf.Floor(x / y), // always the sign of B, so counts wrap 0..B-1
		7 => Mathf.Pow(x, y),
		_ => Mathf.Lerp(x, y, mix),
	};

	protected override void Compute(float delta)
	{
		float result = Apply(operation.OptionIndex, a.Effective, b.Effective, t.Effective);
		if (!float.IsFinite(result)) result = 0.0f;
		OutputValues[0] = result;
		OutputValues[1] = Mathf.RoundToInt(result);
	}
}
