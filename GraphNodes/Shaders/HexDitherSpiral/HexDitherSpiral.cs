using Godot;

/// <summary>
/// HexDither's hex line pattern wrapped into a log-polar spiral that winds into the centre.
/// Ported from the Processing sketch "hextool". Spiral A/B set how the hex lattice wraps the
/// circle; Phase slides the spiral inward and loops seamlessly (runs on its own unless wired).
/// Texture 0 draws the lines (black if unwired) over Texture 1 (white if unwired).
/// </summary>
public partial class HexDitherSpiral : ShaderNode
{
	public override void _Ready()
	{
		AutoTime = new Parameter { Name = "Phase", Type = SlotType.Float, ShaderParameterName = "phase", Description = "Slides the spiral inward, one loop per 1 (runs on its own unless wired)", Value = 0.0f };
		AutoTimeSpeed = new Parameter { Name = "Speed", Type = SlotType.Float, ShaderParameterName = "", Description = "Loops per second while Phase is unwired (the sketch: 0.5 at 60 fps; negative runs outward)", Min = -4f, Max = 4f, Value = 0.5f };
		Parameters =
		[
			new Parameter { Name = "Input", Type = SlotType.Texture, ShaderParameterName = "source", Description = "Image whose brightness sets the hex pattern" },
			AutoTime,
			AutoTimeSpeed,
			new Parameter { Name = "Spiral A", Type = SlotType.Integer, ShaderParameterName = "spiral_a", Description = "With Spiral B, how the hex lattice wraps the circle (bigger = smaller hexes; A vs B sets the winding)", Min = 0f, Max = 200f, Value = 31 },
			new Parameter { Name = "Spiral B", Type = SlotType.Integer, ShaderParameterName = "spiral_b", Description = "With Spiral A, how the hex lattice wraps the circle", Min = 0f, Max = 200f, Value = 51 },
			new Parameter { Name = "Steps", Type = SlotType.Integer, ShaderParameterName = "steps", Description = "Number of hex subdivision levels (more = smaller smallest hexes)", Min = 1f, Max = 12f, Value = 6 },
			new Parameter { Name = "Line Width", Type = SlotType.Float, ShaderParameterName = "line_width", Description = "Line thickness, in pixels at 400 px from the centre (lines thicken outward)", Min = 0f, Max = 20f, Value = 2.0f },
			new Parameter { Name = "Line Fade", Type = SlotType.Float, ShaderParameterName = "line_fade", Description = "Softness of the line edges, in pixels at 400 px from the centre (the sketch: 12)", Min = 0f, Max = 40f, Value = 12.0f },
			new Parameter { Name = "Gamma", Type = SlotType.Float, ShaderParameterName = "gamma", Description = "Brightness curve before patterning (above 1 darkens midtones)", Min = 0.1f, Max = 4f, Value = 1.0f },
			new Parameter { Name = "Texture 0", Type = SlotType.Texture, ShaderParameterName = "texture0", Description = "The lines (black if unwired; wire the Input here for image-coloured lines)" },
			new Parameter { Name = "Texture 1", Type = SlotType.Texture, ShaderParameterName = "texture1", Description = "The background (white if unwired)" },
			new Parameter { Name = "Control", Type = SlotType.Integer, ShaderParameterName = "control", Description = "Pattern follows 0 luminance or 1 brightness", Min = 0f, Max = 1f, Value = 1 },
			new Parameter { Name = "Invert", Type = SlotType.Integer, ShaderParameterName = "invert", Description = "1 or 0 flips which areas get dense lines", Min = 0f, Max = 1f, Value = 1 },
			new Parameter { Name = "Blend Space", Type = SlotType.Integer, ShaderParameterName = "blend_space", Description = "How colours blend: 0 OKLab (even), 1 HSV (round the hue wheel), 2 RGB (straight mix, the old look)", Min = 0f, Max = 2f, Value = 0 },
		];
		base._Ready();
	}

	// Saved when Color 0/1 picked black, white, Input or a Color Texture input (port 1); those
	// wires are dropped and the other inputs move to their new ports
	protected override int[] GetLegacyInputPorts(Godot.Collections.Dictionary values) =>
		values.ContainsKey("Color 0") ? [0, -1, 1, 2, 3, 4, 5, 6, 7, 8, -1, -1, 11, 12, 13] : null;
}
