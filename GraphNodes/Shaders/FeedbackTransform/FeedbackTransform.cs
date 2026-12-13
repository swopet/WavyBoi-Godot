using Godot;
using System;

/// <summary>
/// One pass of a feedback loop: zoom/rotate/shift and fade the Feedback texture (last frame,
/// from a Frame Buffer), then blend the Fresh texture on top.
/// </summary>
public partial class FeedbackTransform : ShaderNode
{
    public override void _Ready()
    {
        Parameters =
        [
            new Parameter { Name = "Feedback", Type = SlotType.Texture, ShaderParameterName = "textureFeedback", Description = "Last frame: a Frame Buffer of this node's output" },
            new Parameter { Name = "Fresh", Type = SlotType.Texture, ShaderParameterName = "textureFresh", Description = "New image blended on top each pass" },
            new Parameter { Name = "Zoom", Type = SlotType.Float, ShaderParameterName = "zoom", Description = "Scale per pass (above 1 grows, below 1 shrinks)", Min = 0.9f, Max = 1.1f, Value = 1.02f },
            new Parameter { Name = "Rotation Degrees", Type = SlotType.Float, ShaderParameterName = "rotation_degrees", Description = "Counter-clockwise turn per pass, in degrees", Min = -10f, Max = 10f, Value = 1.0f },
            new Parameter { Name = "Offset X", Type = SlotType.Float, ShaderParameterName = "offset_x", Description = "Shift per pass, as a fraction of the width (+ is right)", Min = -0.05f, Max = 0.05f, Value = 0.0f },
            new Parameter { Name = "Offset Y", Type = SlotType.Float, ShaderParameterName = "offset_y", Description = "Shift per pass, as a fraction of the height (+ is down)", Min = -0.05f, Max = 0.05f, Value = 0.0f },
            new Parameter { Name = "Decay", Type = SlotType.Float, ShaderParameterName = "decay", Description = "Fraction faded toward black each pass", Min = 0f, Max = 0.2f, Value = 0.02f },
            new Parameter { Name = "Fresh Amount", Type = SlotType.Float, ShaderParameterName = "fresh_amount", Description = "Strength of the Fresh image", Min = 0f, Max = 1f, Value = 1.0f },
            new Parameter { Name = "Blend Mode (0 mix, 1 add, 2 lighten)", Type = SlotType.Integer, ShaderParameterName = "blend_mode", Description = "How Fresh combines: 0 mix, 1 add, 2 lighten", Min = 0f, Max = 2f, Value = 2 },
        ];
        base._Ready();
    }
}
