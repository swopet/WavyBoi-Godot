using Godot;
using System;

/// <summary>
/// Rotates each pixel's hue by its angle around a centre point (0-1 across the image, default the
/// middle) plus an Offset in degrees; one turn around the centre is one turn of the colour wheel.
/// </summary>
public partial class RadialHueShift : ShaderNode
{
    public override void _Ready()
    {
        Parameters =
        [
            new Parameter { Name = "Input", Type = SlotType.Texture, ShaderParameterName = "texture0", Description = "Image to recolor" },
            new Parameter { Name = "Center X", Type = SlotType.Float, ShaderParameterName = "center_x", Description = "Center of the hue wheel (0 left, 1 right)", Min = 0f, Max = 1f, Value = 0.5f },
            new Parameter { Name = "Center Y", Type = SlotType.Float, ShaderParameterName = "center_y", Description = "Center of the hue wheel (0 top, 1 bottom)", Min = 0f, Max = 1f, Value = 0.5f },
            new Parameter { Name = "Offset", Type = SlotType.Float, ShaderParameterName = "offset", Description = "Hue rotation added everywhere, in degrees", Min = 0f, Max = 360f, Value = 0.0f },
        ];
        base._Ready();
    }
}
