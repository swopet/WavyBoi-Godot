using Godot;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

/// <summary>
/// Input port helpers: hover tooltips that say what each input does (and its suggested range),
/// and right-clicking an unwired input to create a primitive feeding it with its current value.
/// </summary>
public partial class VisualsGraphEdit
{
	// Gap left between a created primitive and the node it feeds, so the wire stays visible
	private const float CreatedInputGap = 60.0f;
	// How close (screen pixels at zoom 1) a right-click must be to a port dot
	private const float PortHitRadius = 12.0f;

	private static string FormatNumber(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

	/// <summary>"Description\nSuggested: min – max" (the range only for numeric inputs).</summary>
	public static string TooltipFor(InputInfo info)
	{
		var lines = new List<string>();
		if (!string.IsNullOrWhiteSpace(info.Description)) lines.Add(info.Description.Trim());
		if (info.Min is float min && info.Max is float max) lines.Add($"Suggested: {FormatNumber(min)} – {FormatNumber(max)}");
		else if (info.Min is float onlyMin) lines.Add($"Suggested: {FormatNumber(onlyMin)} or more");
		return string.Join("\n", lines);
	}

	/// <summary>The row (child control) that carries a slot, as GraphNode counts them.</summary>
	private static Control SlotRow(GraphNode node, int slot) =>
		node.GetChildren().OfType<Control>().ElementAtOrDefault(slot);

	/// <summary>Put each input's tooltip on its row and the row's labels.</summary>
	private static void ApplyInputTooltips(GraphNode node)
	{
		if (node is not IDescribedInputs described) return;
		for (int port = 0; port < node.GetInputPortCount(); port++)
		{
			var info = described.DescribeInput(port);
			if (info.IsEmpty) continue;
			var row = SlotRow(node, node.GetInputPortSlot(port));
			if (row == null) continue;
			string tooltip = TooltipFor(info);
			SetTooltip(row, tooltip);
			foreach (var label in row.FindChildren("*", "Label", true, false).OfType<Label>()) SetTooltip(label, tooltip);
		}

		static void SetTooltip(Control control, string tooltip)
		{
			if (control.TooltipText == tooltip) return;
			control.TooltipText = tooltip;
			// Labels ignore the mouse by default, which would also hide their tooltip
			if (control.MouseFilter == MouseFilterEnum.Ignore) control.MouseFilter = MouseFilterEnum.Pass;
		}
	}

	private GraphNode lastTooltipNode;

	/// <summary>
	/// Mouse events for input ports, from _Input. Returns true if the event was used.
	/// Hovering a node refreshes its input tooltips (rows get rebuilt, so this keeps them current);
	/// hovering a port dot shows that input's tooltip on the node itself.
	/// </summary>
	private bool HandleInputPortEvent(InputEvent @event)
	{
		switch (@event)
		{
			case InputEventMouseMotion motion:
			{
				var node = NodeAtScreen(motion.Position);
				if (node != lastTooltipNode && IsInstanceValid(lastTooltipNode) && lastTooltipNode.HasMeta(PortTooltipMeta))
					ClearPortTooltip(lastTooltipNode);
				lastTooltipNode = node;
				if (node == null) return false;
				ApplyInputTooltips(node);
				int port = InputPortAt(node, motion.Position);
				if (port >= 0 && node is IDescribedInputs described)
				{
					node.TooltipText = TooltipFor(described.DescribeInput(port));
					node.SetMeta(PortTooltipMeta, true);
				}
				else if (node.HasMeta(PortTooltipMeta)) ClearPortTooltip(node);
				return false; // hovering never consumes the event
			}
			case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } click:
			{
				// Hit-test port dots on every node: half of each dot sits outside its node
				foreach (var node in GetChildren().OfType<GraphNode>().Where(n => n.Visible).Reverse())
				{
					int port = InputPortAt(node, click.Position);
					if (port < 0) port = InputRowAt(node, click.Position);
					if (port < 0) continue;
					if (!CreateInputFor(node, port)) return false;
					GetViewport().SetInputAsHandled();
					return true;
				}
				return false;
			}
		}
		return false;
	}

	private const string PortTooltipMeta = "port_tooltip";

	private static void ClearPortTooltip(GraphNode node)
	{
		node.TooltipText = "";
		node.RemoveMeta(PortTooltipMeta);
	}

	private GraphNode NodeAtScreen(Vector2 position) =>
		GetChildren().OfType<GraphNode>().LastOrDefault(node => node.Visible
			&& (node.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, node.Size).Grow(PortHitRadius)).HasPoint(position));

	/// <summary>The input port whose dot is under a screen position, or -1.</summary>
	private int InputPortAt(GraphNode node, Vector2 position)
	{
		var transform = node.GetGlobalTransformWithCanvas();
		float radius = PortHitRadius * Mathf.Max(Zoom, 0.5f);
		for (int port = 0; port < node.GetInputPortCount(); port++)
		{
			if ((transform * node.GetInputPortPosition(port)).DistanceTo(position) <= radius) return port;
		}
		return -1;
	}

	/// <summary>
	/// The input whose row label is under a screen position, or -1. Only labels count: right-clicking
	/// a text field or button should still do what it normally does.
	/// </summary>
	private static int InputRowAt(GraphNode node, Vector2 position)
	{
		for (int port = 0; port < node.GetInputPortCount(); port++)
		{
			var row = SlotRow(node, node.GetInputPortSlot(port));
			if (row == null) continue;
			var labels = row is Label ? new[] { (Label)row } : row.FindChildren("*", "Label", true, false).OfType<Label>().ToArray();
			if (labels.Any(label => label.IsVisibleInTree()
				&& (label.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, label.Size)).HasPoint(position)))
				return port;
		}
		return -1;
	}

	private bool IsInputConnected(GraphNode node, int port) =>
		GetConnectionList().Any(c => (StringName)c["to_node"] == node.Name && (int)c["to_port"] == port);

	/// <summary>
	/// Create a primitive that feeds an unwired input its current value, placed just left of the
	/// node and wired in. False (nothing done) if the input is wired or no primitive fits it.
	/// Module numeric inputs get a Knob (its 0–1 covers the input's range); other Float and
	/// Integer inputs get a Float or Integer.
	/// </summary>
	public bool CreateInputFor(GraphNode node, int port)
	{
		if (node is not IDescribedInputs described || IsInputConnected(node, port)) return false;
		var type = (SlotType)node.GetInputPortType(port);
		Variant current = described.GetCurrentInputValue(port);
		bool numeric = current.VariantType is Variant.Type.Float or Variant.Type.Int;

		string primitive;
		Godot.Collections.Dictionary data;
		if (node is ModuleNode module && port < module.InputPorts.Count && module.InputPorts[port].IsNumeric)
		{
			var p = module.InputPorts[port];
			float value = numeric ? (float)current : p.Min;
			primitive = "Knob";
			data = new() { ["value"] = Mathf.Clamp((value - p.Min) / (p.Max - p.Min), 0.0f, 1.0f) };
		}
		else if (type == SlotType.Float && numeric)
		{
			primitive = "Float";
			data = new() { ["value"] = (float)current };
		}
		else if (type == SlotType.Integer && numeric)
		{
			primitive = "Integer";
			data = new() { ["value"] = Mathf.RoundToInt((float)current) };
		}
		else return false;

		var created = CreateNode(PrimitivePrefix + primitive);
		if (created == null) return false;
		AddChild(created, true);
		(created as ISerializableNode)?.Load(data);
		created.PositionOffset = node.PositionOffset - new Vector2(created.GetCombinedMinimumSize().X + CreatedInputGap, 0);
		OnConnectionRequest(created.Name, 0, node.Name, port);
		// Ports and sizes are only laid out after the next sort: line the wire up then
		Callable.From(() => PlaceCreatedInput(created, node, port)).CallDeferred();
		return true;
	}

	/// <summary>Put a created input left of its target, its output level with the input, clear of other nodes.</summary>
	private void PlaceCreatedInput(GraphNode created, GraphNode target, int port)
	{
		if (!IsInstanceValid(created) || !IsInstanceValid(target)) return;
		created.ResetSize();
		Vector2 size = created.GetCombinedMinimumSize();
		float outputY = created.GetOutputPortCount() > 0 ? created.GetOutputPortPosition(0).Y : size.Y / 2;
		var ideal = new Vector2(
			target.PositionOffset.X - size.X - CreatedInputGap,
			target.PositionOffset.Y + target.GetInputPortPosition(port).Y - outputY);
		// Nearest free spot: try small vertical nudges first, then step further left
		const float step = 10.0f;
		for (float dx = 0; dx <= 600; dx += step * 4)
		{
			for (int i = 0; i <= 30; i++)
			{
				float dy = (i + 1) / 2 * step * (i % 2 == 0 ? 1 : -1);
				var position = ideal + new Vector2(-dx, dy);
				if (!IsOverlapping(created, position, size))
				{
					created.PositionOffset = position;
					return;
				}
			}
		}
		created.PositionOffset = ideal;
	}

	private bool IsOverlapping(GraphNode node, Vector2 position, Vector2 size)
	{
		var rect = new Rect2(position, size).Grow(4);
		return GetChildren().OfType<GraphNode>().Any(other => other != node && other.Visible
			&& rect.Intersects(new Rect2(other.PositionOffset, other.Size)));
	}
}
