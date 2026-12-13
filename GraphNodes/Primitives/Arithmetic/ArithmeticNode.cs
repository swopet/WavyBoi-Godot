using Godot;

/// <summary>A ∘ B → Result, for the basic arithmetic primitives (Add, Subtract, Multiply, Divide).</summary>
public abstract partial class ArithmeticNode : ParamPrimitive
{
	private NumberParam a, b;
	private NumberParam[] parameters;

	protected abstract float DefaultB { get; }
	protected abstract string Symbol { get; }
	protected abstract float Combine(float x, float y);

	protected override OutputDef[] Outputs { get; } = [new("Result", SlotType.Float)];
	protected override NumberParam[] Params => parameters ??=
	[
		a = Number("A", 0.0f, null, null, $"Left side of A {Symbol} B"),
		b = Number("B", DefaultB, null, null, $"Right side of A {Symbol} B"),
	];

	protected override void Compute(float delta)
	{
		float result = Combine(a.Effective, b.Effective);
		OutputValues[0] = float.IsFinite(result) ? result : 0.0f;
	}
}
