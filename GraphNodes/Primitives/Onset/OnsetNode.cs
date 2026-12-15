using Godot;

/// <summary>
/// Fires on each sudden rise in the audio (a kick, a snare hit, a new note): Pulse jumps to 1 and
/// decays, and Count goes up by one. Band picks which part of the spectrum to listen to.
/// </summary>
public partial class OnsetNode : ParamPrimitive
{
	private readonly NumberParam band = Choice("Band", AudioAnalyzer.BandNames, 1, "Which frequencies to listen to: Low for kicks, Mid for snares, High for hi-hats");
	private readonly NumberParam threshold = Number("Threshold (dB)", 6.0f, 1, 24, "How sharply the level must jump to count as an onset (lower = more sensitive)");
	private readonly NumberParam floor = Number("Floor", 0.5f, 0, 1, "Ignores hits much quieter than the band's loudest of the last few seconds (0 = keep all, 1 = only the loudest; 0.5 = within 15 dB)");
	private readonly NumberParam hold = Number("Hold (s)", 0.1f, 0, 1, "Shortest time between two onsets");
	private readonly NumberParam decay = Number("Decay (s)", 0.2f, 0, 2, "Seconds for Pulse to fall back to 0 (0 = one frame)");
	private NumberParam[] parameters;

	private float sinceOnset = float.MaxValue;
	private int count;

	protected override string NodeTitle => "Onset";
	protected override OutputDef[] Outputs { get; } =
	[
		new("Pulse", SlotType.Float, Normalized: true),
		new("Count", SlotType.Integer),
		new("Flux", SlotType.Float, Normalized: true),
	];
	protected override NumberParam[] Params => parameters ??= [band, threshold, floor, hold, decay];

	private AudioAnalyzer FindAnalyzer() => (GetParent() as VisualsGraphEdit)?.ProjectRoot.spectrum?.Analyzer;

	/// <summary>1 right at a trigger, falling to about 0.05 after decaySeconds; frameJustFired keeps a 0 decay visible for one frame.</summary>
	public static float Pulse(float since, float decaySeconds, bool firedThisFrame)
	{
		if (decaySeconds <= 0.0f) return firedThisFrame ? 1.0f : 0.0f;
		return since > decaySeconds * 2.0f ? 0.0f : Mathf.Exp(-3.0f * since / decaySeconds);
	}

	protected override void Compute(float delta)
	{
		var analyzer = FindAnalyzer();
		int b = band.OptionIndex;
		float flux = analyzer?.Flux[b] ?? 0.0f;
		float level = analyzer?.FluxLevel[b] ?? 0.0f;
		if (sinceOnset < float.MaxValue) sinceOnset += delta;

		bool fired = flux >= threshold.Effective && level >= floor.Effective && sinceOnset >= hold.Effective;
		if (fired)
		{
			sinceOnset = 0.0f;
			count++;
		}
		OutputValues[0] = sinceOnset == float.MaxValue ? 0.0f : Pulse(sinceOnset, decay.Effective, fired);
		OutputValues[1] = count;
		OutputValues[2] = Mathf.Clamp(flux / 24.0f, 0.0f, 1.0f);
	}
}
