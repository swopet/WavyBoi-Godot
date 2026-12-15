using Godot;

/// <summary>
/// Shared per-frame audio analysis for the whole project, so any number of audio nodes cost the
/// same. Reads raw samples from an AudioEffectCapture added to the Spectrum bus (the mic or the
/// audio file play there) and analyzes them once per frame, before the graphs run:
/// - Loudness: RMS and peak. Levels are 0-1 on a dB scale like the spectrum display: the
///   calibrated peak (set by Normalize) is 1, DynamicRangeDb below it is 0.
/// - Onsets: every hop (~11 ms) the energy of four bands, and how far it jumped above the hops
///   just before it ("flux", in dB). Onset nodes threshold this.
/// - Tempo: the flux history is autocorrelated every half second to estimate the BPM, and
///   EstimateLastBeat lines a beat grid up with it. Beat Clock nodes read these.
/// </summary>
public partial class AudioAnalyzer : Node
{
	public const float DynamicRangeDb = 60.0f;
	private const string BusName = "Spectrum";
	private const int RmsWindow = 2048;        // samples (~46 ms at 44.1 kHz)
	private const float MinReference = 0.0001f; // -80 dBFS: keeps the scale sane after silence

	public enum Band { Full, Low, Mid, High }
	public static readonly string[] BandNames = ["Full", "Low (kick)", "Mid (snare)", "High (hats)"];
	public const int BandCount = 4;

	private const int Hop = 512;               // samples per onset-detection step
	private const int FluxHistoryHops = 3;     // a hop's energy is compared with the mean of the hops before it
	private const float HistorySeconds = 8.0f; // tempo is estimated over this much audio
	private const float TempoInterval = 0.5f;  // seconds between tempo estimates
	public const float MinTempoBpm = 60.0f, MaxTempoBpm = 200.0f;

	private AudioEffectCapture capture;
	private readonly float[] window = new float[RmsWindow];
	private int windowPos;

	// Full scale until Normalize calibrates to the music
	private float rmsReference = 1.0f;
	private float peakReference = 1.0f;
	private float normalizeTimeLeft;

	// Band filters (one-pole low-passes) and the hop being accumulated
	private float lowState1, lowState2, midLowState, midHighState, highState;
	private readonly double[] hopEnergy = new double[BandCount];
	private int hopFill;
	private readonly float[][] recentDb = [new float[FluxHistoryHops], new float[FluxHistoryHops], new float[FluxHistoryHops], new float[FluxHistoryHops]];
	private int recentPos;
	private readonly float[] bandPeakDb = [-120, -120, -120, -120];
	public const float RelativeRangeDb = 30.0f;
	private const float PeakFallDbPerSecond = 6.0f;

	// Onset strength per hop, for tempo: a ring buffer
	private float[] odf = new float[1];
	private int odfPos;
	private long hopsTotal;
	private float tempoTimer;
	private float pendingBpm;

	public float MixRate { get; private set; } = 44100.0f;
	public float HopRate => MixRate / Hop;

	/// <summary>Linear RMS over the last ~46 ms (0 to 1 full scale).</summary>
	public float Rms { get; private set; }
	/// <summary>Linear peak of the samples that arrived this frame.</summary>
	public float Peak { get; private set; }
	/// <summary>Rms, 0-1 relative to the calibrated level.</summary>
	public float RmsLevel => ToLevel(Rms, rmsReference);
	/// <summary>Peak, 0-1 relative to the calibrated level.</summary>
	public float PeakLevel => ToLevel(Peak, peakReference);

	/// <summary>Per band: the largest dB jump of any hop that arrived this frame (0 if none rose).</summary>
	public float[] Flux { get; } = new float[BandCount];
	/// <summary>
	/// Per band: that hop's level relative to the band's recent loudest, 0-1 (1 = as loud as the
	/// loudest hit of the last few seconds, 0 = RelativeRangeDb or more below it).
	/// </summary>
	public float[] FluxLevel { get; } = new float[BandCount];
	/// <summary>Seconds of audio analyzed so far: the clock beat times are measured on.</summary>
	public double AudioTime => hopsTotal * (double)Hop / MixRate + hopFill / (double)MixRate;

	/// <summary>Estimated tempo (0 until one is found).</summary>
	public float Bpm { get; private set; }
	/// <summary>How periodic the onsets are at that tempo, 0-1 (below ~0.1 the music has no clear beat).</summary>
	public float TempoConfidence { get; private set; }

	public static float ToLevel(float linear, float reference)
	{
		if (linear <= 0.0f) return 0.0f;
		float dbBelow = Mathf.LinearToDb(linear) - Mathf.LinearToDb(reference);
		return Mathf.Clamp(1.0f + dbBelow / DynamicRangeDb, 0.0f, 1.0f);
	}

	public override void _Ready()
	{
		// Before every graph, so nodes read this frame's analysis
		ProcessPriority = -100;
		SetMixRate(AudioServer.GetMixRate());
		int bus = AudioServer.GetBusIndex(BusName);
		if (bus < 0)
		{
			GD.PushWarning($"AudioAnalyzer: no audio bus named \"{BusName}\"");
			return;
		}
		capture = new AudioEffectCapture { BufferLength = 0.25f };
		AudioServer.AddBusEffect(bus, capture);
	}

	/// <summary>Sets the sample rate and clears the onset and tempo history.</summary>
	public void SetMixRate(float mixRate)
	{
		MixRate = mixRate > 0 ? mixRate : 44100.0f;
		odf = new float[Mathf.CeilToInt(HistorySeconds * HopRate)];
		odfPos = 0;
		hopsTotal = 0;
		hopFill = 0;
		Bpm = 0;
		pendingBpm = 0;
		TempoConfidence = 0;
	}

	/// <summary>Use the loudest levels over the next few seconds as the top of the scale.</summary>
	public void Normalize(float seconds)
	{
		rmsReference = MinReference;
		peakReference = MinReference;
		normalizeTimeLeft = seconds;
	}

	public override void _Process(double delta)
	{
		if (capture == null) return;
		int available = capture.GetFramesAvailable();
		Analyze(available > 0 ? capture.GetBuffer(available) : [], (float)delta);
	}

	/// <summary>Analyzes the samples that arrived this frame (also called directly by tests).</summary>
	public void Analyze(Vector2[] frames, float delta)
	{
		float peak = 0.0f;
		for (int b = 0; b < BandCount; b++) { Flux[b] = 0; FluxLevel[b] = 0; }
		foreach (Vector2 frame in frames)
		{
			// The louder channel, as the spectrum display does
			float sample = Mathf.Max(Mathf.Abs(frame.X), Mathf.Abs(frame.Y));
			peak = Mathf.Max(peak, sample);
			window[windowPos] = sample;
			windowPos = (windowPos + 1) % RmsWindow;
			AccumulateBands((frame.X + frame.Y) * 0.5f);
		}
		double sumSquares = 0.0;
		foreach (float sample in window) sumSquares += sample * sample;
		Rms = (float)System.Math.Sqrt(sumSquares / RmsWindow);
		Peak = peak;

		if (normalizeTimeLeft > 0.0f)
		{
			normalizeTimeLeft -= delta;
			rmsReference = Mathf.Max(rmsReference, Rms);
			peakReference = Mathf.Max(peakReference, Peak);
		}

		tempoTimer += delta;
		if (tempoTimer >= TempoInterval)
		{
			tempoTimer = 0;
			UpdateTempo();
		}
	}

	private float Coefficient(float cutoffHz) => 1.0f - Mathf.Exp(-Mathf.Tau * cutoffHz / MixRate);

	private void AccumulateBands(float x)
	{
		// Low: two one-poles at 150 Hz. Mid: 250 Hz high-pass of a 3 kHz low-pass. High: above 5 kHz.
		float lowK = Coefficient(150), midLowK = Coefficient(250), midHighK = Coefficient(3000), highK = Coefficient(5000);
		lowState1 += lowK * (x - lowState1);
		lowState2 += lowK * (lowState1 - lowState2);
		midHighState += midHighK * (x - midHighState);
		midLowState += midLowK * (midHighState - midLowState);
		highState += highK * (x - highState);
		float mid = midHighState - midLowState, high = x - highState;
		hopEnergy[0] += x * x;
		hopEnergy[1] += lowState2 * lowState2;
		hopEnergy[2] += mid * mid;
		hopEnergy[3] += high * high;
		if (++hopFill >= Hop) EndHop();
	}

	private void EndHop()
	{
		float odfValue = 0;
		for (int b = 0; b < BandCount; b++)
		{
			float rms = (float)System.Math.Sqrt(hopEnergy[b] / Hop);
			float db = Mathf.LinearToDb(Mathf.Max(rms, 1e-6f));
			float mean = 0;
			foreach (float previous in recentDb[b]) mean += previous;
			mean /= FluxHistoryHops;
			float flux = Mathf.Max(0, db - mean);
			recentDb[b][recentPos] = db;
			hopEnergy[b] = 0;

			// The band's recent loudest falls slowly, so quieter passages still register after a while
			bandPeakDb[b] = Mathf.Max(db, bandPeakDb[b] - PeakFallDbPerSecond / HopRate);
			float level = Mathf.Clamp(1.0f + (db - bandPeakDb[b]) / RelativeRangeDb, 0.0f, 1.0f);
			// Only rises in audible audio count: ignore rises out of near-silence
			if (ToLevel(rms, rmsReference) <= 0) flux = 0;
			if (flux > Flux[b]) { Flux[b] = flux; FluxLevel[b] = level; }
			// Kicks carry the beat best; loud full-band hits help a little
			if (b == (int)Band.Low) odfValue += flux * level;
			else if (b == (int)Band.Full) odfValue += 0.25f * flux * level;
		}
		recentPos = (recentPos + 1) % FluxHistoryHops;
		odf[odfPos] = odfValue;
		odfPos = (odfPos + 1) % odf.Length;
		hopsTotal++;
		hopFill = 0;
	}

	/// <summary>The onset strength `hopsAgo` hops before the newest one, linearly interpolated.</summary>
	private float OdfAt(float hopsAgo)
	{
		if (hopsAgo < 0 || hopsAgo > Mathf.Min(hopsTotal, odf.Length) - 2) return 0;
		int i = Mathf.FloorToInt(hopsAgo);
		float t = hopsAgo - i;
		float a = odf[Mathf.PosMod(odfPos - 1 - i, odf.Length)];
		float b = odf[Mathf.PosMod(odfPos - 2 - i, odf.Length)];
		return a + (b - a) * t;
	}

	private void UpdateTempo()
	{
		int count = (int)Mathf.Min(hopsTotal, odf.Length);
		float hopRate = HopRate;
		int minLag = Mathf.FloorToInt(hopRate * 60.0f / MaxTempoBpm);
		int maxLag = Mathf.CeilToInt(hopRate * 60.0f / MinTempoBpm);
		// Need a few beats of history
		if (count < maxLag * 3) return;

		// Mean-removed onset strength, oldest first
		var x = new float[count];
		float mean = 0;
		for (int i = 0; i < count; i++) { x[i] = OdfAt(count - 1 - i); mean += x[i]; }
		mean /= count;
		double energy = 0;
		for (int i = 0; i < count; i++) { x[i] -= mean; energy += x[i] * x[i]; }
		if (energy <= 1e-6)
		{
			TempoConfidence = 0;
			return;
		}

		int maxNeeded = Mathf.Min(maxLag * 2 + 1, count - 1);
		var ac = new float[maxNeeded + 1];
		for (int lag = minLag; lag <= maxNeeded; lag++)
		{
			double sum = 0;
			for (int i = lag; i < count; i++) sum += x[i] * x[i - lag];
			ac[lag] = (float)(sum / energy * count / (count - lag));
		}

		// Score each lag with its double too (a beat also repeats every two beats), weighted toward ~120 BPM
		float bestScore = float.MinValue;
		int bestLag = 0;
		var score = new float[maxLag + 2];
		for (int lag = minLag; lag <= maxLag; lag++)
		{
			float bpm = hopRate * 60.0f / lag;
			float octaves = Mathf.Log(bpm / 120.0f) / Mathf.Log(2.0f);
			float prior = Mathf.Exp(-0.5f * octaves * octaves / (0.8f * 0.8f));
			float twice = 2 * lag <= maxNeeded ? ac[2 * lag] : 0;
			score[lag] = (ac[lag] + 0.5f * twice) * prior;
			if (score[lag] > bestScore) { bestScore = score[lag]; bestLag = lag; }
		}

		// Parabolic interpolation for a fractional lag
		float fractional = bestLag;
		if (bestLag > minLag && bestLag < maxLag)
		{
			float a = score[bestLag - 1], b = score[bestLag], c = score[bestLag + 1];
			float denominator = a - 2 * b + c;
			if (Mathf.Abs(denominator) > 1e-6f) fractional += Mathf.Clamp(0.5f * (a - c) / denominator, -0.5f, 0.5f);
		}
		float estimate = hopRate * 60.0f / fractional;
		float confidence = Mathf.Clamp(ac[bestLag], 0, 1);
		TempoConfidence = Mathf.Lerp(TempoConfidence, confidence, 0.5f);
		if (confidence < 0.05f) return;

		// Follow small drifts smoothly; take a different tempo only once two estimates agree on it
		if (Bpm <= 0 || Mathf.Abs(estimate / Bpm - 1) < 0.04f)
			Bpm = Bpm <= 0 ? estimate : Mathf.Lerp(Bpm, estimate, 0.3f);
		else if (pendingBpm > 0 && Mathf.Abs(estimate / pendingBpm - 1) < 0.04f)
			Bpm = estimate;
		pendingBpm = estimate;
	}

	/// <summary>
	/// The AudioTime of the most recent beat on a grid with this period that best lines up with
	/// the onsets of the last few seconds, or null without enough audio.
	/// </summary>
	public double? EstimateLastBeat(float periodSeconds)
	{
		float periodHops = periodSeconds * HopRate;
		int count = (int)Mathf.Min(hopsTotal, odf.Length);
		if (periodHops < 2 || count < periodHops * 2) return null;
		int beats = Mathf.Max(2, Mathf.FloorToInt(Mathf.Min(count - 2, 4.0f * HopRate) / periodHops));
		float bestScore = 0, bestOffset = -1;
		for (float offset = 0; offset < periodHops; offset += 0.5f)
		{
			float sum = 0;
			for (int k = 0; k < beats; k++)
			{
				// Peaks a hop either side still count, and recent beats count most
				float at = offset + k * periodHops;
				float onset = Mathf.Max(OdfAt(at), 0.5f * Mathf.Max(OdfAt(at - 1), OdfAt(at + 1)));
				sum += onset * (1.0f - 0.5f * k / beats);
			}
			if (sum > bestScore) { bestScore = sum; bestOffset = offset; }
		}
		if (bestOffset < 0) return null;
		// Hop n covers samples n*Hop to (n+1)*Hop; an onset shows in the hop it starts in
		double newestHopStart = (hopsTotal - 1) * (double)Hop / MixRate;
		return newestHopStart - bestOffset / HopRate;
	}
}
