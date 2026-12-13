using Godot;
using System;
using System.Globalization;
using System.Linq;

/// <summary>A numeric setting with its own input port: typed into a field, or driven by a wire.</summary>
public sealed class NumberParam
{
	public string Name;           // label and save key
	public string Description;    // tooltip
	public float Default;
	public float? Min, Max;       // suggested range (tooltip only)
	public bool IsInteger;
	public string[] Options;      // a choice: an Integer input picks the option by index

	public float Value;
	public Variant Wired;         // Nil unless an input is connected
	internal LineEdit Field;
	internal OptionButton Choice;

	public bool IsWholeNumber => IsInteger || Options != null;
	public bool IsWired => Wired.VariantType is Variant.Type.Float or Variant.Type.Int;
	public float Effective => IsWired ? (float)Wired : Value;
	/// <summary>The chosen option (wired values wrap around the list).</summary>
	public int OptionIndex => Options == null ? 0 : Mathf.PosMod(Mathf.RoundToInt(Effective), Options.Length);
}

/// <summary>An output row: its label shows the live value, with a meter for 0-1 signals.</summary>
public readonly record struct OutputDef(string Label, SlotType Type, bool Normalized = false);

/// <summary>
/// Base for primitives made of output rows (top, right ports) and NumberParam rows (left ports,
/// in order, so input port N is Params[N]). Subclasses set the outputs in Compute each frame.
/// Handles wiring, tooltips, right-click inputs, live readouts and saving the typed values.
/// </summary>
public abstract partial class ParamPrimitive : GraphNode, IGraphNode, ISerializableNode, IDescribedInputs, INormalizedOutput
{
	protected abstract string NodeTitle { get; }
	protected abstract OutputDef[] Outputs { get; }
	protected abstract NumberParam[] Params { get; }

	protected Variant[] OutputValues;
	private Label[] outputLabels;
	private ProgressBar[] meters;

	protected static NumberParam Number(string name, float defaultValue, float? min, float? max, string description, bool integer = false) =>
		new() { Name = name, Default = defaultValue, Value = defaultValue, Min = min, Max = max, Description = description, IsInteger = integer };

	protected static NumberParam Choice(string name, string[] options, int defaultIndex, string description) =>
		new() { Name = name, Default = defaultIndex, Value = defaultIndex, Options = options, Description = description };

	/// <summary>Set OutputValues from the params (use Effective / OptionIndex) for this frame.</summary>
	protected abstract void Compute(float delta);

	/// <summary>Called after the user types a new value into a param's field.</summary>
	protected virtual void OnParamEdited(NumberParam p) { }

	/// <summary>Redraw a param's field (after changing its Value from code).</summary>
	protected static void Refresh(NumberParam p) => ShowParam(p);

	/// <summary>Rows between the outputs and the params (no ports), e.g. buttons.</summary>
	protected virtual void BuildExtraRows() { }

	private static string Format(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

	public override void _Ready()
	{
		Title = NodeTitle;
		OutputValues = new Variant[Outputs.Length];
		outputLabels = new Label[Outputs.Length];
		meters = new ProgressBar[Outputs.Length];
		for (int i = 0; i < Outputs.Length; i++)
		{
			var def = Outputs[i];
			var row = new HBoxContainer();
			if (def.Normalized)
			{
				meters[i] = new ProgressBar
				{
					MinValue = 0, MaxValue = 1, Step = 0.001, ShowPercentage = false,
					CustomMinimumSize = new Vector2(70, 10), SizeFlagsHorizontal = SizeFlags.ExpandFill,
					SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore,
				};
				row.AddChild(meters[i]);
			}
			outputLabels[i] = new Label { HorizontalAlignment = HorizontalAlignment.Right, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(90, 0) };
			row.AddChild(outputLabels[i]);
			AddChild(row);
			int slot = GetChildCount() - 1;
			SetSlotEnabledRight(slot, true);
			SetSlotTypeRight(slot, (int)def.Type);
			OutputValues[i] = def.Type == SlotType.Integer ? Variant.From(0) : Variant.From(0.0f);
		}
		BuildExtraRows();
		BuildParamRows();
		UpdateReadouts();
	}

	private readonly System.Collections.Generic.List<Control> paramRows = new();

	private void BuildParamRows()
	{
		foreach (var p in Params)
		{
			var row = ParamRow(p);
			AddChild(row);
			paramRows.Add(row);
			int slot = GetChildCount() - 1;
			SetSlotEnabledLeft(slot, true);
			SetSlotTypeLeft(slot, (int)(p.IsWholeNumber ? SlotType.Integer : SlotType.Float));
		}
	}

	/// <summary>
	/// Replace the param rows after Params changed (for nodes whose inputs vary). Wires into the
	/// node aren't touched: remap them with VisualsGraphEdit.RemapInputPorts.
	/// </summary>
	protected void RebuildParamRows()
	{
		if (!IsNodeReady()) return; // _Ready builds them
		// Clear every slot before removing any row: removing shifts the indices of the rest
		foreach (var row in paramRows) ClearSlot(row.GetIndex());
		foreach (var row in paramRows)
		{
			RemoveChild(row);
			row.QueueFree();
		}
		paramRows.Clear();
		BuildParamRows();
		ResetSize(); // shrink when inputs go away
	}

	private Control ParamRow(NumberParam p)
	{
		var row = new HBoxContainer();
		row.AddChild(new Label { Text = p.Name, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(90, 0) });
		if (p.Options != null)
		{
			p.Choice = new OptionButton { CustomMinimumSize = new Vector2(96, 0) };
			foreach (var option in p.Options) p.Choice.AddItem(option);
			p.Choice.Selected = p.OptionIndex;
			p.Choice.ItemSelected += index => p.Value = index;
			row.AddChild(p.Choice);
		}
		else
		{
			p.Field = new LineEdit { CustomMinimumSize = new Vector2(64, 0), Alignment = HorizontalAlignment.Center, SelectAllOnFocus = true };
			void Commit()
			{
				if (!p.IsWired && float.TryParse(p.Field.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v))
					p.Value = p.IsInteger ? Mathf.Round(v) : v;
				ShowParam(p);
				OnParamEdited(p);
			}
			p.Field.TextSubmitted += _ => Commit();
			p.Field.FocusExited += Commit;
			row.AddChild(p.Field);
		}
		ShowParam(p);
		return row;
	}

	/// <summary>Show a param's effective value (the wire's while wired, which also locks the control).</summary>
	private static void ShowParam(NumberParam p)
	{
		if (p.Choice != null)
		{
			if (p.Choice.Selected != p.OptionIndex) p.Choice.Selected = p.OptionIndex;
			p.Choice.Disabled = p.IsWired;
			return;
		}
		if (p.Field == null) return;
		string text = Format(p.Effective);
		if (p.Field.Text != text && !p.Field.HasFocus()) p.Field.Text = text;
		p.Field.Editable = !p.IsWired;
	}

	public override void _Process(double delta)
	{
		if (Engine.IsEditorHint() || OutputValues == null) return;
		Compute((float)delta);
		UpdateReadouts();
	}

	private void UpdateReadouts()
	{
		for (int i = 0; i < Outputs.Length; i++)
		{
			var value = OutputValues[i];
			string text = value.VariantType == Variant.Type.Int ? ((int)value).ToString() : Format((float)value);
			outputLabels[i].Text = $"{Outputs[i].Label}  {text}";
			if (meters[i] != null) meters[i].Value = (float)value;
		}
	}

	public Variant GetOutputData(int outputSlot) =>
		OutputValues != null && outputSlot >= 0 && outputSlot < OutputValues.Length ? OutputValues[outputSlot] : default;

	public void SetInputData(int inputSlot, Variant data)
	{
		if (inputSlot < 0 || inputSlot >= Params.Length) return;
		var p = Params[inputSlot];
		bool was = p.IsWired;
		p.Wired = data.VariantType is Variant.Type.Float or Variant.Type.Int ? data : default;
		if (p.IsWired || was) ShowParam(p);
	}

	public bool IsNormalizedOutput(int port) => port >= 0 && port < Outputs.Length && Outputs[port].Normalized;

	public InputInfo DescribeInput(int port)
	{
		if (port < 0 || port >= Params.Length) return InputInfo.None;
		var p = Params[port];
		if (p.Options != null)
			return new InputInfo(p.Description + "\n" + string.Join(", ", p.Options.Select((o, i) => $"{i} {o}")), 0, p.Options.Length - 1);
		return new InputInfo(p.Description, p.Min, p.Max);
	}

	public Variant GetCurrentInputValue(int port)
	{
		if (port < 0 || port >= Params.Length) return default;
		var p = Params[port];
		return p.IsWholeNumber ? Variant.From(Mathf.RoundToInt(p.Effective)) : Variant.From(p.Effective);
	}

	public virtual Godot.Collections.Dictionary Save()
	{
		var data = new Godot.Collections.Dictionary();
		foreach (var p in Params) data[p.Name] = p.Value;
		return data;
	}

	public virtual void Load(Godot.Collections.Dictionary data)
	{
		foreach (var p in Params)
		{
			if (!data.ContainsKey(p.Name)) continue;
			p.Value = (float)data[p.Name];
			ShowParam(p);
		}
	}
}
