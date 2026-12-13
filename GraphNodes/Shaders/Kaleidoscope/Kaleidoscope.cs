using Godot;
using System;

/// <summary>
/// Kaleidoscope: folds the input around a centre into mirrored wedges.
/// </summary>
public partial class Kaleidoscope : ShaderNode
{
    public override void _Ready()
    {
        Parameters =
        [
            new Parameter { Name = "Input", Type = SlotType.Texture, ShaderParameterName = "textureInput", Description = "Image to reflect" },
            new Parameter { Name = "Zoom", Type = SlotType.Float, ShaderParameterName = "zoom", Description = "Magnification of the reflected image", Min = 0.1f, Max = 4f, Value = 1.0f },
            new Parameter { Name = "Reflections", Type = SlotType.Float, ShaderParameterName = "reflections", Description = "Number of mirror segments", Min = 1f, Max = 16f, Value = 4.0f },
            new Parameter { Name = "Rotation (radians)", Type = SlotType.Float, ShaderParameterName = "rotation", Description = "Pattern rotation, in radians", Min = -3.1416f, Max = 3.1416f, Value = 0.0f },
            new Parameter { Name = "Sample Center X", Type = SlotType.Float, ShaderParameterName = "sample_center_x", Description = "Point in the input the reflections pivot on (0 left, 1 right)", Min = 0f, Max = 1f, Value = 0.5f },
            new Parameter { Name = "Sample Center Y", Type = SlotType.Float, ShaderParameterName = "sample_center_y", Description = "Point in the input the reflections pivot on (0 top, 1 bottom)", Min = 0f, Max = 1f, Value = 0.5f },
            new Parameter { Name = "Offset Center X", Type = SlotType.Float, ShaderParameterName = "offset_center_x", Description = "Where on screen the pattern is centered (0 left, 1 right)", Min = 0f, Max = 1f, Value = 0.5f },
            new Parameter { Name = "Offset Center Y", Type = SlotType.Float, ShaderParameterName = "offset_center_y", Description = "Where on screen the pattern is centered (0 top, 1 bottom)", Min = 0f, Max = 1f, Value = 0.5f },
            new Parameter { Name = "Circle Mode (0 off, 1 on)", Type = SlotType.Integer, ShaderParameterName = "circle_mode", Description = "1 keeps only the centered circle (outside is transparent)", Min = 0f, Max = 1f, Value = 0 },
        ];
        base._Ready();
        // Circle mode leaves the corners transparent; keep that alpha for whatever composites this
        GetNode<SubViewport>("PreviewPanel/TextureRect/SubViewport").TransparentBg = true;
    }
}
