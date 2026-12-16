using Godot;
using System;

/// <summary>
/// Hex dither from the web app: the Input's brightness picks how far a nested hexagon line
/// pattern is subdivided, drawing the image as hex lines in Texture 0 (black if unwired) over
/// Texture 1 (white if unwired).
/// </summary>
public partial class HexDither : ShaderNode
{
    public override void _Ready()
    {
        Parameters =
        [
            new Parameter { Name = "Input", Type = SlotType.Texture, ShaderParameterName = "source", Description = "Image whose brightness sets the hex pattern" },
            new Parameter { Name = "Min Size", Type = SlotType.Float, ShaderParameterName = "min_size", Description = "Side of the smallest hexes, in pixels", Min = 1f, Max = 40f, Value = 6.0f },
            new Parameter { Name = "Steps", Type = SlotType.Integer, ShaderParameterName = "steps", Description = "Number of hex subdivision levels", Min = 1f, Max = 12f, Value = 6 },
            new Parameter { Name = "Line Width", Type = SlotType.Float, ShaderParameterName = "line_width", Description = "Line thickness, in pixels", Min = 0f, Max = 20f, Value = 2.0f },
            new Parameter { Name = "Line Fade", Type = SlotType.Float, ShaderParameterName = "line_fade", Description = "Softness of the line edges, in pixels", Min = 0f, Max = 40f, Value = 12.0f },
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
        values.ContainsKey("Color 0") ? [0, -1, 1, 2, 3, 4, 5, -1, -1, 8, 9, 10] : null;
}
