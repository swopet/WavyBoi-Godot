using Godot;
using System;


public class Parameter
{
	public string Name;
	public SlotType Type;
	public string ShaderParameterName;

	public Variant Value = default; // The value of the parameter, which can be of various types depending on the SlotType
	public bool Updated = false; // Flag to track if the parameter has been updated since the last shader parameter update

	// Tooltip: what the input does, and (numeric inputs) the suggested range
	public string Description;
	public float? Min;
	public float? Max;

    public Parameter()
    {
    }

}

[Tool]
public partial class ShaderNode : GraphNode, IGraphNode, IResolutionDependent, ISerializableNode, IDescribedInputs
{
	private NodePath _previewPanelPath;
	[Export] public NodePath PreviewPanelPath
	{
		get => _previewPanelPath;
		set => _previewPanelPath = value;
	}
	
	private Shader _shader;
	
	[Export] public Shader Shader
	{
		get => _shader;
        set {
            _shader = value;
            OnShaderChanged();
		}
	}
	private Parameter[] _parameters = [];
	public Parameter[] Parameters
	{
		get => _parameters;
		set => _parameters = value;
	}
	protected ShaderMaterial _shaderMaterial = null;

	// Optional clock for animated shaders: AutoTime advances by delta x AutoTimeSpeed each frame
	// unless something is wired into it (e.g. a Time node), in which case the wire wins.
	protected Parameter AutoTime;
	protected Parameter AutoTimeSpeed;
	// Called when the node enters the scene tree for the first time.
	public override void _Ready()
	{
		UpdateShaderMaterial();
		UpdateParameterSlots();
	}

	private void OnShaderChanged()
	{
		// The setter runs during scene instantiation, before the preview panel exists; _Ready handles that case
		if (!IsNodeReady()) return;
		UpdateShaderMaterial();
	}

	/// <summary>
	/// Whether this node's image is used elsewhere (its output is wired). Godot's default only redraws a
	/// viewport while something on screen shows it, so a node scrolled out of view or with its
	/// preview hidden would stop updating, or update every other frame, for whatever it feeds.
	/// Wired nodes (and every node while rendering) redraw each frame; unwired ones only when seen.
	/// </summary>
	public void SetOutputUsed(bool used)
	{
		var mode = used || RenderMode.Active ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.WhenVisible;
		var viewport = GetPreviewSubViewport();
		if (viewport.RenderTargetUpdateMode != mode) viewport.RenderTargetUpdateMode = mode;
	}

	private SubViewport GetPreviewSubViewport()
	{
		return GetNode<PanelContainer>(PreviewPanelPath).GetChild(0).GetChild(0) as SubViewport;
	}

	public virtual void SetResolution(Vector2I resolution)
	{
		GetPreviewSubViewport().Size = resolution;
		_shaderMaterial?.SetShaderParameter("viewport_size", resolution);
	}

	private void OnShowHideButtonToggled(bool state)
	{
		(GetNode<PanelContainer>(PreviewPanelPath).GetChild(0) as TextureRect).Visible = state;
	}

	private void UpdateShaderMaterial()
	{
		_shaderMaterial = new ShaderMaterial
        {
            Shader = _shader
        };
		var colorRect = GetNode<PanelContainer>(PreviewPanelPath).GetChild(0).GetChild(0).GetChild(0) as ColorRect;
		colorRect.Material = _shaderMaterial;
		if (_shaderMaterial.Shader == null) return;
		_shaderMaterial.SetShaderParameter("viewport_size", GetPreviewSubViewport().Size);
	}

	private void UpdateParameterSlots()
	{
		if (Parameters == null) return;
		while (GetChildCount() > 1) // Remove existing slots, keep the first child which is the preview panel
		{
			var child = GetChild(1);
			RemoveChild(child); // QueueFree alone doesn't change the child count, so this loop would never end
			child.QueueFree();
		}
		SetSlotEnabledRight(0, true);
		SetSlotTypeRight(0, (int)SlotType.Texture); // Set the preview panel slot to be a texture slot
		for (int i = 0; i < Parameters.Length; i++)
		{
			var hbox = new HBoxContainer();
			hbox.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
			AddChild(hbox);
			hbox.AddChild(new Label { Text = Parameters[i].Name }, true);
			var param = Parameters[i];
			SetSlotEnabledLeft(i+1, true);
			SetSlotTypeLeft(i+1, (int)param.Type);
		}
	}

	/// <summary>Current value of the parameter on an input port (Nil if unset).</summary>
	public Variant GetParameterValue(int inputPort) =>
		Parameters != null && inputPort >= 0 && inputPort < Parameters.Length ? Parameters[inputPort].Value : default;

	public virtual InputInfo DescribeInput(int port) =>
		Parameters != null && port >= 0 && port < Parameters.Length
			? new InputInfo(Parameters[port].Description, Parameters[port].Min, Parameters[port].Max)
			: InputInfo.None;

	public Variant GetCurrentInputValue(int port) => GetParameterValue(port);

	public Parameter[] GetParameters()
	{
		return Parameters;
	}

	// Called every frame. 'delta' is the elapsed time since the previous frame.
	public override void _Process(double delta)
	{
		if (Engine.IsEditorHint()) return; // Don't update shader parameters in the editor, only at runtime
		if (AutoTime != null && !AutoTime.Updated)
		{
			float speed = AutoTimeSpeed?.Value.VariantType == Variant.Type.Float ? (float)AutoTimeSpeed.Value : 1.0f;
			AutoTime.Value = (float)AutoTime.Value + (float)delta * speed;
		}
		if (_shaderMaterial != null && Parameters != null)
		{
			
			for (int i = 0; i < Parameters.Length; i++)
			{
				var param = Parameters[i];
				if (param.ShaderParameterName == "") continue; // Skip parameters that aren't linked to a shader parameter
				switch (param.Type)
				{
					case SlotType.Integer:
						_shaderMaterial.SetShaderParameter(param.ShaderParameterName, (int)param.Value);
						break;
					case SlotType.Float:
						_shaderMaterial.SetShaderParameter(param.ShaderParameterName, (float)param.Value);
						break;
					case SlotType.Texture:
						if (param.Value.VariantType == Variant.Type.Nil || param.Updated == false)
						{
							_shaderMaterial.SetShaderParameter("use_" + param.ShaderParameterName, false);
						}
						else
						{
							_shaderMaterial.SetShaderParameter(param.ShaderParameterName, (Texture)param.Value);
							_shaderMaterial.SetShaderParameter("use_" + param.ShaderParameterName, true);
						}
						break;
					case SlotType.Color:
						_shaderMaterial.SetShaderParameter(param.ShaderParameterName, (Color)param.Value);
						break;
				}
				Parameters[i].Updated = false; // Reset the updated flag after applying the parameter to the shader
			}
		}
	}

	public virtual Godot.Collections.Dictionary Save()
	{
		// Textures come from connections, so only the directly-set values are saved
		var values = new Godot.Collections.Dictionary();
		foreach (var param in Parameters)
		{
			if (param.Value.VariantType == Variant.Type.Nil) continue;
			switch (param.Type)
			{
				case SlotType.Integer: values[param.Name] = (int)param.Value; break;
				case SlotType.Float: values[param.Name] = (float)param.Value; break;
				case SlotType.Color: values[param.Name] = GraphIO.ToArray((Color)param.Value); break;
			}
		}
		return new Godot.Collections.Dictionary
		{
			["parameters"] = values,
			["preview_visible"] = (GetNode<PanelContainer>(PreviewPanelPath).GetChild(0) as TextureRect).Visible,
		};
	}

	/// <summary>
	/// For a save made before this shader's inputs changed: old input port -> new port (-1 drops
	/// the wire). Null when the save already has the current inputs. Set by Load.
	/// </summary>
	public int[] LegacyInputPorts { get; private set; }

	/// <summary>Override to recognise an older save from its saved values and give its port map.</summary>
	protected virtual int[] GetLegacyInputPorts(Godot.Collections.Dictionary values) => null;

	/// <summary>Where a saved wire into input port <paramref name="port"/> goes now (-1 = nowhere).</summary>
	public int MapSavedInputPort(int port) =>
		LegacyInputPorts == null ? port : port < LegacyInputPorts.Length ? LegacyInputPorts[port] : -1;

	public virtual void Load(Godot.Collections.Dictionary data)
	{
		var values = (Godot.Collections.Dictionary)data["parameters"];
		LegacyInputPorts = GetLegacyInputPorts(values);
		foreach (var param in Parameters)
		{
			// Saved before colour blends defaulted to OKLab: keep the plain RGB look it was made with
			if (param.Name == "Blend Space" && !values.ContainsKey(param.Name)) { param.Value = 2; continue; }
			if (!values.ContainsKey(param.Name)) continue;
			switch (param.Type)
			{
				case SlotType.Integer: param.Value = (int)values[param.Name]; break;
				case SlotType.Float: param.Value = (float)values[param.Name]; break;
				case SlotType.Color: param.Value = GraphIO.ToColor(values[param.Name]); break;
			}
		}
		if (data.ContainsKey("preview_visible"))
		{
			bool visible = (bool)data["preview_visible"];
			GetNode<PanelContainer>(PreviewPanelPath).GetNode<CheckButton>("ShowHideButton").ButtonPressed = visible;
			OnShowHideButtonToggled(visible);
		}
	}

    Variant IGraphNode.GetOutputData(int outputSlot)
    {
        if (outputSlot == 0)
		{
			return GetPreviewSubViewport().GetTexture();
		}
		return default;
    }

    void IGraphNode.SetInputData(int inputSlot, Variant data)
    {
		if ( inputSlot >= Parameters.Length) return; // Invalid slot index
		var param = Parameters[inputSlot];
		switch (param.Type)
		{
			case SlotType.Integer:
				if (data.VariantType == Variant.Type.Int)				{
					Parameters[inputSlot].Value = (int)data;
					Parameters[inputSlot].Updated = true;
				}
				break;
			case SlotType.Float:
				if (data.VariantType == Variant.Type.Float)				{
					Parameters[inputSlot].Value = (float)data;
					Parameters[inputSlot].Updated = true;
				}
				break;
			case SlotType.Texture:
				if (data.VariantType == Variant.Type.Object && (GodotObject)data is Texture texture)
				{
					Parameters[inputSlot].Value = texture;
					Parameters[inputSlot].Updated = true;
				}
				break;
			case SlotType.Color:
				if (data.VariantType == Variant.Type.Color)
				{
					Parameters[inputSlot].Value = (Color)data;
					Parameters[inputSlot].Updated = true;
				}
				break;
		}
    }
}
