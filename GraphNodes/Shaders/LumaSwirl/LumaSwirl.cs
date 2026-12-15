using Godot;

/// <summary>
/// Swirls the image around the centre wherever it is bright: brighter parts twist further and
/// show a rotated, stretched, drifting copy. Phase turns and drifts it (one cycle = 16 s at the
/// original's speed, and it loops); Bass (wire Audio Band) slides the copy sideways. Ported from
/// the old shader lum_rotate.frag.
/// </summary>
public partial class LumaSwirl : ShaderNode
{
	public override void _Ready()
	{
		AutoTime = new Parameter { Name = "Phase", Type = SlotType.Float, ShaderParameterName = "phase", Description = "Turn and drift of the copy; only the fraction counts (runs on its own unless wired)", Value = 0.0f };
		AutoTimeSpeed = new Parameter { Name = "Speed", Type = SlotType.Float, ShaderParameterName = "", Description = "Cycles per second while Phase is unwired (the original: 1/16)", Min = 0f, Max = 2f, Value = 0.0625f };
		Parameters =
		[
			new Parameter { Name = "Source", Type = SlotType.Texture, ShaderParameterName = "source", Description = "Image to work on" },
			AutoTime,
			AutoTimeSpeed,
			new Parameter { Name = "Twist", Type = SlotType.Float, ShaderParameterName = "twist", Description = "How far brightness twists the copy, in half turns per unit of radius (the original: 1)", Min = 0f, Max = 4f, Value = 1.0f },
			new Parameter { Name = "Stretch", Type = SlotType.Float, ShaderParameterName = "stretch", Description = "Sideways stretch of the copy (the original: 4)", Min = 0f, Max = 16f, Value = 4.0f },
			new Parameter { Name = "Bass", Type = SlotType.Float, ShaderParameterName = "bass", Description = "Slides the copy sideways (wire Audio Band); full at 0.5", Min = 0f, Max = 1f, Value = 0.0f },
		];
		base._Ready();
	}
}
