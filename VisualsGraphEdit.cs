using Godot;
using Godot.Collections;
using System.Collections.Generic;
using System.Linq;

[Tool]
public partial class VisualsGraphEdit : Godot.GraphEdit
{
	private Spectrum _spectrum;
	public Spectrum spectrum {
		get => _spectrum;
		set {
			_spectrum = value;
		}
	}
	private VisualBusNode visualBusNode;

	// Resolution every shader node and the output bus render at. Set by the Controller
	// (auto-detected from the display, or a user override).
	private Vector2I outputResolution = new Vector2I(1920, 1080);
	public Vector2I OutputResolution
	{
		get => outputResolution;
		set
		{
			outputResolution = value;
			foreach (var node in GetChildren().OfType<IResolutionDependent>())
			{
				node.SetResolution(outputResolution);
			}
		}
	}
	
	public Texture GetOutputTexture(){
		return visualBusNode?.GetOutputTexture();
	}

	private NodeList nodeList;

	// Node type keys, stored as metadata so graphs can be saved and rebuilt
	public const string TypeMeta = "graph_type";
	public const string ModuleType = "Module";
	public const string InputsType = "ModuleInputs";
	public const string OutputsType = "ModuleOutputs";
	public const string OutputBusType = "OutputBus";
	private static readonly System.Collections.Generic.Dictionary<string, string> LegacyTypeKeys = new()
	{
		["SubGraph"] = ModuleType, ["SubGraphInputs"] = InputsType, ["SubGraphOutputs"] = OutputsType,
		["Shader/Hemiarcs"] = ShaderPrefix + "BwHemiArcs", // renamed Dec 2026
	};
	private const string PrimitivePrefix = "Primitive/";
	private const string ShaderPrefix = "Shader/";

	public GraphNavigator Navigator;

	/// <summary>The main graph of the project this graph belongs to.</summary>
	public VisualsGraphEdit ProjectRoot => Navigator?.Root ?? this;

	/// <summary>Every module in the project, including ones nested inside other modules.</summary>
	public IEnumerable<ModuleNode> AllModules()
	{
		static IEnumerable<ModuleNode> Walk(VisualsGraphEdit graph)
		{
			foreach (var module in graph.GetChildren().OfType<ModuleNode>())
			{
				yield return module;
				if (module.InnerGraph != null)
					foreach (var nested in Walk(module.InnerGraph)) yield return nested;
			}
		}
		return Walk(ProjectRoot);
	}
	// Where Module editors are added (beside the main graph, under the UI)
	public Node Host;

	public void CreateVisualBus(){
		visualBusNode = nodeList.VisualBus.Instantiate<VisualBusNode>();
		visualBusNode.SetMeta(TypeMeta, OutputBusType); // saved with projects, never created from the menu
		SpawnAtClosestAvailable(visualBusNode, new Vector2(0, 0));
		
		// Connect bus deletion signal
		visualBusNode.BusDeleted += (index) => OnInputSlotDelete(visualBusNode.Name, index);
	}

	// Called when the node enters the scene tree for the first time.
	public override void _Ready()
	{
		if (Engine.IsEditorHint()){
			PopulateTypeNames();
			return; // Don't spawn runtime nodes into the scene being edited
		}
		EnableTypeConnections();
		
		nodeList = ResourceLoader.Load<NodeList>("res://GraphNodes/MasterList.tres");
		ConnectionRequest += OnConnectionRequest;
		DisconnectionRequest += OnDisconnectionRequest;
		PopupRequest += OnPopupRequest;
		DeleteNodesRequest += OnDeleteNodesRequest;
		CopyNodesRequest += () => CopySelection();
		CutNodesRequest += () => CutSelection();
		PasteNodesRequest += () => PasteClipboard(MousePastePosition());
		DuplicateNodesRequest += () => DuplicateSelection();
	}

	public GraphNode AddPrimitive(string primitiveName, Vector2 position = default)
	{
		return AddNode(PrimitivePrefix + primitiveName, position);
	}

	public GraphNode AddShader(string shaderName, Vector2 position = default)
	{
		return AddNode(ShaderPrefix + shaderName, position);
	}

	public GraphNode AddNode(string typeKey, Vector2 position)
	{
		var node = CreateNode(typeKey);
		if (node != null) SpawnAtClosestAvailable(node, position);
		return node;
	}

	/// <summary>
	/// Instantiate a node from its type key ("Primitive/Float", "Shader/BwGrid", "Module", ...)
	/// without adding it to the graph.
	/// </summary>
	public GraphNode CreateNode(string typeKey)
	{
		// Files saved before modules were renamed from "SubGraph"
		if (LegacyTypeKeys.TryGetValue(typeKey, out var renamed)) typeKey = renamed;
		GraphNode node = null;
		if (typeKey.StartsWith(PrimitivePrefix)
			&& nodeList.Primitives.TryGetValue(typeKey.Substring(PrimitivePrefix.Length), out var primitiveScene))
		{
			node = primitiveScene.Instantiate<GraphNode>();
		}
		else if (typeKey.StartsWith(ShaderPrefix)
			&& nodeList.Shaders.TryGetValue(typeKey.Substring(ShaderPrefix.Length), out var shaderScene))
		{
			node = shaderScene.Instantiate<ShaderNode>();
			node.Title = typeKey.Substring(ShaderPrefix.Length); // Set the node name to the shader name for easier identification
		}
		else if (typeKey == ModuleType) node = new ModuleNode();
		else if (typeKey == InputsType) node = new InputsNode();
		else if (typeKey == OutputsType) node = new OutputsNode();

		if (node == null)
		{
			GD.PushWarning($"Unknown graph node type '{typeKey}'");
			return null;
		}
		node.SetMeta(TypeMeta, typeKey);
		return node;
	}

	/// <summary>
	/// Create the (hidden) graph editor for a Module, set up like this one.
	/// </summary>
	public VisualsGraphEdit CreateChildGraph()
	{
		var graph = new VisualsGraphEdit
		{
			Navigator = Navigator,
			Host = Host,
			Visible = false,
			outputResolution = outputResolution,
			RightDisconnects = RightDisconnects,
			GridPattern = GridPattern,
			ShowMenu = ShowMenu,
			ShowZoomButtons = ShowZoomButtons,
			ShowGridButtons = ShowGridButtons,
			TypeNames = TypeNames.Duplicate(),
		};
		graph.SetAnchorsPreset(LayoutPreset.FullRect);
		var host = Host ?? GetParent();
		host.AddChild(graph);
		// Right after this graph: below the UI, and processed after its parent graph each frame
		host.MoveChild(graph, GetIndex() + 1);
		return graph;
	}

	public void SpawnAtClosestAvailable(GraphNode newNode, Vector2 targetPos)
    {
        // 1. Add to tree so Size is calculated
        AddChild(newNode, true); // readable names ("BWGrid2", not "@BWGrid@12") survive save/load unchanged
        newNode.PositionOffset = targetPos;

        // 2. Setup search parameters
        float step = 20.0f; // How far to jump each check
        float maxRadius = 1000.0f;
        Vector2 foundPos = targetPos;
        bool found = false;

        // 3. Spiral search (Square rings)
        for (float r = 0; r < maxRadius; r += step)
        {
            if (r == 0)
            {
                if (!IsOverlapping(newNode, targetPos)) { found = true; break; }
                continue;
            }

            // Check points along the square ring at distance r
            foreach (Vector2 offset in GetPointsOnRing(r, step))
            {
                Vector2 testPos = targetPos + offset;
                if (!IsOverlapping(newNode, testPos))
                {
                    foundPos = testPos;
                    found = true;
                    break;
                }
            }
            if (found) break;
        }

        newNode.PositionOffset = foundPos;
        (newNode as IResolutionDependent)?.SetResolution(outputResolution);
    }

	private Vector2 ToGraphPosition(Vector2 localPosition) => (localPosition + ScrollOffset) / Zoom;

	private GraphNode GetNodeAt(Vector2 localPosition)
	{
		// Topmost first, using the full transform so zoom is respected
		Vector2 point = GetGlobalTransformWithCanvas() * localPosition;
		return GetChildren().OfType<GraphNode>().LastOrDefault(node => node.Visible
			&& (node.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, node.Size)).HasPoint(point));
	}

	private void OnPopupRequest(Vector2 atPosition)
	{
		// Only on empty canvas: right-clicks on nodes bubble up to the graph too
		if (GetNodeAt(atPosition) != null) return;
		Vector2 spawnPosition = ToGraphPosition(atPosition);
		var menu = new PopupMenu();
		var actions = new List<System.Action>();
		void AddAction(PopupMenu target, string label, System.Action action, bool disabled = false)
		{
			target.AddItem(label, actions.Count);
			target.SetItemDisabled(target.ItemCount - 1, disabled);
			actions.Add(action);
		}
		PopupMenu AddSubmenu(PopupMenu parent, string label)
		{
			var submenu = new PopupMenu();
			submenu.IdPressed += id => actions[(int)id]();
			parent.AddSubmenuNodeItem(label, submenu);
			return submenu;
		}
		void AddList(PopupMenu target, IEnumerable<string> items, System.Action<string> onPick)
		{
			int before = target.ItemCount;
			foreach (var item in items) AddAction(target, item, () => onPick(item));
			if (target.ItemCount == before) AddAction(target, "(none saved)", () => { }, disabled: true);
		}

		var primitives = AddSubmenu(menu, "Primitives");
		foreach (var (category, names) in nodeList.GroupedPrimitives())
		{
			var submenu = AddSubmenu(primitives, category);
			foreach (var name in names) AddAction(submenu, name, () => AddPrimitive(name, spawnPosition));
			// Gradient presets sit with the Gradient primitive
			if (names.Contains("Gradient"))
			{
				submenu.AddSeparator();
				AddList(AddSubmenu(submenu, "Gradient Presets"), GraphIO.List(GraphIO.GradientDir), name => LoadGradientPreset(name, spawnPosition));
			}
		}

		var shaders = AddSubmenu(menu, "Shaders");
		foreach (var (category, names) in nodeList.GroupedShaders())
		{
			var submenu = AddSubmenu(shaders, category);
			foreach (var name in names) AddAction(submenu, name, () => AddShader(name, spawnPosition));
		}

		// Scenes that ship with WavyBoi, by folder (Scenes/Category/Name)
		var scenes = AddSubmenu(menu, "Scenes");
		var builtinScenes = SceneNode.BuiltinScenes();
		foreach (var (category, items) in builtinScenes)
		{
			var submenu = AddSubmenu(scenes, category);
			foreach (var (name, path) in items) AddAction(submenu, name, () => AddBuiltinScene(path, spawnPosition));
		}
		if (builtinScenes.Count == 0) AddAction(scenes, "(none)", () => { }, disabled: true);
		scenes.AddSeparator();
		AddAction(scenes, "Open a Scene File…", () => AddPrimitive("Scene", spawnPosition));

		// Modules are Modules
		var modules = AddSubmenu(menu, "Modules");
		AddAction(modules, "New Empty Module", () => AddNode(ModuleType, spawnPosition));
		AddAction(modules, "Collapse Selection to Module   (Ctrl+G)", () => CollapseSelectionToModule(),
			disabled: !GetCollapsibleSelection().Any());
		modules.AddSeparator("Built-in");
		AddList(modules, GraphIO.List(GraphIO.BuiltinModuleDir), name => LoadModule(name, spawnPosition, builtin: true));
		modules.AddSeparator("Saved");
		AddList(modules, GraphIO.List(GraphIO.ModuleDir), name => LoadModule(name, spawnPosition));

		menu.AddSeparator();
		bool anySelected = GetCopyableSelection().Any();
		AddAction(menu, "Cut   (Ctrl+X)", () => CutSelection(), disabled: !anySelected);
		AddAction(menu, "Copy   (Ctrl+C)", () => CopySelection(), disabled: !anySelected);
		AddAction(menu, "Paste   (Ctrl+V)", () => PasteClipboard(spawnPosition), disabled: ReadClipboard() == null);
		AddAction(menu, "Duplicate   (Ctrl+D)", () => DuplicateSelection(), disabled: !anySelected);
		menu.AddSeparator();
		AddAction(menu, "Arrange Graph   (Ctrl+L)", ArrangeGraph);
		AddAction(menu, "Undo Arrange", UndoArrange, disabled: !CanUndoArrange);

		menu.IdPressed += id => actions[(int)id]();
		menu.PopupHide += menu.QueueFree;
		AddChild(menu);
		menu.Position = (Vector2I)(GetScreenPosition() + atPosition);
		menu.Popup();
	}

	// ---- Deleting nodes (Delete key)

	private void OnDeleteNodesRequest(Godot.Collections.Array<StringName> nodeNames)
	{
		DeleteNodes(nodeNames.Select(name => GetNodeOrNull<GraphNode>((string)name)).Where(node => node != null));
	}

	/// <summary>
	/// Remove nodes and their connections. The output bus and a Module's own Inputs/Outputs
	/// can't be deleted. Deleting a Module also frees everything inside it.
	/// </summary>
	public void DeleteNodes(IEnumerable<GraphNode> nodes)
	{
		var toDelete = nodes.Where(node => node.HasMeta(TypeMeta) && node is not InputsNode && node is not OutputsNode && node is not VisualBusNode).ToList();
		if (toDelete.Count == 0) return;
		var names = new HashSet<StringName>(toDelete.Select(node => node.Name));
		foreach (var c in GetConnections().Where(c => names.Contains(c.From) || names.Contains(c.To)))
		{
			DisconnectNode(c.From, c.FromPort, c.To, c.ToPort);
			// Inputs left behind lose their data, same as a manual disconnect
			if (!names.Contains(c.To)) (GetNode((string)c.To) as IGraphNode)?.SetInputData(c.ToPort, default);
		}
		foreach (var node in toDelete)
		{
			RemoveChild(node);
			node.QueueFree();
		}
		ReorderNodesByConnections();
	}

	// GraphEdit toggles selection with Ctrl-click, but a Shift-click clears the rest of the
	// selection. Remember the selection before the click and restore it afterwards so
	// Shift-click adds the node (or removes it if it was already selected).
	// Godot's GraphEdit pans while Space is held, but only clears that when an internal layer
	// that never takes focus loses focus. If the Space release goes elsewhere (a text field,
	// a dialog, the control panel, or stepping into a module hides this graph) panning sticks:
	// clicking an output port then starts a wire AND drags the canvas. Clear it ourselves.
	private void ReleaseStuckPanKey()
	{
		if (Input.IsKeyPressed(Key.Space) || Input.IsPhysicalKeyPressed(Key.Space)) return;
		foreach (var child in GetChildren(true).OfType<Control>())
		{
			// The internal layer wired to the panner's release_pan_key
			if (child.GetSignalConnectionList(Control.SignalName.FocusExited).Count > 0 && child.MouseFilter == MouseFilterEnum.Ignore)
				child.EmitSignal(Control.SignalName.FocusExited);
		}
	}

	public override void _Notification(int what)
	{
		if (what == NotificationFocusExit || what == NotificationVisibilityChanged) ReleaseStuckPanKey();
	}

	public override void _Input(InputEvent @event)
	{
		if (Engine.IsEditorHint() || !IsVisibleInTree()) return;
		if (@event is InputEventMouseButton { Pressed: true }) ReleaseStuckPanKey();
		if (HandleInputPortEvent(@event)) return;
		if (@event is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true, ShiftPressed: true, CtrlPressed: false } click) return;
		var clicked = GetChildren().OfType<GraphNode>()
			// Full transform (not GetGlobalRect) so the hit test respects the graph's zoom
			.LastOrDefault(node => node.Visible
				&& (node.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, node.Size)).HasPoint(click.Position));
		if (clicked == null) return; // empty space: Shift+drag box-select already adds to the selection
		var previouslySelected = GetChildren().OfType<GraphNode>().Where(node => node.Selected).ToList();
		bool wasSelected = clicked.Selected;
		Callable.From(() => ApplyShiftClick(clicked, previouslySelected, wasSelected)).CallDeferred();
	}

	private void ApplyShiftClick(GraphNode clicked, List<GraphNode> previouslySelected, bool wasSelected)
	{
		foreach (var node in previouslySelected.Where(IsInstanceValid))
			node.Selected = true;
		if (IsInstanceValid(clicked)) clicked.Selected = !wasSelected;
	}

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (Engine.IsEditorHint() || !IsVisibleInTree()) return;
		if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.G, CtrlPressed: true })
		{
			CollapseSelectionToModule();
			GetViewport().SetInputAsHandled();
		}
		else if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.L, CtrlPressed: true })
		{
			ArrangeGraph();
			GetViewport().SetInputAsHandled();
		}
	}

	/// <summary>A Scene node with one of WavyBoi's own scenes loaded (no consent prompt: it ships with the app).</summary>
	public SceneNode AddBuiltinScene(string path, Vector2 position)
	{
		var node = (SceneNode)AddPrimitive("Scene", position);
		node.LoadFile(path);
		return node;
	}

	public ModuleNode LoadModule(string name, Vector2 position, bool builtin = false)
	{
		var data = GraphIO.Load(builtin ? GraphIO.BuiltinModuleDir : GraphIO.ModuleDir, name);
		if (data == null)
		{
			Dialogs.ShowMessage(this, "Load Module", $"Couldn't read Module '{name}'.");
			return null;
		}
		// Every load builds fresh nodes, so copies are independent
		var module = (ModuleNode)AddNode(ModuleType, position);
		module.Load(data);
		return module;
	}

	public GradientNode LoadGradientPreset(string name, Vector2 position)
	{
		var data = GraphIO.Load(GraphIO.GradientDir, name);
		if (data == null)
		{
			Dialogs.ShowMessage(this, "Load Gradient", $"Couldn't read gradient preset '{name}'.");
			return null;
		}
		var gradient = (GradientNode)AddPrimitive("Gradient", position);
		gradient.Load(data);
		return gradient;
	}

	// ---- Collapsing a selection into a Module

	private IEnumerable<GraphNode> GetCollapsibleSelection()
	{
		// The output bus has no type key, and a Module's own Inputs/Outputs must stay put
		return GetChildren().OfType<GraphNode>()
			.Where(node => node.Selected && node.HasMeta(TypeMeta) && node is not InputsNode && node is not OutputsNode && node is not VisualBusNode);
	}

	private readonly record struct Connection(StringName From, int FromPort, StringName To, int ToPort);

	private List<Connection> GetConnections()
	{
		return GetConnectionList().Select(c => new Connection(
			(StringName)c["from_node"], (int)c["from_port"], (StringName)c["to_node"], (int)c["to_port"])).ToList();
	}

	private static string PortLabel(GraphNode node, int port, bool input)
	{
		// A module's own port label (its row text also shows the range)
		if (node is ModuleNode module)
		{
			var ports = input ? module.InputPorts : module.OutputPorts;
			if (port >= 0 && port < ports.Count) return $"{module.Title}: {ports[port].Label}";
		}
		string nodeLabel = string.IsNullOrEmpty(node.Title)
			? ((string)node.GetMeta(TypeMeta, node.Name.ToString())).Split('/').Last()
			: node.Title;
		// Use the row's label (e.g. a shader parameter name) when there is one
		int slot = input ? node.GetInputPortSlot(port) : node.GetOutputPortSlot(port);
		var row = node.GetChildren().OfType<Control>().ElementAtOrDefault(slot);
		var label = row == null ? null : (row as Label ?? row.FindChildren("*", "Label", true, false).OfType<Label>().FirstOrDefault());
		return label == null || string.IsNullOrEmpty(label.Text) ? nodeLabel : $"{nodeLabel}: {label.Text}";
	}

	/// <summary>
	/// Unselected nodes that sit on a path leaving the selection and coming back into it.
	/// Collapsing would make the Module feed itself through them.
	/// </summary>
	private List<GraphNode> FindNodesBreakingInOut(HashSet<StringName> inSelection, List<Connection> connections)
	{
		HashSet<StringName> Reach(IEnumerable<StringName> start, bool downstream)
		{
			var found = new HashSet<StringName>();
			var stack = new Stack<StringName>(start);
			while (stack.Count > 0)
			{
				var name = stack.Pop();
				if (inSelection.Contains(name) || !found.Add(name)) continue;
				foreach (var c in connections)
				{
					if (downstream && c.From == name) stack.Push(c.To);
					if (!downstream && c.To == name) stack.Push(c.From);
				}
			}
			return found;
		}
		// Wires out of a Frame Buffer or Register are one-frame feedback, which a module may be part of
		connections = connections.Where(c => !IsFeedback(c.From)).ToList();
		var fedBySelection = Reach(connections.Where(c => inSelection.Contains(c.From)).Select(c => c.To), downstream: true);
		var feedsSelection = Reach(connections.Where(c => inSelection.Contains(c.To)).Select(c => c.From), downstream: false);
		fedBySelection.IntersectWith(feedsSelection);
		return GetChildren().OfType<GraphNode>().Where(node => fedBySelection.Contains(node.Name)).ToList();
	}

	private string DisplayName(GraphNode node)
	{
		string title = string.IsNullOrEmpty(node.Title)
			? ((string)node.GetMeta(TypeMeta, node.Name.ToString())).Split('/').Last()
			: node.Title;
		// Several nodes can share a title (e.g. five BwGrids), so add a number to tell them apart
		var sameTitle = GetChildren().OfType<GraphNode>().Where(other => other.Title == node.Title).ToList();
		return sameTitle.Count > 1 ? $"{title} #{sameTitle.IndexOf(node) + 1}" : title;
	}

	private static void FlashWarning(GraphNode node)
	{
		node.Modulate = new Color(1.0f, 0.4f, 0.4f);
		var tween = node.CreateTween();
		tween.TweenInterval(2.0);
		tween.TweenProperty(node, "modulate", Colors.White, 1.0);
	}

	/// <summary>
	/// Move the selected nodes into a new Module node. Connections crossing the edge of the
	/// selection become the Module's ports. Returns null if nothing was collapsed.
	/// </summary>
	public ModuleNode CollapseSelectionToModule()
	{
		var selected = GetCollapsibleSelection().ToList();
		if (selected.Count == 0) return null;
		var inSelection = new HashSet<StringName>(selected.Select(node => node.Name));
		var connections = GetConnections();

		var problems = FindNodesBreakingInOut(inSelection, connections);
		if (problems.Count > 0)
		{
			foreach (var node in problems) FlashWarning(node);
			string list = string.Join("\n", problems.Select(node => "  • " + DisplayName(node)));
			Dialogs.ShowMessage(this, "Collapse to Module",
				"Can't collapse: these nodes (highlighted in red) are fed by the selection and also feed back into it, " +
				"so the Module wouldn't have a clear inputs → outputs direction:\n\n" + list +
				"\n\nAdd them to the selection, or leave out the selected nodes on one side of them.");
			return null;
		}

		var incoming = connections.Where(c => !inSelection.Contains(c.From) && inSelection.Contains(c.To)).ToList();
		var outgoing = connections.Where(c => inSelection.Contains(c.From) && !inSelection.Contains(c.To)).ToList();
		var inside = connections.Where(c => inSelection.Contains(c.From) && inSelection.Contains(c.To)).ToList();

		// One port per outside source (fanning out inside) and per inside source (fanning out outside)
		var inputSources = incoming.Select(c => (c.From, c.FromPort)).Distinct().ToList();
		var outputSources = outgoing.Select(c => (c.From, c.FromPort)).Distinct().ToList();
		var inputPorts = inputSources.Select(source =>
		{
			var first = incoming.First(c => (c.From, c.FromPort) == source);
			var target = GetNode<GraphNode>((string)first.To);
			var port = ModulePort.Create((SlotType)target.GetInputPortType(first.ToPort), PortLabel(target, first.ToPort, true));
			port.Description = (target as IDescribedInputs)?.DescribeInput(first.ToPort).Description ?? "";
			// Feeding a module input: keep its range rather than clamping to the 0-1 default
			if (target is ModuleNode targetModule && first.ToPort < targetModule.InputPorts.Count)
			{
				var inner = targetModule.InputPorts[first.ToPort];
				port.TrySetRange(inner.Min, inner.Max, inner.Step);
			}
			// Otherwise widen the range to fit the value flowing in now, so collapsing changes nothing.
			// 0-1 signals (knobs, audio levels, LFOs) already fit the default range, which maps them one-to-one.
			else if (port.IsNumeric && !INormalizedOutput.IsNormalized(GetNode(source.From.ToString()), source.FromPort))
			{
				Variant current = (GetNode(source.From.ToString()) as IGraphNode)?.GetOutputData(source.FromPort) ?? default;
				if (current.VariantType is not (Variant.Type.Float or Variant.Type.Int) && target is ShaderNode shader)
					current = shader.GetParameterValue(first.ToPort); // nothing flowing yet: use the parameter's value
				if (current.VariantType is Variant.Type.Float or Variant.Type.Int) port.FitTo((float)current);
			}
			return port;
		}).ToList();
		var outputPorts = outputSources.Select(source =>
		{
			var node = GetNode<GraphNode>((string)source.From);
			return ModulePort.Create((SlotType)node.GetOutputPortType(source.FromPort), PortLabel(node, source.FromPort, false));
		}).ToList();

		foreach (var c in incoming.Concat(outgoing).Concat(inside))
			DisconnectNode(c.From, c.FromPort, c.To, c.ToPort);

		Vector2 min = new Vector2(selected.Min(n => n.PositionOffset.X), selected.Min(n => n.PositionOffset.Y));
		float width = selected.Max(n => n.PositionOffset.X + n.Size.X) - min.X;
		var module = (ModuleNode)CreateNode(ModuleType);
		AddChild(module, true);
		module.PositionOffset = min;
		module.SetResolution(outputResolution);
		module.SetPorts(inputPorts, outputPorts);

		// Move the live nodes (keeping all their state) into the inner graph
		var inner = module.InnerGraph;
		var names = new System.Collections.Generic.Dictionary<StringName, StringName>();
		Vector2 innerOrigin = new Vector2(500, 40); // right of the Inputs node (adjusted once laid out)
		foreach (var node in selected)
		{
			node.Selected = false;
			Vector2 position = node.PositionOffset - min + innerOrigin;
			var oldName = node.Name;
			RemoveChild(node);
			inner.AddChild(node, true);
			node.PositionOffset = position;
			names[oldName] = node.Name;
		}
		module.Outputs.PositionOffset = new Vector2(innerOrigin.X + width + 80, innerOrigin.Y);

		foreach (var c in inside)
			inner.ConnectNode(names[c.From], c.FromPort, names[c.To], c.ToPort);
		for (int i = 0; i < inputSources.Count; i++)
		{
			ConnectNode(inputSources[i].From, inputSources[i].FromPort, module.Name, i);
			foreach (var c in incoming.Where(c => (c.From, c.FromPort) == inputSources[i]))
				inner.ConnectNode(module.Inputs.Name, i, names[c.To], c.ToPort);
		}
		for (int i = 0; i < outputSources.Count; i++)
		{
			inner.ConnectNode(names[outputSources[i].From], outputSources[i].FromPort, module.Outputs.Name, i);
			foreach (var c in outgoing.Where(c => (c.From, c.FromPort) == outputSources[i]))
				ConnectNode(module.Name, i, c.To, c.ToPort);
		}
		inner.ReorderNodesByConnections();
		ReorderNodesByConnections();
		// The Inputs node's width (range fields, long labels) is only known once its graph is
		// shown and laid out, so the navigator spaces the moved nodes on first entry
		module.PendingClearOfInputs = selected.ToList();
		module.Selected = true;
		return module;
	}

	public static void KeepClearOfInputs(ModuleNode module, List<GraphNode> moved)
	{
		if (!IsInstanceValid(module) || !IsInstanceValid(module.Inputs)) return;
		var nodes = moved.Where(node => IsInstanceValid(node) && node.GetParent() == module.InnerGraph).ToList();
		if (nodes.Count == 0) return;
		float inputsRight = module.Inputs.PositionOffset.X + module.Inputs.Size.X;
		float shift = inputsRight + 60 - nodes.Min(node => node.PositionOffset.X);
		if (shift <= 0) return;
		foreach (var node in nodes) node.PositionOffset += new Vector2(shift, 0);
		module.Outputs.PositionOffset += new Vector2(shift, 0);
	}

	// ---- Saving and loading graph contents

	public Godot.Collections.Dictionary SerializeGraph() => SerializeNodes(GetChildren().OfType<GraphNode>());

	/// <summary>Some nodes and the wires between them, in the format SerializeGraph saves.</summary>
	public Godot.Collections.Dictionary SerializeNodes(IEnumerable<GraphNode> subset)
	{
		var nodes = new Godot.Collections.Array();
		var saved = new HashSet<StringName>();
		foreach (var node in subset.Where(n => n.HasMeta(TypeMeta)))
		{
			var entry = new Godot.Collections.Dictionary
			{
				["type"] = (string)node.GetMeta(TypeMeta),
				["name"] = node.Name.ToString(),
				["position"] = GraphIO.ToArray(node.PositionOffset),
			};
			if (node is ISerializableNode serializable) entry["data"] = serializable.Save();
			nodes.Add(entry);
			saved.Add(node.Name);
		}
		var connections = new Godot.Collections.Array();
		foreach (var c in GetConnections().Where(c => saved.Contains(c.From) && saved.Contains(c.To)))
		{
			connections.Add(new Godot.Collections.Dictionary
			{
				["from"] = c.From.ToString(), ["from_port"] = c.FromPort,
				["to"] = c.To.ToString(), ["to_port"] = c.ToPort,
			});
		}
		return new Godot.Collections.Dictionary { ["nodes"] = nodes, ["connections"] = connections };
	}

	// ---- Copy, cut and paste

	/// <summary>Marks clipboard text as WavyBoi nodes.</summary>
	private const string ClipboardMarker = "wavyboi_nodes";
	/// <summary>The last copy, for when the system clipboard isn't available (or was overwritten).</summary>
	private static string clipboardFallback;

	/// <summary>Selected nodes that can be copied: not the output bus or a Module's own Inputs/Outputs.</summary>
	private IEnumerable<GraphNode> GetCopyableSelection() => GetCollapsibleSelection();

	private string SerializeSelection()
	{
		var selection = GetCopyableSelection().ToList();
		if (selection.Count == 0) return null;
		var data = SerializeNodes(selection);
		data[ClipboardMarker] = 1;
		return Json.Stringify(data);
	}

	/// <summary>Copy the selected nodes (and the wires between them) to the clipboard.</summary>
	public bool CopySelection()
	{
		string json = SerializeSelection();
		if (json == null) return false;
		clipboardFallback = json;
		DisplayServer.ClipboardSet(json);
		return true;
	}

	/// <summary>Copy the selected nodes, then delete them.</summary>
	public void CutSelection()
	{
		var selection = GetCopyableSelection().ToList();
		if (CopySelection()) DeleteNodes(selection);
	}

	/// <summary>Copy the selected nodes in place (a little offset), leaving the clipboard alone.</summary>
	public List<GraphNode> DuplicateSelection()
	{
		var selection = GetCopyableSelection().ToList();
		string json = SerializeSelection();
		if (json == null) return new List<GraphNode>();
		var at = new Vector2(selection.Min(n => n.PositionOffset.X), selection.Min(n => n.PositionOffset.Y)) + new Vector2(40, 40);
		return PasteNodes((Godot.Collections.Dictionary)Json.ParseString(json), at);
	}

	/// <summary>The copied nodes on the clipboard (system clipboard first), or null.</summary>
	private static Godot.Collections.Dictionary ReadClipboard()
	{
		foreach (string text in new[] { DisplayServer.ClipboardGet(), clipboardFallback })
		{
			if (string.IsNullOrEmpty(text) || !text.Contains(ClipboardMarker)) continue;
			var parsed = Json.ParseString(text);
			if (parsed.VariantType == Variant.Type.Dictionary && ((Godot.Collections.Dictionary)parsed).ContainsKey(ClipboardMarker))
				return (Godot.Collections.Dictionary)parsed;
		}
		return null;
	}

	/// <summary>Where Ctrl+V puts nodes: under the mouse, in graph coordinates.</summary>
	private Vector2 MousePastePosition() => ToGraphPosition(GetLocalMousePosition());

	/// <summary>Paste the clipboard's nodes with their top-left at a graph position; returns them.</summary>
	public List<GraphNode> PasteClipboard(Vector2 at)
	{
		var data = ReadClipboard();
		return data == null ? new List<GraphNode>() : PasteNodes(data, at);
	}

	/// <summary>
	/// Add copies of serialized nodes (new names, the wires between them kept), placed with their
	/// top-left at a graph position, and select them. Returns the new nodes.
	/// </summary>
	public List<GraphNode> PasteNodes(Godot.Collections.Dictionary data, Vector2 at)
	{
		var pasted = new List<GraphNode>();
		if (!data.ContainsKey("nodes")) return pasted;
		var entries = ((Godot.Collections.Array)data["nodes"]).Select(e => (Godot.Collections.Dictionary)e)
			.Where(e => (string)e["type"] is not (InputsType or OutputsType or OutputBusType)).ToList();
		if (entries.Count == 0) return pasted;
		var positions = entries.Select(e => GraphIO.ToVector2(e["position"])).ToList();
		var topLeft = new Vector2(positions.Min(p => p.X), positions.Min(p => p.Y));

		var names = new System.Collections.Generic.Dictionary<string, StringName>();
		for (int i = 0; i < entries.Count; i++)
		{
			var entry = entries[i];
			var node = CreateNode((string)entry["type"]);
			if (node == null) continue;
			node.Name = (string)entry["name"];
			AddChild(node, true); // renamed if the name is taken
			(node as IResolutionDependent)?.SetResolution(outputResolution);
			node.PositionOffset = at + positions[i] - topLeft;
			if (entry.ContainsKey("data") && node is ISerializableNode serializable)
				serializable.Load((Godot.Collections.Dictionary)entry["data"]);
			names[(string)entry["name"]] = node.Name;
			pasted.Add(node);
		}
		if (data.ContainsKey("connections"))
		{
			foreach (Godot.Collections.Dictionary c in (Godot.Collections.Array)data["connections"])
			{
				if (names.TryGetValue((string)c["from"], out var from) && names.TryGetValue((string)c["to"], out var to))
					ConnectNode(from, (int)c["from_port"], to, (int)c["to_port"]);
			}
		}
		ReorderNodesByConnections();
		foreach (var node in GetChildren().OfType<GraphNode>()) node.Selected = pasted.Contains(node);
		return pasted;
	}

	public void LoadGraph(Godot.Collections.Dictionary graph)
	{
		var names = new System.Collections.Generic.Dictionary<string, StringName>();
		foreach (Godot.Collections.Dictionary entry in (Godot.Collections.Array)graph["nodes"])
		{
			string type = (string)entry["type"];
			if (LegacyTypeKeys.TryGetValue(type, out var renamed)) type = renamed;
			GraphNode node;
			// A Module's Inputs/Outputs nodes already exist; just restore their position
			if (type == InputsType) node = GetChildren().OfType<InputsNode>().FirstOrDefault();
			else if (type == OutputBusType) node = visualBusNode;
			else if (type == OutputsType) node = GetChildren().OfType<OutputsNode>().FirstOrDefault();
			else
			{
				node = CreateNode(type);
				if (node == null) continue;
				node.Name = (string)entry["name"];
				AddChild(node, true);
				(node as IResolutionDependent)?.SetResolution(outputResolution);
			}
			if (node == null) continue;
			node.PositionOffset = GraphIO.ToVector2(entry["position"]);
			if (entry.ContainsKey("data") && node is ISerializableNode serializable)
				serializable.Load((Godot.Collections.Dictionary)entry["data"]);
			names[(string)entry["name"]] = node.Name;
		}
		foreach (Godot.Collections.Dictionary c in (Godot.Collections.Array)graph["connections"])
		{
			if (!names.TryGetValue((string)c["from"], out var from) || !names.TryGetValue((string)c["to"], out var to)) continue;
			int toPort = (int)c["to_port"];
			// A shader whose inputs changed since the file was saved
			if (GetNodeOrNull(to.ToString()) is ShaderNode shader) toPort = shader.MapSavedInputPort(toPort);
			if (toPort >= 0) ConnectNode(from, (int)c["from_port"], to, toPort);
		}
		ReorderNodesByConnections();
	}

    private bool IsOverlapping(GraphNode node, Vector2 testPos)
    {
        Rect2 newRect = new Rect2(testPos, node.Size);
        foreach (var child in GetChildren().OfType<GraphNode>())
        {
            if (child == node) continue;
            if (newRect.Intersects(new Rect2(child.PositionOffset, child.Size)))
                return true;
        }
        return false;
    }

    private IEnumerable<Vector2> GetPointsOnRing(float r, float step)
    {
        // Top and Bottom edges
        for (float x = -r; x <= r; x += step)
        {
            yield return new Vector2(x, -r);
            yield return new Vector2(x, r);
        }
        // Left and Right edges (avoiding corners already covered)
        for (float y = -r + step; y < r; y += step)
        {
            yield return new Vector2(-r, y);
            yield return new Vector2(r, y);
        }
    }

	private void EnableTypeConnections()
	{
		foreach (SlotType slotType in System.Enum.GetValues(typeof(SlotType)))
		{
			AddValidConnectionType((int)SlotType.Generic, (int)slotType);
			AddValidConnectionType((int)slotType, (int)SlotType.Generic);
		}
		// Whole numbers into Float inputs, but only where the node says it reads them as floats
		// (checked in _IsNodeHoverValid)
		AddValidConnectionType((int)SlotType.Integer, (int)SlotType.Float);
	}

	public override bool _IsNodeHoverValid(StringName fromNode, int fromPort, StringName toNode, int toPort)
	{
		if (GetNodeOrNull(fromNode.ToString()) is not GraphNode from || GetNodeOrNull(toNode.ToString()) is not GraphNode to) return true;
		if (from.GetOutputPortType(fromPort) == (int)SlotType.Integer && to.GetInputPortType(toPort) == (int)SlotType.Float)
			return to is FormulaNode;
		return true;
	}

	private void PopulateTypeNames()
	{
		TypeNames.Clear();
		foreach (SlotType slotType in System.Enum.GetValues(typeof(SlotType)))
		{
			TypeNames[(int)slotType] = slotType.ToString();
		}
	}

	// Called every frame. 'delta' is the elapsed time since the previous frame.
	public override void _Process(double delta)
	{
		if (Engine.IsEditorHint()) return;
		PropagateDataThroughGraph();
		// Shader nodes feeding something redraw every frame, on screen or not (see ShaderNode.SetOutputUsed)
		var feeding = GetConnectionList().Select(c => (StringName)c["from_node"]).ToHashSet();
		foreach (var shader in GetChildren().OfType<ShaderNode>()) shader.SetOutputUsed(feeding.Contains(shader.Name));
	}

	/// <summary>
	/// A port was removed from a node: drop its connections (clearing the inputs they fed)
	/// and move connections on later ports down by one so they stay on the same port.
	/// </summary>
	/// <summary>
	/// Move the wires into a node's inputs after its inputs changed: map(old port) gives the new
	/// port, or -1 to drop the wire.
	/// </summary>
	public void RemapInputPorts(StringName node, System.Func<int, int> map)
	{
		var affected = GetConnections().Where(c => c.To == node).ToList();
		foreach (var c in affected) DisconnectNode(c.From, c.FromPort, c.To, c.ToPort);
		foreach (var c in affected)
		{
			int port = map(c.ToPort);
			if (port >= 0) ConnectNode(c.From, c.FromPort, c.To, port);
		}
		ReorderNodesByConnections();
	}

	/// <summary>
	/// Wire fromNode into toNode through a new Frame Buffer (textures) or Register (Float, Integer,
	/// Color) placed between them, so the loop the wire closes runs one frame at a time.
	/// Returns the new node, or null for a type neither can hold.
	/// </summary>
	public GraphNode InsertFeedback(StringName fromNode, int fromSlot, StringName toNode, int toSlot)
	{
		var from = GetNodeOrNull<GraphNode>((string)fromNode);
		var to = GetNodeOrNull<GraphNode>((string)toNode);
		if (from == null || to == null) return null;
		var type = (SlotType)from.GetOutputPortType(fromSlot);
		bool texture = type == SlotType.Texture;
		if (!texture && System.Array.IndexOf(RegisterNode.Types, type) < 0) return null;

		var position = (from.PositionOffset + new Vector2(from.Size.X, 0) + to.PositionOffset) / 2 + new Vector2(0, Mathf.Max(from.Size.Y, to.Size.Y) / 2 + 40);
		var feedback = AddPrimitive(texture ? "Frame Buffer" : "Register", position);
		if (feedback == null) return null;
		if (feedback is RegisterNode register) register.SetType(type);
		OnConnectionRequest(fromNode, fromSlot, feedback.Name, 0);
		OnConnectionRequest(feedback.Name, 0, toNode, toSlot);
		foreach (var node in GetChildren().OfType<GraphNode>()) node.Selected = node == feedback;
		return feedback;
	}

	/// <summary>The value on the wire into this input right now (the source's output), or null if unwired.</summary>
	public Variant? SourceValue(StringName node, int port)
	{
		foreach (var c in GetConnections())
			if (c.To == node && c.ToPort == port)
				return (GetNodeOrNull((string)c.From) as IGraphNode)?.GetOutputData(c.FromPort) ?? default;
		return null;
	}

	/// <summary>Remove every wire out of a node, clearing the inputs they fed.</summary>
	public void DisconnectOutputs(StringName node)
	{
		foreach (var c in GetConnections().Where(c => c.From == node))
		{
			DisconnectNode(c.From, c.FromPort, c.To, c.ToPort);
			(GetNodeOrNull((string)c.To) as IGraphNode)?.SetInputData(c.ToPort, default);
		}
		ReorderNodesByConnections();
	}

	public void RemovePortConnections(StringName node, int port, bool isInput)
	{
		var affected = GetConnections()
			.Where(c => isInput ? c.To == node && c.ToPort >= port : c.From == node && c.FromPort >= port)
			.ToList();
		// Disconnect everything first so shifted connections can't collide with ones not yet moved
		foreach (var c in affected) DisconnectNode(c.From, c.FromPort, c.To, c.ToPort);
		foreach (var c in affected)
		{
			int p = isInput ? c.ToPort : c.FromPort;
			if (p == port)
			{
				if (!isInput) (GetNodeOrNull((string)c.To) as IGraphNode)?.SetInputData(c.ToPort, default);
				continue;
			}
			if (isInput) ConnectNode(c.From, c.FromPort, c.To, c.ToPort - 1);
			else ConnectNode(c.From, c.FromPort - 1, c.To, c.ToPort);
		}
		ReorderNodesByConnections();
	}

	private void OnInputSlotDelete(StringName toNode, int index)
	{
		var connections = GetConnectionList();
		var connectionsToRemove = new System.Collections.Generic.List<Godot.Collections.Dictionary>();
		var connectionsToModify = new System.Collections.Generic.List<Godot.Collections.Dictionary>();

		// 1. Find connections to delete (toNode matches and toSlot equals the deleted index)
		// 2. Find connections to modify (toNode matches and toSlot is higher than deleted index)
		foreach (Godot.Collections.Dictionary connection in connections)
		{
			if ((StringName)connection["to_node"] == toNode)
			{
				int toSlot = (int)connection["to_port"];
				if (toSlot == index)
				{
					connectionsToRemove.Add(connection);
				}
				else if (toSlot > index)
				{
					connectionsToModify.Add(connection);
				}
			}
		}

		// Delete connections at the deleted index
		foreach (Godot.Collections.Dictionary connection in connectionsToRemove)
		{
			DisconnectNode(
				(StringName)connection["from_node"],
				(int)connection["from_port"],
				(StringName)connection["to_node"],
				(int)connection["to_port"]
			);
		}

		// Decrement connections that are higher than the deleted index
		foreach (Godot.Collections.Dictionary connection in connectionsToModify)
		{
			StringName fromNode = (StringName)connection["from_node"];
			int fromSlot = (int)connection["from_port"];
			int toSlot = (int)connection["to_port"];

			// Disconnect the old connection
			DisconnectNode(fromNode, fromSlot, toNode, toSlot);
			// Reconnect at the decremented slot
			ConnectNode(fromNode, fromSlot, toNode, toSlot - 1);
		}
	}

	private void OnConnectionRequest(StringName fromNode, long fromSlot, StringName toNode, long toSlot)
	{
		// A loop (including a node into itself) can't be evaluated within a frame: put a one-frame
		// delay in it (a Frame Buffer for textures, a Register for values)
		if (WouldCreateCycle(fromNode, toNode))
		{
			InsertFeedback(fromNode, (int)fromSlot, toNode, (int)toSlot);
			return;
		}

		// Inputs that can't be wired together (Period / Frequency): connecting one unwires the others
		var exclusive = (GetNodeOrNull((string)toNode) as IExclusiveInputs)?.ExclusiveWith((int)toSlot).ToHashSet() ?? new HashSet<int>();
		// Check if the destination port already has a connection
		foreach (Godot.Collections.Dictionary connection in GetConnectionList())
		{
			int connectedPort = (int)connection["to_port"];
			if ((StringName)connection["to_node"] == toNode && exclusive.Contains(connectedPort))
			{
				DisconnectNode((StringName)connection["from_node"], (int)connection["from_port"], toNode, connectedPort);
				(GetNode((string)toNode) as IGraphNode)?.SetInputData(connectedPort, default);
				continue;
			}
			if ((StringName)connection["to_node"] == toNode && (int)connection["to_port"] == (int)toSlot)
			{
				// Remove the old connection first
				DisconnectNode(
					(StringName)connection["from_node"], 
					(int)connection["from_port"], 
					(StringName)connection["to_node"], 
					(int)connection["to_port"]
				);
			}
		}

    	ConnectNode(fromNode, (int)fromSlot, toNode, (int)toSlot);
		ReorderNodesByConnections();
	}

	/// <summary>
	/// A Frame Buffer's or Register's output is last frame's input, so wires out of one don't make
	/// this frame depend on anything: loops through one are allowed feedback, not cycles.
	/// </summary>
	private bool IsFeedback(StringName node) => GetNodeOrNull((string)node) is IFeedbackNode;

	private bool WouldCreateCycle(StringName fromNode, StringName toNode)
	{
		if (IsFeedback(fromNode)) return false;
		// A cycle exists if fromNode is already reachable downstream of toNode (not through a buffer)
		var connections = GetConnectionList().Where(c => !IsFeedback((StringName)c["from_node"])).ToList();
		var visited = new HashSet<StringName>();
		var stack = new Stack<StringName>();
		stack.Push(toNode);
		while (stack.Count > 0)
		{
			var current = stack.Pop();
			if (current == fromNode) return true;
			if (!visited.Add(current)) continue;
			foreach (Godot.Collections.Dictionary connection in connections)
			{
				if ((StringName)connection["from_node"] == current)
					stack.Push((StringName)connection["to_node"]);
			}
		}
		return false;
	}

	private void OnDisconnectionRequest(StringName fromNode, long fromSlot, StringName toNode, long toSlot)
	{
		DisconnectNode(fromNode, (int)fromSlot, toNode, (int)toSlot);
		(GetNode((string)toNode) as IGraphNode)?.SetInputData((int)toSlot, default); // Clear input data on disconnect
		ReorderNodesByConnections();
	}

	public void ReorderNodesByConnections()
    {
        var connections = GetConnectionList();
        var nodes = GetChildren().OfType<GraphNode>().ToList();
        
        // 1. Build dependency maps
        var adjacency = new System.Collections.Generic.Dictionary<string, List<string>>();
        var inDegree = new System.Collections.Generic.Dictionary<string, int>();

        foreach (var node in nodes)
        {
            adjacency[node.Name] = new List<string>();
            inDegree[node.Name] = 0;
        }

        foreach (Godot.Collections.Dictionary conn in connections)
        {
            string from = (string)conn["from_node"];
            string to = (string)conn["to_node"];
            if (!adjacency.ContainsKey(from) || !inDegree.ContainsKey(to)) continue;
            if (IsFeedback(from)) continue; // feedback, not a dependency

            adjacency[from].Add(to);
            inDegree[to]++;
        }

        // 2. Kahn's Algorithm (Topological Sort)
        var queue = new Queue<string>(inDegree.Where(kvp => kvp.Value == 0).Select(kvp => kvp.Key));
        var sortedNames = new List<string>();

        while (queue.Count > 0)
        {
            var u = queue.Dequeue();
            sortedNames.Add(u);

            foreach (var v in adjacency[u])
            {
                inDegree[v]--;
                if (inDegree[v] == 0) queue.Enqueue(v);
            }
        }

        // 3. Apply the new order to the Scene Tree
        for (int i = 0; i < sortedNames.Count; i++)
        {
            var node = GetNode<GraphNode>(sortedNames[i]);
            MoveChild(node, i); // Reorders node in the hierarchy
        }
    }

    public void PropagateDataThroughGraph()
    {
        // Children are kept in topological order by ReorderNodesByConnections, so walking
        // connections in source-node order lets values flow through chains in one frame
        var connections = GetConnectionList()
            .OrderBy(connection => GetNodeOrNull((string)connection["from_node"])?.GetIndex() ?? int.MaxValue);
        foreach (Godot.Collections.Dictionary connection in connections)
        {
            string fromNodeName = (string)connection["from_node"];
            string toNodeName = (string)connection["to_node"];
            int fromSlot = (int)connection["from_port"];
            int toSlot = (int)connection["to_port"];

            var fromNode = GetNodeOrNull(fromNodeName) as IGraphNode;
            var toNode = GetNodeOrNull(toNodeName) as IGraphNode;

            if (fromNode == null || toNode == null) continue;

            // Get output from source and pass to destination
            Variant outputData = fromNode.GetOutputData(fromSlot);
            // Module inputs map a 0-1 signal (knob, audio level, LFO...) onto their range, and clamp everything else
            if (toNode is ModuleNode module)
            {
                module.SetInput(toSlot, outputData, normalized: INormalizedOutput.IsNormalized(fromNode, fromSlot));
                // A knob snaps to the steps of the input it drives
                if (fromNode is KnobNode knob && toSlot < module.InputPorts.Count) knob.SetTarget(module.InputPorts[toSlot]);
            }
            else toNode.SetInputData(toSlot, outputData);
        }
    }
}
