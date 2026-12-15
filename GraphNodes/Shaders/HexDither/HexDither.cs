using Godot;
using System;

/// <summary>
/// Hex dither from the web app: the Input's brightness picks how far a nested hexagon line
/// pattern is subdivided, drawing the image as hex lines. Color 0 (lines) and Color 1 (background)
/// each pick 0 black, 1 white, 2 the Input colour, 3 the Color Texture (falls back to the Input).
/// </summary>
public partial class HexDither : ShaderNode
{
    public override void _Ready()
    {
        Parameters =
        [
            new Parameter { Name = "Input", Type = SlotType.Texture, ShaderParameterName = "texture0", Description = "Image whose brightness sets the hex pattern" },
            new Parameter { Name = "Color Texture", Type = SlotType.Texture, ShaderParameterName = "texture1", Description = "Colors for color option 3 (the Input if unwired)" },
            new Parameter { Name = "Min Size", Type = SlotType.Float, ShaderParameterName = "min_size", Description = "Side of the smallest hexes, in pixels", Min = 1f, Max = 40f, Value = 6.0f },
            new Parameter { Name = "Steps", Type = SlotType.Integer, ShaderParameterName = "steps", Description = "Number of hex subdivision levels", Min = 1f, Max = 12f, Value = 6 },
            new Parameter { Name = "Line Width", Type = SlotType.Float, ShaderParameterName = "line_width", Description = "Line thickness, in pixels", Min = 0f, Max = 20f, Value = 2.0f },
            new Parameter { Name = "Line Fade", Type = SlotType.Float, ShaderParameterName = "line_fade", Description = "Softness of the line edges, in pixels", Min = 0f, Max = 40f, Value = 12.0f },
            new Parameter { Name = "Gamma", Type = SlotType.Float, ShaderParameterName = "gamma", Description = "Brightness curve before patterning (above 1 darkens midtones)", Min = 0.1f, Max = 4f, Value = 1.0f },
            new Parameter { Name = "Color 0", Type = SlotType.Integer, ShaderParameterName = "color0", Description = "Line color: 0 black, 1 white, 2 Input, 3 Color Texture", Min = 0f, Max = 3f, Value = 3 },
            new Parameter { Name = "Color 1", Type = SlotType.Integer, ShaderParameterName = "color1", Description = "Background: 0 black, 1 white, 2 Input, 3 Color Texture", Min = 0f, Max = 3f, Value = 0 },
            new Parameter { Name = "Control", Type = SlotType.Integer, ShaderParameterName = "control", Description = "Pattern follows 0 luminance or 1 brightness", Min = 0f, Max = 1f, Value = 1 },
            new Parameter { Name = "Invert", Type = SlotType.Integer, ShaderParameterName = "invert", Description = "1 or 0 flips which areas get dense lines", Min = 0f, Max = 1f, Value = 1 },
            new Parameter { Name = "Blend Space", Type = SlotType.Integer, ShaderParameterName = "blend_space", Description = "How colours blend: 0 OKLab (even), 1 HSV (round the hue wheel), 2 RGB (straight mix, the old look)", Min = 0f, Max = 2f, Value = 0 },
        ];
        base._Ready();
    }
}
