using Godot;

/// <summary>
/// Nested half-and-half discs that shrink inward one ring per cycle while turning half a
/// revolution, so the pattern loops seamlessly. Ported from the Processing sketch "bw_hemiarcs".
/// Phase runs on its own (x Speed cycles per second) unless something is wired into it; wiring
/// Beat Phase steps one ring per beat.
/// </summary>
public partial class BwHemiArcs : ShaderNode
{
	public override void _Ready()
	{
		AutoTime = new Parameter { Name = "Phase", Type = SlotType.Float, ShaderParameterName = "phase", Description = "Position in the cycle; only the fraction counts (runs on its own unless wired; try Beat Phase)", Value = 0.0f };
		AutoTimeSpeed = new Parameter { Name = "Speed", Type = SlotType.Float, ShaderParameterName = "", Description = "Cycles per second while Phase is unwired (the sketch: 1 at 60 fps)", Min = 0f, Max = 8f, Value = 1.0f };
		Parameters =
		[
			AutoTime,
			AutoTimeSpeed,
			new Parameter { Name = "Rings", Type = SlotType.Float, ShaderParameterName = "rings", Description = "Rings from the centre to the edge of the frame's short side", Min = 1f, Max = 60f, Value = 10.0f },
			new Parameter { Name = "Stagger", Type = SlotType.Float, ShaderParameterName = "stagger", Description = "How much later each ring inward turns (1 = all together)", Min = 1f, Max = 1.5f, Value = 1.1f },
			new Parameter { Name = "Reverse Every", Type = SlotType.Integer, ShaderParameterName = "reverse_every", Description = "Every Nth ring turns the other way (0 = none)", Min = 0f, Max = 16f, Value = 5 },
			new Parameter { Name = "Line Width", Type = SlotType.Float, ShaderParameterName = "line_width", Description = "Outline width in pixels (0 hides the lines)", Min = 0f, Max = 8f, Value = 1.0f },
			new Parameter { Name = "Line Color", Type = SlotType.Color, ShaderParameterName = "line_color", Description = "Outline colour", Value = new Color(0.5f, 0.5f, 0.5f) },
			new Parameter { Name = "Texture 0", Type = SlotType.Texture, ShaderParameterName = "texture0", Description = "Fills one half of each disc (black if unwired)" },
			new Parameter { Name = "Texture 1", Type = SlotType.Texture, ShaderParameterName = "texture1", Description = "Fills the other half (white if unwired)" },
			new Parameter { Name = "Blend Space", Type = SlotType.Integer, ShaderParameterName = "blend_space", Description = "How colours blend: 0 OKLab (even), 1 HSV (round the hue wheel), 2 RGB (straight mix, the old look)", Min = 0f, Max = 2f, Value = 0 },
		];
		base._Ready();
	}

	// Saved as Hemiarcs, when Color 0/1 (ports 7, 8) were colours; the textures took their places
	protected override int[] GetLegacyInputPorts(Godot.Collections.Dictionary values) =>
		values.ContainsKey("Color 0") ? [0, 1, 2, 3, 4, 5, 6, -1, -1, 9] : null;
}
