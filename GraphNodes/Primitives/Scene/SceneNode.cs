using Godot;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

/// <summary>
/// Runs a Godot scene (2D or 3D) in its own viewport and outputs what its camera sees. Loads a
/// .pck/.zip resource pack (exported from another Godot project), or a single .tscn/.scn file.
/// The scene root's exported variables become inputs (see SceneInput). Scripts in loaded scenes
/// must be GDScript: C# is compiled into the app, so a pack can't bring its own.
/// Loaded scenes run their scripts with full access to the computer: only load trusted files.
/// </summary>
public partial class SceneNode : GraphNode, IGraphNode, ISerializableNode, IResolutionDependent, IDescribedInputs
{
	private const int FirstInputChild = 3; // after the preview, file and settings rows
	private static readonly float[] Scales = [1.0f, 0.5f, 0.25f];
	private static string lastDir = "";
	// Packs mounted this session -> the scenes each one added (mounting twice adds nothing new)
	private static readonly Dictionary<string, List<string>> mountedPacks = new();
	// Files the user has agreed to run scripts from, this session
	private static readonly HashSet<string> trustedFiles = new();
	/// <summary>Ask before running scripts from a newly opened file (tests turn it off).</summary>
	public static bool ConfirmScripts = true;

	private SubViewport viewport;
	private Node sceneRoot;
	private TextureRect preview;
	private Label fileLabel, errorLabel;
	private CheckButton transparentButton;
	private OptionButton scaleButton;
	private Vector2I resolution = new(1920, 1080);

	private string path = "";       // the file the user opened (.pck, .zip, .tscn, .scn)
	private string scenePath = "";  // the scene inside it (res:// path for packs)
	private List<SceneInput> inputs = new();
	private readonly List<Control> inputRows = new();

	public string FilePath => path;
	public string ScenePath => scenePath;
	public Node SceneRoot => sceneRoot;
	public IReadOnlyList<SceneInput> Inputs => inputs;
	public string Error => errorLabel.Visible ? errorLabel.Text : null;

	public override void _Ready()
	{
		Title = "Scene";
		// Its own World3D, so scenes in different nodes don't see each other's objects and lights.
		// An internal child: GraphNode doesn't count it as a slot row.
		viewport = new SubViewport
		{
			Size = resolution,
			OwnWorld3D = true,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
			HandleInputLocally = false,
		};
		AddChild(viewport, false, InternalMode.Back);

		preview = new TextureRect
		{
			CustomMinimumSize = new Vector2(240, 135),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Texture = viewport.GetTexture(),
		};
		AddChild(preview);

		// File row and error share one child: GraphNode skips hidden children when numbering slots
		var fileBox = new VBoxContainer();
		var fileRow = new HBoxContainer();
		var openButton = new Button { Text = "Open…", TooltipText = "Open a scene: a .pck/.zip exported from a Godot project, or a .tscn/.scn file" };
		openButton.Pressed += ShowOpenDialog;
		var reloadButton = new Button { Text = "Reload", TooltipText = "Load the file again (after re-exporting it); wires stay on inputs with the same name" };
		reloadButton.Pressed += () => { if (path != "") LoadFile(path, scenePath); };
		fileLabel = new Label { Text = "(none)", ClipText = true, CustomMinimumSize = new Vector2(120, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill };
		fileRow.AddChild(openButton);
		RecentFiles.AddMenu(fileRow, RecentFiles.Scene, file => OpenWithConsent(file));
		fileRow.AddChild(reloadButton);
		fileRow.AddChild(fileLabel);
		fileBox.AddChild(fileRow);
		errorLabel = new Label
		{
			Visible = false,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			CustomMinimumSize = new Vector2(240, 0),
			Modulate = new Color(1.0f, 0.45f, 0.45f),
		};
		fileBox.AddChild(errorLabel);
		AddChild(fileBox);

		var settings = new HBoxContainer();
		transparentButton = new CheckButton { Text = "Transparent", TooltipText = "Transparent background, to layer the scene over other visuals" };
		transparentButton.Toggled += on => viewport.TransparentBg = on;
		scaleButton = new OptionButton { TooltipText = "Render resolution, relative to the output (lower is faster)" };
		foreach (float s in Scales) scaleButton.AddItem($"{s * 100:0}%");
		scaleButton.ItemSelected += _ => ApplySize();
		settings.AddChild(transparentButton);
		settings.AddChild(new Label { Text = "Scale" });
		settings.AddChild(scaleButton);
		AddChild(settings);

		SetSlotEnabledRight(0, true);
		SetSlotTypeRight(0, (int)SlotType.Texture);
	}

	public void SetResolution(Vector2I newResolution)
	{
		resolution = newResolution;
		ApplySize();
	}

	private void ApplySize()
	{
		if (viewport == null) return;
		float scale = Scales[Mathf.Clamp(scaleButton?.Selected ?? 0, 0, Scales.Length - 1)];
		viewport.Size = new Vector2I(Mathf.Max(1, Mathf.RoundToInt(resolution.X * scale)), Mathf.Max(1, Mathf.RoundToInt(resolution.Y * scale)));
	}

	private void ShowError(string message)
	{
		errorLabel.Visible = message != null;
		errorLabel.Text = message ?? "";
		ResetSize();
	}

	// ---- Loading

	private void ShowOpenDialog()
	{
		var dialog = new FileDialog
		{
			Title = "Open Scene",
			FileMode = FileDialog.FileModeEnum.OpenFile,
			Access = FileDialog.AccessEnum.Filesystem,
			Filters = ["*.pck, *.zip ; Exported Godot packs", "*.tscn, *.scn ; Godot scenes", "* ; All files"],
			UseNativeDialog = true,
		};
		string dir = path != "" ? path.GetBaseDir() : lastDir;
		if (dir != "") dialog.CurrentDir = dir;
		dialog.FileSelected += file =>
		{
			lastDir = file.GetBaseDir();
			Callable.From(() => OpenWithConsent(file)).CallDeferred();
		};
		dialog.VisibilityChanged += () => { if (!dialog.Visible) dialog.QueueFree(); };
		GetTree().Root.AddChild(dialog);
		dialog.PopupCentered(new Vector2I(800, 500));
	}

	/// <summary>Opening a file by hand: warn once per file, since its scripts get full access.</summary>
	private void OpenWithConsent(string file)
	{
		void Open()
		{
			if (LoadFile(file)) RecentFiles.Add(RecentFiles.Scene, file);
		}
		if (!ConfirmScripts || trustedFiles.Contains(file)) { Open(); return; }
		var confirm = new ConfirmationDialog
		{
			Title = "Run this scene?",
			DialogText = $"{file.GetFile()} may contain scripts, which run with full access to this computer.\nOnly open scenes from sources you trust.",
			OkButtonText = "Open",
		};
		confirm.Confirmed += () => { trustedFiles.Add(file); Open(); };
		confirm.VisibilityChanged += () => { if (!confirm.Visible) confirm.QueueFree(); };
		GetTree().Root.AddChild(confirm);
		confirm.PopupCentered();
	}

	/// <summary>
	/// Load a file: a pack is mounted and its scene found (sceneInPack picks one if it has
	/// several), a .tscn/.scn is loaded directly. Returns false (with the reason shown) on failure;
	/// inputs then stay as they were so wires survive.
	/// </summary>
	public bool LoadFile(string file, string sceneInPack = "")
	{
		trustedFiles.Add(file); // projects reload what was opened before without asking again
		string ext = file.GetExtension().ToLowerInvariant();
		string scene;
		if (ext is "pck" or "zip")
		{
			if (!MountPack(file, out var scenes, out string error)) return Fail(file, error);
			scene = scenes.Contains(sceneInPack) ? sceneInPack : PickScene(scenes);
			if (scene == null) return Fail(file, "The pack has no scenes (.tscn/.scn)");
		}
		else if (ext is "tscn" or "scn")
		{
			if (!FileAccess.FileExists(file)) return Fail(file, "File not found");
			scene = file;
		}
		else return Fail(file, $"Can't open .{ext} files: use a .pck, .zip, .tscn or .scn");

		// Replace: a re-exported pack or edited file must load fresh, not from the cache
		var packed = ResourceLoader.Load<PackedScene>(scene, "PackedScene", ResourceLoader.CacheMode.Replace);
		if (packed == null) return Fail(file, $"Couldn't load {scene.GetFile()} (missing dependencies? Scenes outside a pack can only use files they embed)");
		var root = packed.Instantiate();
		if (root == null) return Fail(file, $"Couldn't instantiate {scene.GetFile()}");

		path = file;
		scenePath = scene;
		fileLabel.Text = ext is "pck" or "zip" ? $"{file.GetFile()} › {scene.GetFile()}" : file.GetFile();
		fileLabel.TooltipText = $"{file}\n{scene}";
		ShowError(null);
		SetScene(root);
		return true;
	}

	private bool Fail(string file, string error)
	{
		if (path == "") { path = file; fileLabel.Text = file.GetFile(); fileLabel.TooltipText = file; }
		ShowError(error);
		return false;
	}

	/// <summary>Mount a pack once per session and list the scenes it added.</summary>
	private static bool MountPack(string file, out List<string> scenes, out string error)
	{
		error = null;
		if (mountedPacks.TryGetValue(file, out scenes)) return true;
		if (!FileAccess.FileExists(file)) { error = "File not found"; return false; }
		var before = ListScenes("res://").ToHashSet();
		// replace_files: false, so a pack can't overwrite WavyBoi's own files
		if (!ProjectSettings.LoadResourcePack(file, false)) { error = "Not a valid Godot pack"; return false; }
		scenes = ListScenes("res://").Where(s => !before.Contains(s)).ToList();
		mountedPacks[file] = scenes;
		return true;
	}

	/// <summary>Scenes that ship with WavyBoi: res://Scenes/Category/Name/*.tscn.</summary>
	public const string BuiltinSceneDir = "res://Scenes";

	/// <summary>
	/// The built-in scenes by category (the folders under Scenes), each named after its own folder,
	/// for the graph's Scenes menu.
	/// </summary>
	public static List<(string Category, List<(string Name, string Path)> Scenes)> BuiltinScenes()
	{
		var result = new List<(string, List<(string, string)>)>();
		var root = DirAccess.Open(BuiltinSceneDir);
		if (root == null) return result;
		foreach (string category in root.GetDirectories().OrderBy(d => d))
		{
			if (category.StartsWith('.')) continue;
			var items = new List<(string, string)>();
			var categoryDir = DirAccess.Open(BuiltinSceneDir.PathJoin(category));
			foreach (string name in categoryDir.GetDirectories().OrderBy(d => d))
			{
				string scene = ListScenes(BuiltinSceneDir.PathJoin(category).PathJoin(name)).OrderBy(s => s.Count(c => c == '/')).FirstOrDefault();
				if (scene != null) items.Add((name, scene));
			}
			if (items.Count > 0) result.Add((category, items));
		}
		return result;
	}

	/// <summary>Every scene under a folder (exported packs list scenes as ".remap" entries).</summary>
	private static IEnumerable<string> ListScenes(string dir)
	{
		var access = DirAccess.Open(dir);
		if (access == null) yield break;
		foreach (string sub in access.GetDirectories())
		{
			if (sub.StartsWith('.')) continue;
			foreach (var s in ListScenes(dir.PathJoin(sub))) yield return s;
		}
		foreach (string f in access.GetFiles())
		{
			string name = f.EndsWith(".remap") ? f[..^".remap".Length] : f;
			if (name.EndsWith(".tscn") || name.EndsWith(".scn")) yield return dir.PathJoin(name);
		}
	}

	/// <summary>The pack's main scene: one called main, else the least nested one.</summary>
	private static string PickScene(List<string> scenes) =>
		scenes.OrderBy(s => s.GetFile().GetBaseName().ToLowerInvariant() == "main" ? 0 : 1)
			.ThenBy(s => s.Count(c => c == '/'))
			.ThenBy(s => s)
			.FirstOrDefault();

	private void SetScene(Node root)
	{
		if (sceneRoot != null)
		{
			viewport.RemoveChild(sceneRoot);
			sceneRoot.QueueFree();
		}
		sceneRoot = root;
		viewport.AddChild(root);
		// A 3D scene without a camera of its own gets one looking at the origin
		if (root is Node3D && !root.FindChildren("*", "Camera3D", true, false).Any())
		{
			var camera = new Camera3D { Name = "WavyBoiCamera", Position = new Vector3(0, 2, 5) };
			root.AddChild(camera);
			camera.LookAt(Vector3.Zero);
			camera.MakeCurrent();
		}
		SetInputs(SceneInput.FromExports(root));
	}

	// ---- Inputs

	/// <summary>Replace the inputs, keeping typed values and wires for inputs with the same name.</summary>
	private void SetInputs(List<SceneInput> newInputs, bool keepValues = true)
	{
		var old = inputs;
		var oldByName = old.ToDictionary(i => i.Name);
		if (keepValues)
		{
			foreach (var input in newInputs)
			{
				if (!oldByName.TryGetValue(input.Name, out var prev) || prev.Kind != input.Kind) continue;
				input.Number = prev.Number;
				input.Color = prev.Color;
			}
		}
		inputs = newInputs;
		RebuildRows();
		(GetParent() as VisualsGraphEdit)?.RemapInputPorts(Name, port =>
		{
			if (port >= old.Count) return -1;
			int index = newInputs.FindIndex(i => i.Name == old[port].Name && i.SlotType == old[port].SlotType);
			return index;
		});
		ApplyInputs(force: true);
	}

	private void RebuildRows()
	{
		foreach (var row in inputRows) ClearSlot(row.GetIndex());
		foreach (var row in inputRows) { RemoveChild(row); row.QueueFree(); }
		inputRows.Clear();
		foreach (var input in inputs)
		{
			var row = InputRow(input);
			AddChild(row);
			inputRows.Add(row);
			int slot = GetChildCount() - 1;
			SetSlotEnabledLeft(slot, true);
			SetSlotTypeLeft(slot, (int)input.SlotType);
		}
		ResetSize();
	}

	private static string Format(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

	private Control InputRow(SceneInput input)
	{
		var row = new HBoxContainer();
		row.AddChild(new Label { Text = input.Name, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(90, 0) });
		Control control;
		switch (input.Kind)
		{
			case SceneInput.InputKind.Bool:
				var check = new CheckBox { ButtonPressed = input.Number >= 0.5f };
				check.Toggled += on => input.Number = on ? 1 : 0;
				control = check;
				break;
			case SceneInput.InputKind.Choice:
				var choice = new OptionButton { CustomMinimumSize = new Vector2(96, 0) };
				foreach (var o in input.Options) choice.AddItem(o);
				choice.Selected = input.OptionIndex;
				choice.ItemSelected += index => input.Number = index;
				control = choice;
				break;
			case SceneInput.InputKind.Color:
				var picker = new ColorPickerButton { Color = input.Color, CustomMinimumSize = new Vector2(64, 0) };
				picker.ColorChanged += c => input.Color = c;
				control = picker;
				break;
			case SceneInput.InputKind.Texture:
				control = new Label { Text = "(wire a texture)", Modulate = new Color(1, 1, 1, 0.6f) };
				break;
			default:
				var field = new LineEdit { Text = Format(input.Number), CustomMinimumSize = new Vector2(64, 0), Alignment = HorizontalAlignment.Center, SelectAllOnFocus = true };
				void Commit()
				{
					if (!input.IsWired && float.TryParse(field.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v))
						input.Number = input.Kind == SceneInput.InputKind.Int ? Mathf.Round(v) : v;
					field.Text = Format(input.EffectiveNumber);
				}
				field.TextSubmitted += _ => Commit();
				field.FocusExited += Commit;
				control = field;
				break;
		}
		row.AddChild(control);
		return row;
	}

	/// <summary>Show wired values in the row's control and lock it while wired.</summary>
	private void ShowWired(int index)
	{
		var input = inputs[index];
		var control = inputRows[index].GetChild(1);
		switch (control)
		{
			case LineEdit field:
				string text = Format(input.EffectiveNumber);
				if (field.Text != text && !field.HasFocus()) field.Text = text;
				field.Editable = !input.IsWired;
				break;
			case OptionButton choice:
				if (choice.Selected != input.OptionIndex) choice.Selected = input.OptionIndex;
				choice.Disabled = input.IsWired;
				break;
			case CheckBox check:
				check.SetPressedNoSignal(input.EffectiveNumber >= 0.5f);
				check.Disabled = input.IsWired;
				break;
			case ColorPickerButton picker:
				if (input.IsWired) picker.Color = (Color)input.Wired;
				picker.Disabled = input.IsWired;
				break;
		}
	}

	private readonly Dictionary<int, Variant> applied = new();

	/// <summary>Push input values into the scene's variables (only what changed, unless forced).</summary>
	private void ApplyInputs(bool force = false)
	{
		if (sceneRoot == null) return;
		if (force) applied.Clear();
		for (int i = 0; i < inputs.Count; i++)
		{
			var input = inputs[i];
			Variant value = input.SceneValue();
			if (!force && applied.TryGetValue(i, out var last) && VariantEquals(last, value)) continue;
			applied[i] = value;
			if (input.Component >= 0)
				sceneRoot.Set(input.Property, SceneInput.WithComponent(sceneRoot.Get(input.Property), input.Component, (float)value));
			else
				sceneRoot.Set(input.Property, value);
		}
	}

	private static bool VariantEquals(Variant a, Variant b) =>
		a.VariantType == b.VariantType && (a.VariantType == Variant.Type.Object ? a.AsGodotObject() == b.AsGodotObject() : a.Equals(b));

	public override void _Process(double delta)
	{
		if (Engine.IsEditorHint()) return;
		ApplyInputs();
	}

	// ---- Graph

	public Variant GetOutputData(int outputSlot) => outputSlot == 0 && viewport != null ? viewport.GetTexture() : default;

	public void SetInputData(int inputSlot, Variant data)
	{
		if (inputSlot < 0 || inputSlot >= inputs.Count) return;
		var input = inputs[inputSlot];
		bool was = input.IsWired;
		input.Wired = data;
		if (!input.IsWired) input.Wired = default;
		if (input.IsWired || was) ShowWired(inputSlot);
	}

	public InputInfo DescribeInput(int port) => port >= 0 && port < inputs.Count ? inputs[port].Info() : InputInfo.None;

	public Variant GetCurrentInputValue(int port)
	{
		if (port < 0 || port >= inputs.Count) return default;
		var input = inputs[port];
		if (!input.IsNumeric) return default;
		return input.Kind == SceneInput.InputKind.Float ? Variant.From(input.EffectiveNumber) : Variant.From(Mathf.RoundToInt(input.Kind == SceneInput.InputKind.Choice ? input.OptionIndex : input.EffectiveNumber));
	}

	public Godot.Collections.Dictionary Save() => new()
	{
		["path"] = path,
		["scene"] = scenePath,
		["transparent"] = transparentButton.ButtonPressed,
		["scale"] = scaleButton.Selected,
		["inputs"] = new Godot.Collections.Array(inputs.Select(i => (Variant)i.Save())),
	};

	public void Load(Godot.Collections.Dictionary data)
	{
		if (data.ContainsKey("transparent")) transparentButton.ButtonPressed = (bool)data["transparent"];
		if (data.ContainsKey("scale")) { scaleButton.Selected = (int)(float)data["scale"]; ApplySize(); }
		var saved = data.ContainsKey("inputs")
			? ((Godot.Collections.Array)data["inputs"]).Select(v => (Godot.Collections.Dictionary)v).ToList()
			: new List<Godot.Collections.Dictionary>();
		string file = data.ContainsKey("path") ? (string)data["path"] : "";
		if (file != "" && LoadFile(file, data.ContainsKey("scene") ? (string)data["scene"] : ""))
		{
			// The scene's inputs, with the saved values for ones that still exist
			foreach (var entry in saved)
			{
				var input = inputs.FirstOrDefault(i => i.Name == (string)entry["name"] && i.Kind.ToString() == (string)entry["kind"]);
				input?.LoadValue(entry);
			}
			RebuildRows();
			ApplyInputs(force: true);
		}
		else
		{
			// Keep the saved ports so their wires survive until the file is back
			inputs = saved.Select(SceneInput.Placeholder).ToList();
			RebuildRows();
		}
	}
}
