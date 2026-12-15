using Godot;

/// <summary>
/// Reveals the image by brightness: at 0 only pure white shows; raising Gray Reveal brings in
/// darker parts as a white key, and raising Color Reveal lets their real colours through.
/// The original faded both from 0 to 1 (gray over 208 s, colour over 144 s) to bring a picture
/// in from black. Ported from the old shader lum_gray.frag.
/// </summary>
public partial class LumaReveal : ShaderNode
{
	public override void _Ready()
	{
		Parameters =
		[
			new Parameter { Name = "Source", Type = SlotType.Texture, ShaderParameterName = "source", Description = "Image to work on" },
			new Parameter { Name = "Gray Reveal", Type = SlotType.Float, ShaderParameterName = "gray_reveal", Description = "How dark a part can be and still show, as a white key (0 = only pure white, 1 = everything)", Min = 0f, Max = 1f, Value = 1.0f },
			new Parameter { Name = "Color Reveal", Type = SlotType.Float, ShaderParameterName = "color_reveal", Description = "How dark a part can be and still show its real colour (0 = none, 1 = everything)", Min = 0f, Max = 1f, Value = 1.0f },
			new Parameter { Name = "Blend Space", Type = SlotType.Integer, ShaderParameterName = "blend_space", Description = "How colours blend: 0 OKLab (even), 1 HSV (round the hue wheel), 2 RGB (straight mix, the old look)", Min = 0f, Max = 2f, Value = 0 },
		];
		base._Ready();
	}
}
