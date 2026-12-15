using Godot;

/// <summary>
/// Mixes in an upside-down copy of the image wherever it is bright, so bright parts show the
/// flipped picture. Phase scrolls the copy (one cycle = one full mirror period, so it loops),
/// Stepping slices it into vertical strips, and Shift (wire bass) pushes it sideways in the dark
/// parts and diagonally in the bright parts. Ported from the old shader lum_flip.frag; its
/// performance timeline is now inputs.
/// </summary>
public partial class LumaFlip : ShaderNode
{
	public override void _Ready()
	{
		AutoTime = new Parameter { Name = "Phase", Type = SlotType.Float, ShaderParameterName = "phase", Description = "Scroll position of the flipped copy; only the fraction counts (runs on its own unless wired)", Value = 0.0f };
		AutoTimeSpeed = new Parameter { Name = "Speed", Type = SlotType.Float, ShaderParameterName = "", Description = "Scroll cycles per second while Phase is unwired (the original: one scroll over about 108 s; 0 holds)", Min = 0f, Max = 2f, Value = 0.0f };
		Parameters =
		[
			new Parameter { Name = "Source", Type = SlotType.Texture, ShaderParameterName = "source", Description = "Image to work on" },
			AutoTime,
			AutoTimeSpeed,
			new Parameter { Name = "Step Size", Type = SlotType.Float, ShaderParameterName = "step_size", Description = "Width of the strips, as a fraction of the frame (the original went from 0.01 to 0.11)", Min = 0.005f, Max = 0.5f, Value = 0.11f },
			new Parameter { Name = "Stepping", Type = SlotType.Float, ShaderParameterName = "stepping", Description = "How much the copy is sliced into strips (0 off, 1 full)", Min = 0f, Max = 1f, Value = 0.0f },
			new Parameter { Name = "Shift", Type = SlotType.Float, ShaderParameterName = "shift", Description = "Sideways push of the copy, darker parts more (wire Audio Band for bass)", Min = 0f, Max = 1f, Value = 0.0f },
		];
		base._Ready();
	}
}
