using Godot;

/// <summary>
/// Crossfades A into B, optionally through a Mask (bright parts of the mask show B). Ported from
/// the old shader fader.frag, which faded over a time range; the lum_* shaders' mask and second
/// image also live here.
/// </summary>
public partial class Mix : ShaderNode
{
	public override void _Ready()
	{
		Parameters =
		[
			new Parameter { Name = "A", Type = SlotType.Texture, ShaderParameterName = "texture_a", Description = "Image shown at Amount 0 (none: black)" },
			new Parameter { Name = "B", Type = SlotType.Texture, ShaderParameterName = "texture_b", Description = "Image shown at Amount 1 (none: black)" },
			new Parameter { Name = "Amount", Type = SlotType.Float, ShaderParameterName = "amount", Description = "0 shows A, 1 shows B (for a timed fade like the original, drive it with Time through a Formula: smoothstep(start, end, t))", Min = 0f, Max = 1f, Value = 0.5f },
			new Parameter { Name = "Mask", Type = SlotType.Texture, ShaderParameterName = "mask", Description = "Optional: its brightness scales Amount per pixel, so bright parts show B" },
			new Parameter { Name = "Invert Mask", Type = SlotType.Integer, ShaderParameterName = "invert_mask", Description = "1 makes dark parts of the mask show B", Min = 0f, Max = 1f, Value = 0 },
		];
		base._Ready();
	}
}
