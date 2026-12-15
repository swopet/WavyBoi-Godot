using Godot;
using System;
using System.Linq;

public partial class BwGrid : ShaderNode
{
    private Parameter cellSizeParameter;
    private Parameter cellRotationDegreesParameter;
    private Parameter texture0Parameter;
    private Parameter texture1Parameter;

    private float defaultRotationSpeed = 15.0f;
    private float rotationSpeed;

    public override void _Ready()
    {
        cellSizeParameter = new Parameter
        {
            Name = "Cell Size",
            Type = SlotType.Float,
            ShaderParameterName = "cell_size", Description = "Checker square size, in pixels", Min = 10f, Max = 400f,
            Value = 70.0f + (GD.Randi() % 20) * 5.0f
        };
        cellRotationDegreesParameter = new Parameter
        {
            Name = "Cell Rotation Degrees",
            Type = SlotType.Float,
            ShaderParameterName = "cell_rotation_degrees", Description = "Grid rotation in degrees (spins on its own unless wired)", Min = 0f, Max = 360f,
            Value = 0.0f
        };
        texture0Parameter = new Parameter
        {
            Name = "Texture 0",
            Type = SlotType.Texture,
            ShaderParameterName = "texture0", Description = "Fills the dark squares (black if unwired)"
        };
        texture1Parameter = new Parameter
        {
            Name = "Texture 1",
            Type = SlotType.Texture,
            ShaderParameterName = "texture1", Description = "Fills the light squares (white if unwired)"
        };
        Parameters = [cellSizeParameter, cellRotationDegreesParameter, texture0Parameter, texture1Parameter, new Parameter { Name = "Blend Space", Type = SlotType.Integer, ShaderParameterName = "blend_space", Description = "How colours blend: 0 OKLab (even), 1 HSV (round the hue wheel), 2 RGB (straight mix, the old look)", Min = 0f, Max = 2f, Value = 0 }];
        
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
        if (!cellRotationDegreesParameter.Updated){
            cellRotationDegreesParameter.Value = (float)(((float)cellRotationDegreesParameter.Value + (float)delta * rotationSpeed) % 360.0f);
            cellRotationDegreesParameter.Updated = true;
        }
        base._Process(delta);
    }
}
