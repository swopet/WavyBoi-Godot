using Godot;

/// <summary>
/// Moire from a camera filming a screen, ported from the old shader moire.frag. Its three values
/// swung with time in the original (Sensor Fill 0.5 + 0.49 cos(2.4 t), Display Fill
/// 0.5 + 0.49 sin(1.714 t), Resolution Ratio 5 + 4.79 cos(0.387 t)); drive them from Time through
/// Formulas for that, as the example project does.
/// </summary>
public partial class Moire : ShaderNode
{
	public override void _Ready()
	{
		Parameters =
		[
			new Parameter { Name = "Sensor Fill", Type = SlotType.Float, ShaderParameterName = "sensor_fill", Description = "Part of each camera pixel's side that gathers light (the original swung 0.01-0.99)", Min = 0.01f, Max = 1f, Value = 0.5f },
			new Parameter { Name = "Display Fill", Type = SlotType.Float, ShaderParameterName = "display_fill", Description = "Part of each display pixel's side that is lit (the original swung 0.01-0.99)", Min = 0.01f, Max = 1f, Value = 0.5f },
			new Parameter { Name = "Resolution Ratio", Type = SlotType.Float, ShaderParameterName = "resolution_ratio", Description = "Display pixel spacing, in camera pixels (the original swung 0.21-9.79)", Min = 0.1f, Max = 20f, Value = 5.0f },
			new Parameter { Name = "Lens Warp", Type = SlotType.Float, ShaderParameterName = "lens_warp", Description = "Stretch toward the edges, per pixel from the centre (the original: 0.001; 0 = flat)", Min = 0f, Max = 0.005f, Value = 0.001f },
		];
		base._Ready();
	}
}
