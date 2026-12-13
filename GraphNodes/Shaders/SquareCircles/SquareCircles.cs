using Godot;
using System;

/// <summary>
/// Rings of orbiting squares over 4 scrolling layers, blended with Feedback by Mask.
/// Time runs on its own (x Speed) unless a Time node is wired into it.
/// </summary>
public partial class SquareCircles : ShaderNode
{
    public override void _Ready()
    {
        AutoTime = new Parameter { Name = "Time", Type = SlotType.Float, ShaderParameterName = "time", Description = "Animation time in seconds (runs on its own unless wired)", Min = 0f, Value = 0.0f };
        AutoTimeSpeed = new Parameter { Name = "Speed", Type = SlotType.Float, ShaderParameterName = "", Description = "Animation speed while Time is unwired (1 = normal)", Min = 0f, Max = 4f, Value = 1.0f };
        Parameters =
        [
            new Parameter { Name = "Mask", Type = SlotType.Texture, ShaderParameterName = "texture0", Description = "Brightness sets how much trail shows (oscillates if unwired)" },
            new Parameter { Name = "Feedback", Type = SlotType.Texture, ShaderParameterName = "textureFeedback", Description = "Last frame: a Frame Buffer of this node's output" },
            AutoTime,
            AutoTimeSpeed,
            new Parameter { Name = "Bass", Type = SlotType.Float, ShaderParameterName = "bass", Description = "Audio level that enlarges the rings (wire an Audio Band)", Min = 0f, Max = 1f, Value = 0.0f },
        ];
        base._Ready();
    }
}
