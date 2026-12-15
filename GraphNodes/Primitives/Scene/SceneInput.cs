using Godot;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

/// <summary>
/// One input of a Scene node, taken from an exported variable on the scene's root. Vector
/// exports become one Float input per component ("pos.x", "pos.y", ...).
/// </summary>
public sealed class SceneInput
{
	public enum InputKind { Float, Int, Bool, Choice, Color, Texture }

	public string Name;              // port label and save key
	public StringName Property;      // variable on the scene root
	public int Component = -1;       // vector component, or -1 for the whole value
	public InputKind Kind;
	public float? Min, Max;          // from @export_range
	public string[] Options;         // from @export_enum
	public int[] OptionValues;       // the enum value of each option
	public string Description = "";

	public float Number;             // typed value (Float/Int/Bool/Choice)
	public Color Color = Colors.White;
	public Variant Original;         // the scene's own value, restored when a texture is unwired
	public Variant Wired;            // Nil unless an input is connected

	public SlotType SlotType => Kind switch
	{
		InputKind.Float => SlotType.Float,
		InputKind.Color => SlotType.Color,
		InputKind.Texture => SlotType.Texture,
		_ => SlotType.Integer,
	};

	public bool IsNumeric => Kind is InputKind.Float or InputKind.Int or InputKind.Bool or InputKind.Choice;

	public bool IsWired => Kind switch
	{
		InputKind.Color => Wired.VariantType == Variant.Type.Color,
		InputKind.Texture => Wired.VariantType == Variant.Type.Object && Wired.AsGodotObject() is Texture2D,
		_ => Wired.VariantType is Variant.Type.Float or Variant.Type.Int,
	};

	/// <summary>The number in use (the wire's, or the typed value).</summary>
	public float EffectiveNumber => IsWired && IsNumeric ? (float)Wired : Number;

	/// <summary>The chosen option index (wired values wrap around the list).</summary>
	public int OptionIndex => Options == null || Options.Length == 0 ? 0 : Mathf.PosMod(Mathf.RoundToInt(EffectiveNumber), Options.Length);

	/// <summary>What to put in the scene's variable (component inputs give just their component).</summary>
	public Variant SceneValue() => Kind switch
	{
		InputKind.Float => EffectiveNumber,
		InputKind.Int => Mathf.RoundToInt(EffectiveNumber),
		InputKind.Bool => EffectiveNumber >= 0.5f,
		InputKind.Choice => OptionValues[OptionIndex],
		InputKind.Color => IsWired ? (Color)Wired : Color,
		_ => IsWired ? Wired : Original,
	};

	public InputInfo Info()
	{
		if (Kind == InputKind.Choice)
			return new InputInfo(Description + "\n" + string.Join(", ", Options.Select((o, i) => $"{i} {o}")), 0, Options.Length - 1);
		if (Kind == InputKind.Bool) return new InputInfo(Description + "\n0 off, 1 on", 0, 1);
		return new InputInfo(Description, Min, Max);
	}

	// ---- Reading exports

	private const long UsageScriptVariable = (long)PropertyUsageFlags.ScriptVariable;
	private const long UsageEditor = (long)PropertyUsageFlags.Editor;
	private const long UsageGroup = (long)PropertyUsageFlags.Group;
	private const long UsageCategory = (long)PropertyUsageFlags.Category;
	public const string InputsGroup = "Inputs";
	public const string InfoConstant = "WAVYBOI_INFO";

	/// <summary>
	/// The inputs a scene root exposes: its exported script variables of supported types, only those
	/// in an "Inputs" group if it has one, with tooltips from a WAVYBOI_INFO constant if present
	/// (GDScript), or a WAVYBOI_INFO property (C#, which has no script constants).
	/// </summary>
	public static List<SceneInput> FromExports(Node root)
	{
		var properties = root.GetPropertyList();
		bool hasInputsGroup = properties.Any(p => ((long)p["usage"] & UsageGroup) != 0 && (string)p["name"] == InputsGroup);
		var info = new Godot.Collections.Dictionary();
		if (root.GetScript().AsGodotObject() is Script script)
		{
			var constants = script.GetScriptConstantMap();
			if (constants.TryGetValue(InfoConstant, out var map) && map.VariantType == Variant.Type.Dictionary) info = (Godot.Collections.Dictionary)map;
		}
		if (info.Count == 0 && root.Get(InfoConstant) is { VariantType: Variant.Type.Dictionary } property)
			info = (Godot.Collections.Dictionary)property;

		var inputs = new List<SceneInput>();
		string group = "";
		foreach (var p in properties)
		{
			long usage = (long)p["usage"];
			string name = (string)p["name"];
			if ((usage & UsageCategory) != 0) { group = ""; continue; }
			if ((usage & UsageGroup) != 0) { group = name; continue; }
			if ((usage & UsageScriptVariable) == 0 || (usage & UsageEditor) == 0) continue;
			if (hasInputsGroup && group != InputsGroup) continue;
			string description = info.TryGetValue(name, out var d) ? (string)d : "";
			inputs.AddRange(Create(root, name, (Variant.Type)(int)p["type"], (PropertyHint)(int)p["hint"], (string)p["hint_string"], description));
		}
		return inputs;
	}

	private static IEnumerable<SceneInput> Create(Node root, string name, Variant.Type type, PropertyHint hint, string hintString, string description)
	{
		Variant current = root.Get(name);
		SceneInput Make(InputKind kind) => new() { Name = name, Property = name, Kind = kind, Description = description, Original = current };
		switch (type)
		{
			case Variant.Type.Float:
			{
				var input = Make(InputKind.Float);
				(input.Min, input.Max) = ParseRange(hint, hintString);
				input.Number = (float)current;
				yield return input;
				break;
			}
			case Variant.Type.Int when hint == PropertyHint.Enum:
			{
				var input = Make(InputKind.Choice);
				ParseEnum(hintString, out input.Options, out input.OptionValues);
				int index = System.Array.IndexOf(input.OptionValues, (int)current);
				input.Number = index < 0 ? 0 : index;
				yield return input;
				break;
			}
			case Variant.Type.Int:
			{
				var input = Make(InputKind.Int);
				(input.Min, input.Max) = ParseRange(hint, hintString);
				input.Number = (int)current;
				yield return input;
				break;
			}
			case Variant.Type.Bool:
			{
				var input = Make(InputKind.Bool);
				input.Number = (bool)current ? 1 : 0;
				yield return input;
				break;
			}
			case Variant.Type.Color:
			{
				var input = Make(InputKind.Color);
				input.Color = (Color)current;
				yield return input;
				break;
			}
			case Variant.Type.Object when hint == PropertyHint.ResourceType && hintString.Contains("Texture"):
				yield return Make(InputKind.Texture);
				break;
			case Variant.Type.Vector2 or Variant.Type.Vector3 or Variant.Type.Vector4:
			{
				int count = type == Variant.Type.Vector2 ? 2 : type == Variant.Type.Vector3 ? 3 : 4;
				var (min, max) = ParseRange(hint, hintString);
				for (int c = 0; c < count; c++)
				{
					var input = Make(InputKind.Float);
					input.Name = $"{name}.{"xyzw"[c]}";
					input.Component = c;
					input.Min = min;
					input.Max = max;
					input.Number = GetComponent(current, c);
					if (description != "") input.Description = $"{description} ({"xyzw"[c]})";
					yield return input;
				}
				break;
			}
		}
	}

	public static float GetComponent(Variant v, int c) => v.VariantType switch
	{
		Variant.Type.Vector2 => ((Vector2)v)[c],
		Variant.Type.Vector3 => ((Vector3)v)[c],
		Variant.Type.Vector4 => ((Vector4)v)[c],
		_ => 0.0f,
	};

	public static Variant WithComponent(Variant v, int c, float value)
	{
		switch (v.VariantType)
		{
			case Variant.Type.Vector2: { var x = (Vector2)v; x[c] = value; return x; }
			case Variant.Type.Vector3: { var x = (Vector3)v; x[c] = value; return x; }
			case Variant.Type.Vector4: { var x = (Vector4)v; x[c] = value; return x; }
			default: return v;
		}
	}

	private static (float?, float?) ParseRange(PropertyHint hint, string hintString)
	{
		if (hint != PropertyHint.Range) return (null, null);
		var parts = hintString.Split(',');
		static float? Num(string s) => float.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : null;
		return parts.Length >= 2 ? (Num(parts[0]), Num(parts[1])) : (null, null);
	}

	/// <summary>"A,B,C" or "A:0,B:5" (explicit values).</summary>
	private static void ParseEnum(string hintString, out string[] options, out int[] values)
	{
		var names = new List<string>();
		var vals = new List<int>();
		int next = 0;
		foreach (var item in hintString.Split(','))
		{
			var parts = item.Split(':');
			int value = parts.Length > 1 && int.TryParse(parts[1].Trim(), out int v) ? v : next;
			names.Add(parts[0].Trim());
			vals.Add(value);
			next = value + 1;
		}
		options = names.ToArray();
		values = vals.ToArray();
	}

	// ---- Saving: kind and value, so ports survive even if the file goes missing

	public Godot.Collections.Dictionary Save()
	{
		var data = new Godot.Collections.Dictionary
		{
			["name"] = Name,
			["property"] = Property.ToString(),
			["component"] = Component,
			["kind"] = Kind.ToString(),
		};
		if (Kind == InputKind.Color) data["value"] = GraphIO.ToArray(Color);
		else if (IsNumeric) data["value"] = Number;
		if (Options != null) data["options"] = string.Join(",", Options.Zip(OptionValues, (o, v) => $"{o}:{v}"));
		return data;
	}

	/// <summary>A port stand-in when the scene can't be loaded.</summary>
	public static SceneInput Placeholder(Godot.Collections.Dictionary data)
	{
		var input = new SceneInput
		{
			Name = (string)data["name"],
			Property = (string)data["property"],
			Component = (int)(float)data["component"],
			Kind = System.Enum.Parse<InputKind>((string)data["kind"]),
			Description = "(scene not loaded)",
		};
		if (input.Kind == InputKind.Choice && data.ContainsKey("options"))
			ParseEnum((string)data["options"], out input.Options, out input.OptionValues);
		else if (input.Kind == InputKind.Choice) { input.Options = ["0"]; input.OptionValues = [0]; }
		input.LoadValue(data);
		return input;
	}

	public void LoadValue(Godot.Collections.Dictionary data)
	{
		if (!data.ContainsKey("value")) return;
		if (Kind == InputKind.Color) Color = GraphIO.ToColor(data["value"]);
		else if (IsNumeric) Number = (float)data["value"];
	}
}
