using Godot;

/// <summary>
/// Overall loudness of the audio, 0-1 on the same calibrated dB scale as the spectrum: RMS for
/// perceived loudness, Peak for transients. Attack/Release smooth how fast it rises and falls.
/// </summary>
public partial class LoudnessNode : ParamPrimitive
{
	private readonly NumberParam attack = Number("Attack (s)", 0.0f, 0, 0.5f, "Seconds to rise toward a louder level (0 = instant)");
	private readonly NumberParam release = Number("Release (s)", 0.3f, 0, 2, "Seconds to fall back toward a quieter level");
	private readonly NumberParam gain = Number("Gain", 1.0f, 0, 4, "Multiplies the outputs (clamped to 1)");
	private NumberParam[] parameters;
	private float rms, peak;

	protected override string NodeTitle => "Loudness";
	protected override OutputDef[] Outputs { get; } =
	[
		new("RMS", SlotType.Float, Normalized: true),
		new("Peak", SlotType.Float, Normalized: true),
	];
	protected override NumberParam[] Params => parameters ??= [attack, release, gain];

	private AudioAnalyzer FindAnalyzer() => (GetParent() as VisualsGraphEdit)?.ProjectRoot.spectrum?.Analyzer;

	/// <summary>One-pole smoothing with separate rise and fall times.</summary>
	public static float Smooth(float current, float target, float delta, float attackSeconds, float releaseSeconds)
	{
		float seconds = target > current ? attackSeconds : releaseSeconds;
		if (seconds <= 0.0f) return target;
		return current + (target - current) * (1.0f - Mathf.Exp(-delta / seconds));
	}

	protected override void Compute(float delta)
	{
		var analyzer = FindAnalyzer();
		rms = Smooth(rms, analyzer?.RmsLevel ?? 0.0f, delta, attack.Effective, release.Effective);
		peak = Smooth(peak, analyzer?.PeakLevel ?? 0.0f, delta, attack.Effective, release.Effective);
		OutputValues[0] = Mathf.Clamp(rms * gain.Effective, 0.0f, 1.0f);
		OutputValues[1] = Mathf.Clamp(peak * gain.Effective, 0.0f, 1.0f);
	}
}
