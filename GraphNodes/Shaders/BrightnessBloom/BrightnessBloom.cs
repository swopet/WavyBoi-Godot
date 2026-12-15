using Godot;

/// <summary>
/// Bloom whose radius grows with brightness, so thin bright lines thicken and glow while dark
/// areas stay dark. Ported from the Processing sketch "post".
/// </summary>
public partial class BrightnessBloom : ShaderNode
{
	public override void _Ready()
	{
		Parameters =
		[
			new Parameter { Name = "Source", Type = SlotType.Texture, ShaderParameterName = "texture0", Description = "Image to bloom" },
			new Parameter { Name = "Min Radius", Type = SlotType.Float, ShaderParameterName = "min_radius", Description = "Glow radius of a black pixel, in pixels", Min = 0f, Max = 12f, Value = 1.0f },
			new Parameter { Name = "Max Radius", Type = SlotType.Float, ShaderParameterName = "max_radius", Description = "Glow radius of a white pixel, in pixels (up to 12)", Min = 0.5f, Max = 12f, Value = 6.0f },
			new Parameter { Name = "Curve", Type = SlotType.Float, ShaderParameterName = "curve", Description = "Brightness ^ Curve picks the radius between Min and Max (below 1 favours bright)", Min = 0.1f, Max = 4f, Value = 0.9f },
			new Parameter { Name = "Falloff", Type = SlotType.Float, ShaderParameterName = "falloff", Description = "Edge of the glow: low stays flat to the edge, 1 fades linearly, higher fades fast", Min = 0.05f, Max = 4f, Value = 0.2f },
			new Parameter { Name = "Gain", Type = SlotType.Float, ShaderParameterName = "gain", Description = "Overall brightness of the result", Min = 0f, Max = 4f, Value = 1.0f },
			new Parameter { Name = "Color (0 gray, 1 color)", Type = SlotType.Integer, ShaderParameterName = "color_mode", Description = "0 grayscale like the original sketch, 1 keeps the source colours", Min = 0f, Max = 1f, Value = 0 },
		];
		base._Ready();
	}
}
