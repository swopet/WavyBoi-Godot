using Godot;

/// <summary>
/// Shared per-frame audio analysis for the whole project, so any number of audio nodes cost the
/// same. Reads raw samples from an AudioEffectCapture added to the Spectrum bus (the mic or the
/// audio file play there) and computes loudness once per frame, before the graphs run.
/// Levels are 0-1 on a dB scale like the spectrum display: the calibrated peak (set by Normalize)
/// is 1, DynamicRangeDb below it is 0.
/// </summary>
public partial class AudioAnalyzer : Node
{
	public const float DynamicRangeDb = 60.0f;
	private const string BusName = "Spectrum";
	private const int RmsWindow = 2048;        // samples (~46 ms at 44.1 kHz)
	private const float MinReference = 0.0001f; // -80 dBFS: keeps the scale sane after silence

	private AudioEffectCapture capture;
	private readonly float[] window = new float[RmsWindow];
	private int windowPos;

	// Full scale until Normalize calibrates to the music
	private float rmsReference = 1.0f;
	private float peakReference = 1.0f;
	private float normalizeTimeLeft;

	/// <summary>Linear RMS over the last ~46 ms (0 to 1 full scale).</summary>
	public float Rms { get; private set; }
	/// <summary>Linear peak of the samples that arrived this frame.</summary>
	public float Peak { get; private set; }
	/// <summary>Rms, 0-1 relative to the calibrated level.</summary>
	public float RmsLevel => ToLevel(Rms, rmsReference);
	/// <summary>Peak, 0-1 relative to the calibrated level.</summary>
	public float PeakLevel => ToLevel(Peak, peakReference);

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
		int bus = AudioServer.GetBusIndex(BusName);
		if (bus < 0)
		{
			GD.PushWarning($"AudioAnalyzer: no audio bus named \"{BusName}\"");
			return;
		}
		capture = new AudioEffectCapture { BufferLength = 0.25f };
		AudioServer.AddBusEffect(bus, capture);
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
		float peak = 0.0f;
		if (available > 0)
		{
			foreach (Vector2 frame in capture.GetBuffer(available))
			{
				// The louder channel, as the spectrum display does
				float sample = Mathf.Max(Mathf.Abs(frame.X), Mathf.Abs(frame.Y));
				peak = Mathf.Max(peak, sample);
				window[windowPos] = sample;
				windowPos = (windowPos + 1) % RmsWindow;
			}
		}
		double sumSquares = 0.0;
		foreach (float sample in window) sumSquares += sample * sample;
		Rms = (float)System.Math.Sqrt(sumSquares / RmsWindow);
		Peak = peak;

		if (normalizeTimeLeft > 0.0f)
		{
			normalizeTimeLeft -= (float)delta;
			rmsReference = Mathf.Max(rmsReference, Rms);
			peakReference = Mathf.Max(peakReference, Peak);
		}
	}
}
