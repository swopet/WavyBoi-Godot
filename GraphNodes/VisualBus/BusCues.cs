using Godot;
using System.Collections.Generic;
using System.Linq;

/// <summary>One step of bus automation: at At seconds, fade over Fade seconds to these weights.</summary>
public sealed class BusCue
{
	public const int MaxBuses = 4;
	public float At;
	public float Fade;
	public float[] Weights = new float[MaxBuses];

	public float End => At + Fade;

	public Godot.Collections.Dictionary Save() => new()
	{
		["at"] = At,
		["fade"] = Fade,
		["weights"] = new Godot.Collections.Array(Weights.Select(w => Variant.From(w))),
	};

	public static BusCue Load(Godot.Collections.Dictionary data)
	{
		var cue = new BusCue { At = (float)data["at"], Fade = (float)data["fade"] };
		var weights = (Godot.Collections.Array)data["weights"];
		for (int i = 0; i < MaxBuses && i < weights.Count; i++) cue.Weights[i] = (float)weights[i];
		return cue;
	}
}

public static class BusCues
{
	/// <summary>When the last cue's fade ends.</summary>
	public static float Length(IReadOnlyList<BusCue> cues) => cues.Count == 0 ? 0 : cues.Max(c => c.End);

	/// <summary>
	/// The bus weights at <paramref name="time"/>: starting from <paramref name="initial"/>, each cue
	/// (in time order) fades from wherever the weights are when it starts to its own weights.
	/// A cue that starts before the previous fade has finished takes over from mid-fade.
	/// </summary>
	public static float[] Evaluate(IReadOnlyList<BusCue> cues, float[] initial, float time)
	{
		// Only the latest cue to have started decides the weights; it fades from where they were
		// when it started, which in turn came from the cue before it
		var sorted = cues.OrderBy(c => c.At).ToList();   // stable: equal times keep list order
		var from = (float[])initial.Clone();
		BusCue current = null;
		foreach (var cue in sorted)
		{
			if (time < cue.At) break;
			if (current != null) from = At(current, from, cue.At);
			current = cue;
		}
		return current == null ? from : At(current, from, time);
	}

	private static float[] At(BusCue cue, float[] from, float time)
	{
		float t = cue.Fade > 0 ? Mathf.Clamp((time - cue.At) / cue.Fade, 0f, 1f) : 1f;
		var weights = new float[from.Length];
		for (int b = 0; b < weights.Length; b++)
			weights[b] = Mathf.Lerp(from[b], b < cue.Weights.Length ? cue.Weights[b] : 0f, t);
		return weights;
	}
}
