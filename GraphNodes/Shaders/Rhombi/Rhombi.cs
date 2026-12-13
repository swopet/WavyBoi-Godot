using Godot;
using System;

/// <summary>
/// Morphing rhombus tiling; contour bands blend Texture 0 (black) and Texture 1 (white).
/// Time runs on its own (x Speed) unless a Time node is wired into it.
/// </summary>
public partial class Rhombi : ShaderNode
{
    public override void _Ready()
    {
        AutoTime = new Parameter { Name = "Time", Type = SlotType.Float, ShaderParameterName = "time", Description = "Animation time in seconds (runs on its own unless wired)", Min = 0f, Value = 0.0f };
        AutoTimeSpeed = new Parameter { Name = "Speed", Type = SlotType.Float, ShaderParameterName = "", Description = "Animation speed while Time is unwired (1 = normal)", Min = 0f, Max = 4f, Value = 1.0f };
        Parameters =
        [
            new Parameter { Name = "Texture 0", Type = SlotType.Texture, ShaderParameterName = "texture0", Description = "Fills the dark bands (black if unwired)" },
            new Parameter { Name = "Texture 1", Type = SlotType.Texture, ShaderParameterName = "texture1", Description = "Fills the light bands (white if unwired)" },
            AutoTime,
            AutoTimeSpeed,
            new Parameter { Name = "Bass", Type = SlotType.Float, ShaderParameterName = "bass", Description = "Audio level that adds more bands (wire an Audio Band)", Min = 0f, Max = 1f, Value = 0.0f },
            new Parameter { Name = "Scale", Type = SlotType.Float, ShaderParameterName = "scale", Description = "Tiles across the width", Min = 1f, Max = 40f, Value = 12.0f },
        ];
        base._Ready();
    }
}
