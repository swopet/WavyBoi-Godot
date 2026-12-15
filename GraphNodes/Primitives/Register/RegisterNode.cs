using Godot;
using System.Globalization;

/// <summary>
/// Holds a value for one frame: outputs what its input was on the previous frame. That makes
/// loops possible (wire a node's output back into its own input through a Register), e.g. a
/// counter (Add with the Register's output plus 1) or a smoother. Wiring a loop without one
/// inserts one automatically. Float, Integer or Color; textures use a Frame Buffer.
/// Reset sets the output back to Start.
/// </summary>
public partial class RegisterNode : GraphNode, IGraphNode, ISerializableNode, IDescribedInputs, IFeedbackNode
{
	public static readonly SlotType[] Types = [SlotType.Float, SlotType.Integer, SlotType.Color];

	private SlotType type = SlotType.Float;
	private float start;
	private Variant output;
	private bool resetPending;

	private Label valueLabel;
	private OptionButton typeButton;
	private Label startLabel;
	private LineEdit startEdit;

	public SlotType Type => type;
	public float Start => start;

	public override void _Ready()
	{
		Title = "Register";
		// After every other node has computed this frame, so a loop through it takes one frame
		ProcessPriority = 1000;

		var valueRow = new HBoxContainer();
		valueRow.AddChild(new Label { Text = "Last frame" });
		valueLabel = new Label { HorizontalAlignment = HorizontalAlignment.Right, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(70, 0) };
		valueRow.AddChild(valueLabel);
		AddChild(valueRow);

		var settingsRow = new HBoxContainer();
		typeButton = new OptionButton { TooltipText = "What it holds (changing it removes the wires)" };
		foreach (var t in Types) typeButton.AddItem(t.ToString());
		typeButton.ItemSelected += index => SetType(Types[index]);
		startLabel = new Label { Text = "Start" };
		startEdit = new LineEdit { CustomMinimumSize = new Vector2(56, 0), Alignment = HorizontalAlignment.Center, TooltipText = "The value it starts from and Reset returns to" };
		startEdit.TextSubmitted += _ => CommitStart();
		startEdit.FocusExited += CommitStart;
		var resetButton = new Button { Text = "Reset", TooltipText = "Set the output back to Start" };
		resetButton.Pressed += Reset;
		settingsRow.AddChild(typeButton);
		settingsRow.AddChild(startLabel);
		settingsRow.AddChild(startEdit);
		settingsRow.AddChild(resetButton);
		AddChild(settingsRow);
		ApplyType();
		output = StartValue();
	}

	private void ApplyType()
	{
		ClearAllSlots();
		SetSlot(0, true, (int)type, Colors.White, true, (int)type, Colors.White);
		typeButton.Select(System.Array.IndexOf(Types, type));
		// Colors start black: no Start field (hidden inside the row, so slots don't move)
		startLabel.Visible = startEdit.Visible = type != SlotType.Color;
		startEdit.Text = start.ToString("0.###", CultureInfo.InvariantCulture);
		ResetSize();
	}

	private Variant StartValue() => type switch
	{
		SlotType.Integer => Variant.From(Mathf.RoundToInt(start)),
		SlotType.Color => Variant.From(Colors.Black),
		_ => Variant.From(start),
	};

	private void CommitStart()
	{
		if (float.TryParse(startEdit.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value)) start = value;
		startEdit.Text = start.ToString("0.###", CultureInfo.InvariantCulture);
	}

	public void SetType(SlotType newType)
	{
		if (newType == type || System.Array.IndexOf(Types, newType) < 0) return;
		type = newType;
		var graph = GetParent() as VisualsGraphEdit;
		graph?.RemapInputPorts(Name, _ => -1);
		graph?.DisconnectOutputs(Name);
		ApplyType();
		output = StartValue();
	}

	/// <summary>Output Start from the next frame on (until the input changes it again).</summary>
	public void Reset()
	{
		output = StartValue();
		resetPending = true;
	}

	/// <summary>Converts an incoming value to this register's type (Nil if it doesn't fit).</summary>
	private Variant Convert(Variant value) => type switch
	{
		SlotType.Float when value.VariantType is Variant.Type.Float or Variant.Type.Int => Variant.From((float)value),
		SlotType.Integer when value.VariantType is Variant.Type.Float or Variant.Type.Int => Variant.From(Mathf.RoundToInt((float)value)),
		SlotType.Color when value.VariantType == Variant.Type.Color => value,
		_ => default,
	};

	public override void _Process(double delta)
	{
		if (Engine.IsEditorHint() || valueLabel == null) return;
		// Pull the input's value as of the end of this frame (nodes compute after values are passed
		// along, so taking it from the wire would lag a frame more)
		if (resetPending) resetPending = false;
		else if ((GetParent() as VisualsGraphEdit)?.SourceValue(Name, 0) is Variant incoming)
		{
			var converted = Convert(incoming);
			if (converted.VariantType != Variant.Type.Nil) output = converted;
		}
		valueLabel.Text = output.VariantType switch
		{
			Variant.Type.Float => ((float)output).ToString("0.###", CultureInfo.InvariantCulture),
			Variant.Type.Int => ((int)output).ToString(CultureInfo.InvariantCulture),
			Variant.Type.Color => "#" + ((Color)output).ToHtml(false),
			_ => "",
		};
	}

	public Variant GetOutputData(int outputSlot) => outputSlot == 0 ? output : default;

	// Read in _Process instead (see there)
	public void SetInputData(int inputSlot, Variant data) { }

	public InputInfo DescribeInput(int port) =>
		port == 0 ? new InputInfo("Comes out one frame later (wire a node's output back into it for a loop)") : InputInfo.None;

	public Godot.Collections.Dictionary Save() => new() { ["type"] = type.ToString(), ["start"] = start };

	public void Load(Godot.Collections.Dictionary data)
	{
		if (data.ContainsKey("type") && System.Enum.TryParse((string)data["type"], out SlotType t) && System.Array.IndexOf(Types, t) >= 0) type = t;
		if (data.ContainsKey("start")) start = (float)data["start"];
		ApplyType();
		output = StartValue();
	}
}
