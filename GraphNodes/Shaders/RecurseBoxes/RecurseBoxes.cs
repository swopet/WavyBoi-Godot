using Godot;

/// <summary>
/// A feedback tunnel seen through brightness-sized boxes, ported from the old shader recurse_1.frag.
/// One pass: wire a Frame Buffer of its output into Feedback (the built-in module "Recurse Boxes"
/// does this).
/// </summary>
public partial class RecurseBoxes : ShaderNode
{
	public override void _Ready()
	{
		AutoTime = new Parameter { Name = "Time (s)", Type = SlotType.Float, ShaderParameterName = "time", Description = "Clock for the wobble and drift, in seconds (runs on its own unless wired)", Value = 0.0f };
		AutoTimeSpeed = new Parameter { Name = "Speed", Type = SlotType.Float, ShaderParameterName = "", Description = "How fast Time runs while unwired (1 = real time; 0 holds)", Min = 0f, Max = 4f, Value = 1.0f };
		Parameters =
		[
			new Parameter { Name = "Source", Type = SlotType.Texture, ShaderParameterName = "source", Description = "Image fed into the loop" },
			new Parameter { Name = "Feedback", Type = SlotType.Texture, ShaderParameterName = "feedback", Description = "This node's last frame: a Frame Buffer of its own output (the built-in module wires it)" },
			AutoTime,
			AutoTimeSpeed,
			new Parameter { Name = "Scale", Type = SlotType.Float, ShaderParameterName = "scale_amount", Description = "Size of the box grid; it breathes between 0.5 and 0.5 + 2 x Scale tiles (the original: scale_val)", Min = 0f, Max = 8f, Value = 1.0f },
			new Parameter { Name = "Rotate", Type = SlotType.Float, ShaderParameterName = "rotate", Description = "How much the tunnel wobbles round as it zooms", Min = 0f, Max = 8f, Value = 1.0f },
			new Parameter { Name = "Shift", Type = SlotType.Float, ShaderParameterName = "shift", Description = "Hue drift per frame in bright parts", Min = 0f, Max = 8f, Value = 1.0f },
			new Parameter { Name = "Bass", Type = SlotType.Float, ShaderParameterName = "bass", Description = "Swirls the boxes and speeds the hue drift (wire Audio Band)", Min = 0f, Max = 1f, Value = 0.0f },
		];
		base._Ready();
	}
}
