using Godot;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// Multiplexer: passes one of its inputs through, picked by Select (0 = the first). Works for
/// any one Type (Float, Integer, Color or Texture), e.g. switching between videos or scenes.
/// With Wrap on, Select counts round the inputs (wire an Onset or Beat Clock count in to cycle
/// through them); off, it stops at the first and last.
/// </summary>
public partial class MuxNode : GraphNode, IGraphNode, ISerializableNode, IDescribedInputs
{
	public static readonly SlotType[] Types = [SlotType.Float, SlotType.Integer, SlotType.Color, SlotType.Texture];
	public const int MinInputs = 2, MaxInputs = 16;

	private SlotType type = SlotType.Texture;
	private int inputCount = 4;
	private int manualSelect;
	private bool wrap = true;
	private Variant wiredSelect;
	private readonly List<Variant> inputs = new();

	private SpinBox selectSpin;
	private OptionButton typeButton;
	private SpinBox countSpin;
	private CheckBox wrapCheck;
	private readonly List<Label> inputLabels = new();
	private HBoxContainer settingsRow;

	public SlotType Type => type;
	public int InputCount => inputCount;

	/// <summary>The input passed through this frame (0-based).</summary>
	public int Selected
	{
		get
		{
			int select = wiredSelect.VariantType is Variant.Type.Int or Variant.Type.Float
				? Mathf.FloorToInt((float)wiredSelect)
				: manualSelect;
			return wrap ? Mathf.PosMod(select, inputCount) : Mathf.Clamp(select, 0, inputCount - 1);
		}
	}

	public override void _Ready()
	{
		Title = "Mux";
		var selectRow = new HBoxContainer();
		selectRow.AddChild(new Label { Text = "Select" });
		selectSpin = new SpinBox { MinValue = -1000, MaxValue = 1000, Step = 1, Rounded = true, AllowGreater = true, AllowLesser = true, TooltipText = "Which input to pass through, counting from 0 (wire an Integer in to switch live)" };
		selectSpin.ValueChanged += value => manualSelect = (int)value;
		selectRow.AddChild(selectSpin);
		AddChild(selectRow);

		settingsRow = new HBoxContainer();
		typeButton = new OptionButton { TooltipText = "What the inputs and output carry (changing it removes the wires)" };
		foreach (var t in Types) typeButton.AddItem(t.ToString());
		typeButton.ItemSelected += index => SetType(Types[index]);
		countSpin = new SpinBox { MinValue = MinInputs, MaxValue = MaxInputs, Step = 1, Rounded = true, TooltipText = "Number of inputs" };
		countSpin.ValueChanged += value => SetInputCount((int)value);
		wrapCheck = new CheckBox { Text = "Wrap", ButtonPressed = wrap, TooltipText = "Select counts round the inputs (on) or stops at the first and last (off)" };
		wrapCheck.Toggled += on => wrap = on;
		settingsRow.AddChild(typeButton);
		settingsRow.AddChild(countSpin);
		settingsRow.AddChild(wrapCheck);
		AddChild(settingsRow);
		BuildRows();
	}

	/// <summary>Rows: Select (with the output), one per input, then the settings row (no slots).</summary>
	private void BuildRows()
	{
		// Clear every slot before the rows move, so none is left on the wrong row
		ClearAllSlots();
		foreach (var label in inputLabels) { RemoveChild(label); label.QueueFree(); }
		inputLabels.Clear();
		while (inputs.Count < inputCount) inputs.Add(default);
		if (inputs.Count > inputCount) inputs.RemoveRange(inputCount, inputs.Count - inputCount);

		for (int i = 0; i < inputCount; i++)
		{
			var label = new Label { Text = $"Input {i}", MouseFilter = Control.MouseFilterEnum.Pass };
			AddChild(label);
			MoveChild(label, 1 + i);
			inputLabels.Add(label);
		}
		MoveChild(settingsRow, GetChildCount() - 1);

		SetSlot(0, true, (int)SlotType.Integer, Colors.White, true, (int)type, Colors.White);
		for (int i = 0; i < inputCount; i++)
			SetSlot(1 + i, true, (int)type, Colors.White, false, 0, Colors.White);

		typeButton.Select(System.Array.IndexOf(Types, type));
		countSpin.SetValueNoSignal(inputCount);
		ResetSize();
	}

	public void SetType(SlotType newType)
	{
		if (newType == type) return;
		type = newType;
		// Wires of the old type no longer fit: keep only Select's
		var graph = GetParent() as VisualsGraphEdit;
		graph?.RemapInputPorts(Name, port => port == 0 ? 0 : -1);
		graph?.DisconnectOutputs(Name);
		for (int i = 0; i < inputs.Count; i++) inputs[i] = default;
		BuildRows();
	}

	public void SetInputCount(int count)
	{
		count = Mathf.Clamp(count, MinInputs, MaxInputs);
		if (count == inputCount) return;
		inputCount = count;
		// Inputs past the new count lose their wires
		(GetParent() as VisualsGraphEdit)?.RemapInputPorts(Name, port => port <= inputCount ? port : -1);
		BuildRows();
	}

	public override void _Process(double delta)
	{
		if (Engine.IsEditorHint() || selectSpin == null) return;
		bool wired = wiredSelect.VariantType is Variant.Type.Int or Variant.Type.Float;
		selectSpin.Editable = !wired;
		if (wired) selectSpin.SetValueNoSignal(Mathf.FloorToInt((float)wiredSelect));
		int selected = Selected;
		for (int i = 0; i < inputLabels.Count; i++)
			inputLabels[i].Text = (i == selected ? "▶ " : "") + $"Input {i}";
	}

	public Variant GetOutputData(int outputSlot) => outputSlot == 0 && inputs.Count > 0 ? inputs[Selected] : default;

	public void SetInputData(int inputSlot, Variant data)
	{
		if (inputSlot == 0) wiredSelect = data;
		else if (inputSlot - 1 < inputs.Count) inputs[inputSlot - 1] = data;
	}

	public InputInfo DescribeInput(int port) => port == 0
		? new InputInfo("Which input to pass through, counting from 0")
		: new InputInfo($"Passed through while Select is {port - 1}");

	public Variant GetCurrentInputValue(int port) => port == 0 ? Variant.From(manualSelect) : default;

	public Godot.Collections.Dictionary Save() => new()
	{
		["type"] = type.ToString(),
		["inputs"] = inputCount,
		["select"] = manualSelect,
		["wrap"] = wrap,
	};

	public void Load(Godot.Collections.Dictionary data)
	{
		if (data.ContainsKey("type") && System.Enum.TryParse((string)data["type"], out SlotType t) && System.Array.IndexOf(Types, t) >= 0) type = t;
		if (data.ContainsKey("inputs")) inputCount = Mathf.Clamp(Mathf.RoundToInt((float)data["inputs"]), MinInputs, MaxInputs);
		if (data.ContainsKey("select")) manualSelect = Mathf.RoundToInt((float)data["select"]);
		if (data.ContainsKey("wrap")) wrap = (bool)data["wrap"];
		selectSpin.SetValueNoSignal(manualSelect);
		wrapCheck.SetPressedNoSignal(wrap);
		BuildRows();
	}
}
