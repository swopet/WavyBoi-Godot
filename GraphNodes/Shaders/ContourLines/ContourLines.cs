using Godot;

/// <summary>
/// Stripes rippling outward from up to four points, squeezed together where the Source image is
/// dark, so they bend around its features. Ported from the Processing sketch "prog_lines".
/// The points are X/Y pairs in 0-1 across the frame. Without a Source it draws plain distance
/// rings. Phase runs on its own unless wired.
/// </summary>
public partial class ContourLines : ShaderNode
{
	public override void _Ready()
	{
		AutoTime = new Parameter { Name = "Phase", Type = SlotType.Float, ShaderParameterName = "phase", Description = "Stripe scroll, one stripe per 1 (runs on its own unless wired)", Value = 0.0f };
		AutoTimeSpeed = new Parameter { Name = "Speed", Type = SlotType.Float, ShaderParameterName = "", Description = "Stripes per second while Phase is unwired (negative scrolls inward)", Min = -8f, Max = 8f, Value = 1.0f };
		Parameters =
		[
			new Parameter { Name = "Source", Type = SlotType.Texture, ShaderParameterName = "texture0", Description = "Image whose dark areas squeeze the stripes (none: plain rings)" },
			AutoTime,
			AutoTimeSpeed,
			new Parameter { Name = "Spacing", Type = SlotType.Float, ShaderParameterName = "spacing", Description = "Distance between stripes, as a share of the frame's short side, through fully dark areas", Min = 0.002f, Max = 0.5f, Value = 0.05f },
			new Parameter { Name = "Steps", Type = SlotType.Integer, ShaderParameterName = "steps", Description = "Samples along each path, minus one (more = stripes follow the image more closely, slower)", Min = 1f, Max = 64f, Value = 2 },
			new Parameter { Name = "Blend", Type = SlotType.Float, ShaderParameterName = "blend", Description = "How softly the points' ripples merge (0 = hard seams)", Min = 0f, Max = 0.2f, Value = 0.005f },
			new Parameter { Name = "Base", Type = SlotType.Float, ShaderParameterName = "base", Description = "Darkness added everywhere, so bright areas still get stripes", Min = 0f, Max = 2f, Value = 0.0f },
			new Parameter { Name = "Points", Type = SlotType.Integer, ShaderParameterName = "point_count", Description = "How many of the four points are used", Min = 1f, Max = 4f, Value = 3 },
			new Parameter { Name = "Point 1 X", Type = SlotType.Float, ShaderParameterName = "", Description = "0 left, 1 right", Min = 0f, Max = 1f, Value = 0.39375f },
			new Parameter { Name = "Point 1 Y", Type = SlotType.Float, ShaderParameterName = "", Description = "0 top, 1 bottom", Min = 0f, Max = 1f, Value = 0.47125f },
			new Parameter { Name = "Point 2 X", Type = SlotType.Float, ShaderParameterName = "", Description = "0 left, 1 right", Min = 0f, Max = 1f, Value = 0.65625f },
			new Parameter { Name = "Point 2 Y", Type = SlotType.Float, ShaderParameterName = "", Description = "0 top, 1 bottom", Min = 0f, Max = 1f, Value = 0.48875f },
			new Parameter { Name = "Point 3 X", Type = SlotType.Float, ShaderParameterName = "", Description = "0 left, 1 right", Min = 0f, Max = 1f, Value = 0.51625f },
			new Parameter { Name = "Point 3 Y", Type = SlotType.Float, ShaderParameterName = "", Description = "0 top, 1 bottom", Min = 0f, Max = 1f, Value = 0.78625f },
			new Parameter { Name = "Point 4 X", Type = SlotType.Float, ShaderParameterName = "", Description = "0 left, 1 right", Min = 0f, Max = 1f, Value = 0.5f },
			new Parameter { Name = "Point 4 Y", Type = SlotType.Float, ShaderParameterName = "", Description = "0 top, 1 bottom", Min = 0f, Max = 1f, Value = 0.25f },
			new Parameter { Name = "Color 0", Type = SlotType.Color, ShaderParameterName = "color0", Description = "Stripe colour (the sketch: black)", Value = new Color(0f, 0f, 0f) },
			new Parameter { Name = "Color 1", Type = SlotType.Color, ShaderParameterName = "color1", Description = "Between-stripe colour (the sketch: white)", Value = new Color(1f, 1f, 1f) },
			new Parameter { Name = "Blend Space", Type = SlotType.Integer, ShaderParameterName = "blend_space", Description = "How colours blend: 0 OKLab (even), 1 HSV (round the hue wheel), 2 RGB (straight mix, the old look)", Min = 0f, Max = 2f, Value = 0 },
		];
		base._Ready();
	}

	public override void _Process(double delta)
	{
		base._Process(delta);
		// The shader takes each point as one vec2; the node shows X and Y as separate inputs
		var material = _shaderMaterial;
		if (material == null) return;
		for (int i = 0; i < 4; i++)
		{
			var x = Parameters[8 + 2 * i].Value;
			var y = Parameters[9 + 2 * i].Value;
			material.SetShaderParameter($"point{i + 1}", new Vector2(x.AsSingle(), y.AsSingle()));
		}
	}
}
