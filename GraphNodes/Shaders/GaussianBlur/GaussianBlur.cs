using Godot;
using System;

public partial class GaussianBlur : ShaderNode
{
    Parameter originalTextureParemeter;
    Parameter blurSizeParameter;
    Parameter xStepParameter;
    Parameter yStepParameter;

    public override void _Ready()
    {
        originalTextureParemeter = new Parameter
        {
            Name = "Original Texture",
            Type = SlotType.Texture,
            ShaderParameterName = "textureOriginal", Description = "Image to blur"
        };
        blurSizeParameter = new Parameter
        {
            Name = "Blur Radius",
            Type = SlotType.Float,
            ShaderParameterName = "radius", Description = "Blur size, in pixels", Min = 0f, Max = 50f,
            Value = 10.0f
        };
        xStepParameter = new Parameter
        {
            Name = "X Step",
            Type = SlotType.Float,
            ShaderParameterName = "x_step", Description = "Horizontal blur (1 = full radius, 0 = none)", Min = 0f, Max = 1f,
            Value = 0.0f
        };
        yStepParameter = new Parameter
        {
            Name = "Y Step",
            Type = SlotType.Float,
            ShaderParameterName = "y_step", Description = "Vertical blur (1 = full radius, 0 = none)", Min = 0f, Max = 1f,
            Value = 0.0f
        };
        Parameters = [originalTextureParemeter, blurSizeParameter, xStepParameter, yStepParameter];
        
        base._Ready();
        _shaderMaterial.SetShaderParameter("step", new Vector2(1, 0));
    }
}
