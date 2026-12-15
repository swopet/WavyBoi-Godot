using Godot;

/// <summary>
/// Ripples the image with two sine waves: bright parts wave sideways, dark parts wave up and down,
/// and the rippled copy shows through in proportion to brightness. Phase moves the waves (one
/// cycle = 32 s at the original's speed, and it loops); Bass (wire Audio Band) shows the rippled
/// copy everywhere. Ported from the old shader lum_wave.frag.
/// </summary>
public partial class LumaWave : ShaderNode
{
	public override void _Ready()
	{
		AutoTime = new Parameter { Name = "Phase", Type = SlotType.Float, ShaderParameterName = "phase", Description = "Position of the waves; only the fraction counts (runs on its own unless wired)", Value = 0.0f };
		AutoTimeSpeed = new Parameter { Name = "Speed", Type = SlotType.Float, ShaderParameterName = "", Description = "Cycles per second while Phase is unwired (the original: 1/32)", Min = 0f, Max = 2f, Value = 0.03125f };
		Parameters =
		[
			new Parameter { Name = "Source", Type = SlotType.Texture, ShaderParameterName = "source", Description = "Image to work on" },
			AutoTime,
			AutoTimeSpeed,
			new Parameter { Name = "X Amount", Type = SlotType.Float, ShaderParameterName = "x_amount", Description = "Sideways ripple in bright parts, as a fraction of the frame (the original: 0.05)", Min = 0f, Max = 0.5f, Value = 0.05f },
			new Parameter { Name = "Y Amount", Type = SlotType.Float, ShaderParameterName = "y_amount", Description = "Up-and-down ripple in dark parts, as a fraction of the frame (the original: 0.04)", Min = 0f, Max = 0.5f, Value = 0.04f },
			new Parameter { Name = "Bass", Type = SlotType.Float, ShaderParameterName = "bass", Description = "Shows the rippled copy everywhere, not just in bright parts (wire Audio Band); full at 0.5", Min = 0f, Max = 1f, Value = 0.0f },
		];
		base._Ready();
	}
}
