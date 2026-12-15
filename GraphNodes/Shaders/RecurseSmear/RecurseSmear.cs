using Godot;

/// <summary>
/// A feedback smear that pulls inward and bleeds colour, ported from the old shader recurse_2.frag.
/// One pass: wire a Frame Buffer of its output into Feedback and a Frame Buffer of Source into
/// Last Source (the built-in module "Recurse Smear" does this).
/// </summary>
public partial class RecurseSmear : ShaderNode
{
	public override void _Ready()
	{
		AutoTime = new Parameter { Name = "Time (s)", Type = SlotType.Float, ShaderParameterName = "time", Description = "Clock for the wobble and drift, in seconds (runs on its own unless wired)", Value = 0.0f };
		AutoTimeSpeed = new Parameter { Name = "Speed", Type = SlotType.Float, ShaderParameterName = "", Description = "How fast Time runs while unwired (1 = real time; 0 holds)", Min = 0f, Max = 4f, Value = 1.0f };
		Parameters =
		[
			new Parameter { Name = "Source", Type = SlotType.Texture, ShaderParameterName = "source", Description = "Image fed into the loop" },
			new Parameter { Name = "Feedback", Type = SlotType.Texture, ShaderParameterName = "feedback", Description = "This node's last frame: a Frame Buffer of its own output (the built-in module wires it)" },
			new Parameter { Name = "Last Source", Type = SlotType.Texture, ShaderParameterName = "last_source", Description = "Source's previous frame (a Frame Buffer of Source): where it changed, the Source shows through" },
			AutoTime,
			AutoTimeSpeed,
			new Parameter { Name = "Rotate", Type = SlotType.Float, ShaderParameterName = "rotate", Description = "How much the smear wobbles round", Min = 0f, Max = 8f, Value = 1.0f },
			new Parameter { Name = "Shift", Type = SlotType.Float, ShaderParameterName = "shift", Description = "Hue drift and colour bleed: higher drifts faster and keeps colours stronger", Min = 0f, Max = 8f, Value = 1.0f },
		];
		base._Ready();
	}
}
