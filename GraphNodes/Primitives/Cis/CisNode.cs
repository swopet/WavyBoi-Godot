using Godot;
using System.Collections.Generic;

/// <summary>
/// cis(θ) = cos θ + i·sin θ: outputs X = cos and Y = sin of the angle θ·2π/Period + Offset.
/// The default Period of 2π takes θ in radians; set a Period (or its reciprocal, Frequency, in
/// cycles per unit of θ) to rescale. Period and Frequency are one setting: only one can be wired,
/// and typing either updates the other.
/// </summary>
public partial class CisNode : ParamPrimitive, IExclusiveInputs
{
	private const int PeriodPort = 1, FrequencyPort = 2;

	private readonly NumberParam theta = Number("θ", 0.0f, null, null, "Input angle (radians with the default Period)");
	private readonly NumberParam period = Number("Period", Mathf.Tau, null, null, "θ per full turn (default 2π); wiring it unwires Frequency");
	private readonly NumberParam frequency = Number("Frequency", 1.0f / Mathf.Tau, null, null, "Turns per unit of θ (1/Period); wiring it unwires Period");
	private readonly NumberParam offset = Number("Offset", 0.0f, -Mathf.Pi, Mathf.Pi, "Added to the angle, in radians");
	private NumberParam[] parameters;

	protected override string NodeTitle => "Cis";
	protected override OutputDef[] Outputs { get; } =
	[
		new("X (cos)", SlotType.Float),
		new("Y (sin)", SlotType.Float),
	];
	protected override NumberParam[] Params => parameters ??= [theta, period, frequency, offset];

	public IEnumerable<int> ExclusiveWith(int port) => port switch
	{
		PeriodPort => [FrequencyPort],
		FrequencyPort => [PeriodPort],
		_ => [],
	};

	/// <summary>Turns per unit of θ, from whichever of Period / Frequency is wired (else the typed setting).</summary>
	public float TurnsPerUnit
	{
		get
		{
			if (frequency.IsWired) return frequency.Effective;
			float p = period.Effective;
			return p == 0.0f ? 0.0f : 1.0f / p;
		}
	}

	public float Angle => theta.Effective * Mathf.Tau * TurnsPerUnit + offset.Effective;

	protected override void OnParamEdited(NumberParam p)
	{
		// Keep the two views of one setting in step
		if (p == period) { frequency.Value = period.Value == 0.0f ? 0.0f : 1.0f / period.Value; Refresh(frequency); }
		else if (p == frequency) { period.Value = frequency.Value == 0.0f ? 0.0f : 1.0f / frequency.Value; Refresh(period); }
	}

	protected override void Compute(float delta)
	{
		// Show the wired one's reciprocal in the other field
		if (frequency.IsWired && frequency.Effective != 0.0f && !Mathf.IsEqualApprox(period.Value, 1.0f / frequency.Effective))
		{
			period.Value = 1.0f / frequency.Effective;
			Refresh(period);
		}
		else if (period.IsWired && period.Effective != 0.0f && !Mathf.IsEqualApprox(frequency.Value, 1.0f / period.Effective))
		{
			frequency.Value = 1.0f / period.Effective;
			Refresh(frequency);
		}
		float angle = Angle;
		OutputValues[0] = Mathf.Cos(angle);
		OutputValues[1] = Mathf.Sin(angle);
	}
}
