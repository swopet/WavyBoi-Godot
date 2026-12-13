using Godot;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>
/// Evaluates a Godot Expression each frame, e.g. "sin(t * TAU) * amount + 0.5". Every variable in
/// the expression becomes a numeric input (typed, or wired). Built-in functions (sin, lerp, clamp,
/// pow, ...) and constants (PI, TAU) are available. A new expression only replaces the inputs once
/// it parses and evaluates to a number; until then the last good one keeps running.
/// </summary>
public partial class FormulaNode : ParamPrimitive
{
	public const string DefaultExpression = "a + b";

	// Identifiers that aren't variables
	private static readonly HashSet<string> Reserved = new()
	{
		"PI", "TAU", "INF", "NAN", "true", "false", "null", "self", "and", "or", "not", "in",
	};

	private string expressionText = DefaultExpression;
	private Expression expression;
	private NumberParam[] parameters = [];
	private readonly Godot.Collections.Array inputValues = new();
	private LineEdit expressionField;
	private Label errorLabel;
	private string runtimeError;

	protected override string NodeTitle => "Formula";
	protected override OutputDef[] Outputs { get; } =
	[
		new("Result", SlotType.Float),
		new("Integer", SlotType.Integer),
	];
	protected override NumberParam[] Params => parameters;

	public string ExpressionText => expressionText;
	/// <summary>Why the last edit was refused, or the expression's runtime error (null if fine).</summary>
	public string Error => errorLabel?.Visible == true ? errorLabel.Text : null;

	public FormulaNode()
	{
		TryCompile(DefaultExpression, out var compiled, out var names, out _);
		Apply(DefaultExpression, compiled, names);
	}

	/// <summary>Variables in order of first use: identifiers that aren't calls, members or constants.</summary>
	public static List<string> FindVariables(string text)
	{
		// Leave string literals out
		string code = Regex.Replace(text, "\"(?:[^\"\\\\]|\\\\.)*\"|'(?:[^'\\\\]|\\\\.)*'", "\"\"");
		var names = new List<string>();
		foreach (Match m in Regex.Matches(code, @"(?<![\w.])[A-Za-z_]\w*(?!\w)(?!\s*[.(])"))
		{
			if (!Reserved.Contains(m.Value) && !names.Contains(m.Value)) names.Add(m.Value);
		}
		return names;
	}

	/// <summary>Parse and test-run (every variable 0); false with the reason if it isn't usable.</summary>
	public static bool TryCompile(string text, out Expression compiled, out List<string> names, out string error)
	{
		compiled = new Expression();
		names = FindVariables(text);
		error = null;
		if (string.IsNullOrWhiteSpace(text)) { error = "Empty formula"; return false; }
		if (compiled.Parse(text, names.ToArray()) != Godot.Error.Ok) { error = compiled.GetErrorText(); return false; }
		var zeros = new Godot.Collections.Array();
		foreach (var _ in names) zeros.Add(0.0);
		Variant result = compiled.Execute(zeros, null, false);
		if (compiled.HasExecuteFailed()) { error = Explain(compiled.GetErrorText()); return false; }
		if (!IsNumber(result)) { error = $"Result is {result.VariantType}, not a number"; return false; }
		return true;
	}

	// Calling something that isn't a built-in reads as a method on a missing "self"
	private static string Explain(string error) =>
		error.Contains("instance is null") ? "Unknown function (only Godot's built-in functions work)" : error;

	private static bool IsNumber(Variant v) => v.VariantType is Variant.Type.Float or Variant.Type.Int or Variant.Type.Bool;

	private static float ToFloat(Variant v) => v.VariantType == Variant.Type.Bool ? ((bool)v ? 1.0f : 0.0f) : (float)v;

	/// <summary>Switch to a new expression; false (and nothing changes) if it doesn't evaluate.</summary>
	public bool SetExpression(string text)
	{
		text = text.Trim();
		if (!TryCompile(text, out var compiled, out var names, out string error))
		{
			ShowError(error);
			return false;
		}
		var oldNames = parameters.Select(p => p.Name).ToList();
		Apply(text, compiled, names);
		if (IsNodeReady())
		{
			RebuildParamRows();
			// Wires follow their variable by name; wires into removed variables go
			(GetParent() as VisualsGraphEdit)?.RemapInputPorts(Name, old => old < oldNames.Count ? names.IndexOf(oldNames[old]) : -1);
		}
		ShowError(null);
		return true;
	}

	private void Apply(string text, Expression compiled, List<string> names)
	{
		// Keep typed values of variables that stay
		var oldValues = parameters.ToDictionary(p => p.Name, p => p.Value);
		expressionText = text;
		expression = compiled;
		parameters = names.Select(name =>
		{
			var p = Number(name, 0.0f, null, null, $"Value of {name} in the formula");
			if (oldValues.TryGetValue(name, out float v)) p.Value = v;
			return p;
		}).ToArray();
		inputValues.Resize(names.Count);
		if (expressionField != null && expressionField.Text != text) expressionField.Text = text;
	}

	private void ShowError(string error)
	{
		if (errorLabel == null) return;
		errorLabel.Visible = error != null;
		errorLabel.Text = error ?? "";
		ResetSize();
	}

	protected override void BuildExtraRows()
	{
		expressionField = new LineEdit
		{
			Text = expressionText,
			CustomMinimumSize = new Vector2(200, 0),
			TooltipText = "Godot expression: variables become inputs; sin, cos, lerp, clamp, pow, abs, PI, TAU, ... work",
		};
		expressionField.TextSubmitted += text => Commit();
		expressionField.FocusExited += Commit;
		// One child for both: GraphNode skips hidden children when numbering slots, so a hidden
		// error label of its own would shift every input port below it
		var box = new VBoxContainer();
		box.AddChild(expressionField);
		AddChild(box);
		errorLabel = new Label
		{
			Visible = false,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			CustomMinimumSize = new Vector2(200, 0),
			Modulate = new Color(1.0f, 0.45f, 0.45f),
		};
		box.AddChild(errorLabel);
	}

	private void Commit()
	{
		if (expressionField.Text.Trim() == expressionText) { ShowError(null); return; }
		if (!SetExpression(expressionField.Text)) return; // keep the typed text so it can be fixed
	}

	protected override void Compute(float delta)
	{
		for (int i = 0; i < parameters.Length; i++) inputValues[i] = (double)parameters[i].Effective;
		Variant result = expression.Execute(inputValues, null, false);
		string error = expression.HasExecuteFailed() ? Explain(expression.GetErrorText()) : !IsNumber(result) ? $"Result is {result.VariantType}, not a number" : null;
		if (error != runtimeError)
		{
			runtimeError = error;
			ShowError(error);
		}
		if (error != null) return; // hold the last good outputs
		float value = ToFloat(result);
		if (!float.IsFinite(value)) value = 0.0f;
		OutputValues[0] = value;
		OutputValues[1] = Mathf.RoundToInt(value);
	}

	public override Godot.Collections.Dictionary Save()
	{
		var data = base.Save();
		data["expression"] = expressionText;
		return data;
	}

	public override void Load(Godot.Collections.Dictionary data)
	{
		if (data.ContainsKey("expression")) SetExpression((string)data["expression"]);
		base.Load(data);
	}
}
