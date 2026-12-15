using Godot;
using System;
using System.Linq;

public partial class BwSpiral : ShaderNode
{
    private Parameter gapSizeParameter;
    private Parameter spiralCountParameter;
    private Parameter rotationDegreesParameter;
    private Parameter texture0Parameter;
    private Parameter texture1Parameter;

    private float defaultRotationSpeed = 30.0f;
    private float rotationSpeed;

    public override void _Ready()
    {
        gapSizeParameter = new Parameter
        {
            Name = "Gap Size",
            Type = SlotType.Float,
            ShaderParameterName = "gap_size", Description = "Width of each spiral band, in pixels", Min = 10f, Max = 400f,
            Value = 70.0f + (GD.Randi() % 20) * 5.0f
        };
        spiralCountParameter = new Parameter
        {
            Name = "Spiral Count",
            Type = SlotType.Float,
            ShaderParameterName = "spiral_count", Description = "Number of spiral arms", Min = 1f, Max = 8f,
            Value = 3.0f + (GD.Randi() % 2)
        };
        rotationDegreesParameter = new Parameter
        {
            Name = "Rotation Degrees",
            Type = SlotType.Float,
            ShaderParameterName = "rotation_degrees", Description = "Spiral rotation in degrees (spins on its own unless wired)", Min = 0f, Max = 360f,
            Value = 0.0f
        };
        texture0Parameter = new Parameter
        {
            Name = "Texture 0",
            Type = SlotType.Texture,
            ShaderParameterName = "texture0", Description = "Fills the dark bands (black if unwired)"
        };
        texture1Parameter = new Parameter
        {
            Name = "Texture 1",
            Type = SlotType.Texture,
            ShaderParameterName = "texture1", Description = "Fills the light bands (white if unwired)"
        };
        Parameters = [gapSizeParameter, spiralCountParameter, rotationDegreesParameter, texture0Parameter, texture1Parameter, new Parameter { Name = "Blend Space", Type = SlotType.Integer, ShaderParameterName = "blend_space", Description = "How colours blend: 0 OKLab (even), 1 HSV (round the hue wheel), 2 RGB (straight mix, the old look)", Min = 0f, Max = 2f, Value = 0 }];
        
        // Randomize rotation speed between -1.0x and 1.0x the default
        rotationSpeed = defaultRotationSpeed * (GD.Randf() * 2.0f - 1.0f);
        
        base._Ready();
    }

    public override Godot.Collections.Dictionary Save()
    {
        var data = base.Save();
        data["rotation_speed"] = rotationSpeed;
        return data;
    }

    public override void Load(Godot.Collections.Dictionary data)
    {
        base.Load(data);
        if (data.ContainsKey("rotation_speed")) rotationSpeed = (float)data["rotation_speed"];
    }

    public override void _Process(double delta)
    {
        if (!rotationDegreesParameter.Updated){
            rotationDegreesParameter.Value = (float)(((float)rotationDegreesParameter.Value + (float)delta * rotationSpeed) % 360.0f);
            rotationDegreesParameter.Updated = true;
        }
        base._Process(delta);
    }
}
