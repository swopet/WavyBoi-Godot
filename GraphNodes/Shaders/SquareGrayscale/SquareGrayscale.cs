using Godot;
using System;

/// <summary>
/// Halftone squares sized by Texture 0's brightness, blended toward Texture 1.
/// Time runs on its own (x Speed) unless a Time node is wired into it.
/// </summary>
public partial class SquareGrayscale : ShaderNode
{
    public override void _Ready()
    {
        AutoTime = new Parameter { Name = "Time", Type = SlotType.Float, ShaderParameterName = "time", Description = "Animation time in seconds (runs on its own unless wired)", Min = 0f, Value = 0.0f };
        AutoTimeSpeed = new Parameter { Name = "Speed", Type = SlotType.Float, ShaderParameterName = "", Description = "Animation speed while Time is unwired (1 = normal)", Min = 0f, Max = 4f, Value = 1.0f };
        Parameters =
        [
            new Parameter { Name = "Texture 0", Type = SlotType.Texture, ShaderParameterName = "texture0", Description = "Image whose brightness sizes the squares" },
            new Parameter { Name = "Texture 1", Type = SlotType.Texture, ShaderParameterName = "texture1", Description = "Image blended in by brightness" },
            AutoTime,
            AutoTimeSpeed,
            new Parameter { Name = "Bass", Type = SlotType.Float, ShaderParameterName = "bass", Description = "Audio level that twists cells when Bass Twist is on", Min = 0f, Max = 1f, Value = 0.0f },
            new Parameter { Name = "Bass Twist (0 off, 1 on)", Type = SlotType.Integer, ShaderParameterName = "bass_twist", Description = "1 lets Bass swirl each cell", Min = 0f, Max = 1f, Value = 0 },
        ];
        base._Ready();
    }
}
