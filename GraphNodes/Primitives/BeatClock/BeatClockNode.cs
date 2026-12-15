using Godot;

/// <summary>
/// A clock that follows the music's beat: Beat Phase ramps 0 to 1 over each beat and Bar Phase
/// over each bar, Pulse fires on each beat, and Beat/Bar count them. With BPM at 0 the tempo is
/// detected from the audio; Sync sets how strongly the clock lines up with the detected beats.
/// The bar starts on whichever beat the clock started on (downbeats are not detected).
/// </summary>
public partial class BeatClockNode : ParamPrimitive
{
	private readonly NumberParam bpm = Number("BPM", 0.0f, 60, 200, "Fixed tempo (0 = detect it from the audio)");
	private readonly NumberParam minBpm = Number("Min BPM", 90.0f, 60, 120, "A detected tempo is doubled or halved into Min BPM to twice that (e.g. 90-180)");
	private readonly NumberParam sync = Number("Sync", 0.5f, 0, 1, "How strongly the clock lines up with the beats it hears (0 = free-running)");
	private readonly NumberParam beatsPerBar = Number("Beats / Bar", 4.0f, 1, 16, "Beats in a bar", integer: true);
	private readonly NumberParam decay = Number("Decay (s)", 0.15f, 0, 2, "Seconds for Pulse to fall back to 0 (0 = one frame)");
	private NumberParam[] parameters;

	public const float DefaultBpm = 120.0f;
	private const float SyncInterval = 0.25f; // seconds between phase measurements
	private const float MinConfidence = 0.1f;

	private double beats;          // beats elapsed; the whole part counts beats, the fraction is the phase
	private double pendingOffset;  // phase correction (in beats) still to apply
	private float syncTimer;
	private float sinceBeat = float.MaxValue;
	private float lastBpm = DefaultBpm;

	protected override string NodeTitle => "Beat Clock";
	protected override OutputDef[] Outputs { get; } =
	[
		new("Beat Phase", SlotType.Float, Normalized: true),
		new("Bar Phase", SlotType.Float, Normalized: true),
		new("Pulse", SlotType.Float, Normalized: true),
		new("Beat", SlotType.Integer),
		new("Bar", SlotType.Integer),
		new("BPM", SlotType.Float),
		new("Confidence", SlotType.Float, Normalized: true),
	];
	protected override NumberParam[] Params => parameters ??= [bpm, minBpm, sync, beatsPerBar, decay];

	private AudioAnalyzer FindAnalyzer() => (GetParent() as VisualsGraphEdit)?.ProjectRoot.spectrum?.Analyzer;

	/// <summary>Doubles or halves a tempo into [min, 2 min).</summary>
	public static float Fold(float tempo, float min)
	{
		if (tempo <= 0.0f || min <= 0.0f) return tempo;
		while (tempo < min) tempo *= 2.0f;
		while (tempo >= min * 2.0f) tempo *= 0.5f;
		return tempo;
	}

	/// <summary>The tempo the clock runs at this frame.</summary>
	public float CurrentBpm => lastBpm;

	protected override void Compute(float delta)
	{
		var analyzer = FindAnalyzer();
		bool manual = bpm.Effective > 0.0f;
		bool heard = analyzer != null && analyzer.Bpm > 0.0f && analyzer.TempoConfidence >= MinConfidence;
		if (manual) lastBpm = Mathf.Clamp(bpm.Effective, 1.0f, 999.0f);
		else if (heard) lastBpm = Fold(analyzer.Bpm, minBpm.Effective);
		float period = 60.0f / lastBpm;

		// Run at the tempo
		long beatBefore = (long)System.Math.Floor(beats);
		beats += delta / period;

		// Measure how far off the beat grid the clock is, now and then
		syncTimer += delta;
		if (syncTimer >= SyncInterval && sync.Effective > 0.0f && analyzer != null && (manual || heard))
		{
			syncTimer = 0.0f;
			double? lastBeat = analyzer.EstimateLastBeat(period);
			if (lastBeat is double beatTime)
			{
				double target = (analyzer.AudioTime - beatTime) / period;
				double offset = target - beats;
				pendingOffset = offset - System.Math.Round(offset); // nearest way round, -0.5 to 0.5 beats
			}
		}

		// Ease toward the grid; never step backward
		double correction = pendingOffset * (1.0 - Mathf.Exp(-delta * 8.0f * sync.Effective));
		correction = System.Math.Max(correction, -0.5 * delta / period);
		pendingOffset -= correction;
		beats += correction;
		long beat = (long)System.Math.Floor(beats);

		bool fired = beat > beatBefore;
		if (fired) sinceBeat = 0.0f;
		else if (sinceBeat < float.MaxValue) sinceBeat += delta;

		int perBar = Mathf.Max(1, Mathf.RoundToInt(beatsPerBar.Effective));
		double bars = beats / perBar;
		OutputValues[0] = (float)(beats - beat);
		OutputValues[1] = (float)(bars - System.Math.Floor(bars));
		OutputValues[2] = sinceBeat == float.MaxValue ? 0.0f : OnsetNode.Pulse(sinceBeat, decay.Effective, fired);
		OutputValues[3] = (int)beat;
		OutputValues[4] = (int)System.Math.Floor(bars);
		OutputValues[5] = lastBpm;
		OutputValues[6] = manual ? 1.0f : Mathf.Clamp(analyzer?.TempoConfidence ?? 0.0f, 0.0f, 1.0f);
	}
}
