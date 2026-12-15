using Godot;

/// <summary>
/// A colour key, ported from the old shader piano-11-21.frag: pixels near a hue, and pixels near
/// a saturation, are replaced by Key Color (black in the original).
/// </summary>
public partial class HueKey : ShaderNode
{
	public override void _Ready()
	{
		Parameters =
		[
			new Parameter { Name = "Source", Type = SlotType.Texture, ShaderParameterName = "source", Description = "Image to key" },
			new Parameter { Name = "Hue", Type = SlotType.Float, ShaderParameterName = "hue", Description = "Hue to key out, 0-1 round the colour wheel (the original: 0.1, orange)", Min = 0f, Max = 1f, Value = 0.1f },
			new Parameter { Name = "Hue Width", Type = SlotType.Float, ShaderParameterName = "hue_width", Description = "How far from Hue is still keyed, with a soft edge (the original: 0.05)", Min = 0f, Max = 0.5f, Value = 0.05f },
			new Parameter { Name = "Saturation", Type = SlotType.Float, ShaderParameterName = "saturation", Description = "Saturation that is keyed out whatever its hue (the original: 0.5)", Min = 0f, Max = 1f, Value = 0.5f },
			new Parameter { Name = "Saturation Width", Type = SlotType.Float, ShaderParameterName = "saturation_width", Description = "How far from Saturation is still keyed (the original: 0.2; 0 turns this key off)", Min = 0f, Max = 1f, Value = 0.2f },
			new Parameter { Name = "Key Color", Type = SlotType.Color, ShaderParameterName = "key_color", Description = "What keyed pixels become (the original: black)", Value = new Color(0f, 0f, 0f) },
			new Parameter { Name = "Blend Space", Type = SlotType.Integer, ShaderParameterName = "blend_space", Description = "How colours blend: 0 OKLab (even), 1 HSV (round the hue wheel), 2 RGB (straight mix, the old look)", Min = 0f, Max = 2f, Value = 0 },
		];
		base._Ready();
	}
}
