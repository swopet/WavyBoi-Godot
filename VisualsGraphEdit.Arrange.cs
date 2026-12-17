using Godot;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Arrange Graph: a layered ("Sugiyama") layout. Signal flows left to right in columns:
/// media and other texture sources start at the left, the output bus (or a Module's Outputs)
/// takes the last column on its own, and value nodes (Float, Knob, LFO, Gradient...) sit in the column
/// just before the first node they feed. Wires that skip columns get invisible waypoints so
/// they take space and can be untangled. Within a column, nodes are ordered to cut down wire
/// crossings, then moved up or down so their wires run as straight as they can without overlapping.
/// </summary>
public partial class VisualsGraphEdit
{
	private const float ArrangeColumnGap = 120f;
	private const float ArrangeRowGap = 40f;
	private const float WaypointHeight = 24f;

	private Dictionary<StringName, Vector2> positionsBeforeArrange;
	private Tween arrangeTween;

	public bool CanUndoArrange => positionsBeforeArrange != null;

	// A node in the layout: a real GraphNode, or a waypoint on a wire that skips columns
	private sealed class LayoutItem
	{
		public GraphNode Node;          // null for a waypoint
		public int Layer;
		public float Order;             // position in its column, as a sort key
		public float Y;
		public float Height;
		public float Width;
		public float OriginalY;
		public readonly List<Link> Up = new();    // links to the column on the left
		public readonly List<Link> Down = new();  // links to the column on the right
	}

	// One wire segment between neighbouring columns, with the port heights at each end
	private sealed record Link(LayoutItem Left, float LeftPortY, LayoutItem Right, float RightPortY);

	/// <summary>Lay the graph out left to right; the old positions are kept for Undo Arrange.</summary>
	public void ArrangeGraph()
	{
		var allNodes = GetChildren().OfType<GraphNode>().Where(n => n.Visible).ToList();
		if (allNodes.Count < 2) return;
		var visible = allNodes.Select(n => n.Name).ToHashSet();
		var allWires = GetConnectionList()
			.Select(c => (From: (StringName)c["from_node"], FromPort: (int)c["from_port"], To: (StringName)c["to_node"], ToPort: (int)c["to_port"]))
			.Where(w => visible.Contains(w.From) && visible.Contains(w.To) && w.From != w.To)
			.ToList();
		// Unwired nodes go in a row underneath instead of stretching a column
		var wired = allWires.SelectMany(w => new[] { w.From, w.To }).ToHashSet();
		var nodes = allNodes.Where(n => wired.Contains(n.Name) || IsLastColumn(n)).ToList();
		var loose = allNodes.Where(n => !nodes.Contains(n)).OrderBy(n => n.PositionOffset.X).ToList();
		var items = nodes.ToDictionary(n => n.Name, n => new LayoutItem
		{
			Node = n, Height = n.Size.Y, Width = n.Size.X, OriginalY = n.PositionOffset.Y,
		});

		// Leave out the wires that close a feedback loop (out of a Frame Buffer / Register and back
		// round to where it was fed from); its other outputs are ordinary wires
		var forward = allWires.Where(w => !IsFeedback(w.From)).ToList();
		var wires = allWires.Where(w => items.ContainsKey(w.From) && items.ContainsKey(w.To)
			&& !(IsFeedback(w.From) && Reaches(forward, w.To, w.From))).ToList();

		AssignLayers(nodes, items, wires);

		// Columns, with waypoints on wires that skip columns
		int layerCount = items.Values.Max(i => i.Layer) + 1;
		var columns = Enumerable.Range(0, layerCount).Select(_ => new List<LayoutItem>()).ToList();
		foreach (var item in items.Values) columns[item.Layer].Add(item);
		foreach (var w in wires)
		{
			var from = items[w.From];
			var to = items[w.To];
			if (to.Layer <= from.Layer) continue;
			var left = from;
			float leftPortY = from.Node.GetOutputPortPosition(w.FromPort).Y;
			for (int layer = from.Layer + 1; layer < to.Layer; layer++)
			{
				var waypoint = new LayoutItem { Layer = layer, Height = WaypointHeight, OriginalY = from.OriginalY };
				columns[layer].Add(waypoint);
				AddLink(left, leftPortY, waypoint, WaypointHeight / 2);
				left = waypoint;
				leftPortY = WaypointHeight / 2;
			}
			AddLink(left, leftPortY, to, to.Node.GetInputPortPosition(w.ToPort).Y);
		}

		OrderColumns(columns);
		PlaceInColumns(columns);

		// Columns side by side; keep the graph's top-left corner where it was
		var oldTopLeft = new Vector2(allNodes.Min(n => n.PositionOffset.X), allNodes.Min(n => n.PositionOffset.Y));
		float minY = columns.SelectMany(c => c).Min(i => i.Y);
		var targets = new Dictionary<GraphNode, Vector2>();
		float x = oldTopLeft.X;
		foreach (var column in columns)
		{
			foreach (var item in column.Where(i => i.Node != null))
				targets[item.Node] = new Vector2(x, item.Y - minY + oldTopLeft.Y);
			x += column.Select(i => i.Width).DefaultIfEmpty(0).Max() + ArrangeColumnGap;
		}
		float bottom = targets.Count > 0 ? targets.Max(t => t.Value.Y + t.Key.Size.Y) + ArrangeColumnGap : oldTopLeft.Y;
		float looseX = oldTopLeft.X;
		foreach (var node in loose)
		{
			targets[node] = new Vector2(looseX, bottom);
			looseX += node.Size.X + ArrangeRowGap;
		}

		positionsBeforeArrange = allNodes.ToDictionary(n => n.Name, n => n.PositionOffset);
		MoveNodes(targets);
	}

	public void UndoArrange()
	{
		if (positionsBeforeArrange == null) return;
		var targets = new Dictionary<GraphNode, Vector2>();
		foreach (var (name, position) in positionsBeforeArrange)
			if (GetNodeOrNull<GraphNode>(name.ToString()) is GraphNode node) targets[node] = position;
		positionsBeforeArrange = null;
		MoveNodes(targets);
	}

	private void MoveNodes(Dictionary<GraphNode, Vector2> targets)
	{
		arrangeTween?.Kill();
		arrangeTween = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		foreach (var (node, position) in targets)
			arrangeTween.TweenProperty(node, "position_offset", position, 0.35);
	}

	private static bool Reaches(List<(StringName From, int FromPort, StringName To, int ToPort)> wires, StringName start, StringName goal)
	{
		var seen = new HashSet<StringName> { start };
		var queue = new Queue<StringName>(seen);
		while (queue.Count > 0)
		{
			var n = queue.Dequeue();
			if (n == goal) return true;
			foreach (var w in wires) if (w.From == n && seen.Add(w.To)) queue.Enqueue(w.To);
		}
		return false;
	}

	private static void AddLink(LayoutItem left, float leftPortY, LayoutItem right, float rightPortY)
	{
		var link = new Link(left, leftPortY, right, rightPortY);
		left.Down.Add(link);
		right.Up.Add(link);
	}

	private void AssignLayers(List<GraphNode> nodes, Dictionary<StringName, LayoutItem> items,
		List<(StringName From, int FromPort, StringName To, int ToPort)> wires)
	{
		var preds = nodes.ToDictionary(n => n.Name, _ => new List<StringName>());
		var succs = nodes.ToDictionary(n => n.Name, _ => new List<StringName>());
		foreach (var w in wires)
		{
			if (IsLastColumn(items[w.From].Node)) continue;   // nothing goes after the output
			succs[w.From].Add(w.To);
			preds[w.To].Add(w.From);
		}

		// Topological order (anything left in a cycle goes last, in graph order)
		var inDegree = preds.ToDictionary(p => p.Key, p => p.Value.Count);
		var queue = new Queue<StringName>(nodes.Select(n => n.Name).Where(n => inDegree[n] == 0));
		var order = new List<StringName>();
		while (queue.Count > 0)
		{
			var n = queue.Dequeue();
			order.Add(n);
			foreach (var s in succs[n]) if (--inDegree[s] == 0) queue.Enqueue(s);
		}
		order.AddRange(nodes.Select(n => n.Name).Where(n => !order.Contains(n)));

		// As far left as the wires allow
		foreach (var n in order)
			items[n].Layer = items[n].Node is InputsNode ? 0 : preds[n].Select(p => items[p].Layer + 1).DefaultIfEmpty(0).Max();

		// Value nodes (no texture output, or a Gradient) move right, to just before the first node
		// they feed, so a Float sits beside its shader rather than off at the far left
		for (int i = order.Count - 1; i >= 0; i--)
		{
			var item = items[order[i]];
			if (succs[order[i]].Count == 0 || item.Node is InputsNode) continue;
			if (HasTextureOutput(item.Node) && item.Node is not GradientNode) continue;
			item.Layer = Mathf.Max(item.Layer, succs[order[i]].Min(s => items[s].Layer) - 1);
		}

		// The output bus (or a Module's Outputs) alone in the last column
		int last = items.Values.Where(i => !IsLastColumn(i.Node)).Select(i => i.Layer).DefaultIfEmpty(-1).Max() + 1;
		foreach (var item in items.Values.Where(i => IsLastColumn(i.Node))) item.Layer = last;
	}

	private bool IsLastColumn(GraphNode node) => node == visualBusNode || node is OutputsNode;

	private static bool HasTextureOutput(GraphNode node) =>
		Enumerable.Range(0, node.GetOutputPortCount()).Any(p => node.GetOutputPortType(p) == (int)SlotType.Texture);

	// ---- Order within columns: barycenter sweeps, keeping the order with the fewest crossings

	private static void OrderColumns(List<List<LayoutItem>> columns)
	{
		// Start from the current top-to-bottom order, so a run on a tidy graph changes little
		foreach (var column in columns)
		{
			column.Sort((a, b) => a.OriginalY.CompareTo(b.OriginalY));
			Renumber(column);
		}
		var best = columns.Select(c => c.ToList()).ToList();
		int bestCrossings = CountCrossings(columns);
		for (int pass = 0; pass < 12 && bestCrossings > 0; pass++)
		{
			bool rightward = pass % 2 == 0;
			var sequence = rightward ? Enumerable.Range(1, columns.Count - 1) : Enumerable.Range(0, columns.Count - 1).Reverse();
			foreach (int c in sequence)
			{
				foreach (var item in columns[c])
				{
					var links = rightward ? item.Up : item.Down;
					if (links.Count == 0) continue;   // keeps its place
					item.Order = links.Average(l => rightward
						? l.Left.Order + PortFraction(l.LeftPortY, l.Left)
						: l.Right.Order + PortFraction(l.RightPortY, l.Right));
				}
				columns[c] = columns[c].OrderBy(i => i.Order).ToList();
				Renumber(columns[c]);
			}
			int crossings = CountCrossings(columns);
			if (crossings < bestCrossings)
			{
				bestCrossings = crossings;
				best = columns.Select(col => col.ToList()).ToList();
			}
		}
		for (int c = 0; c < columns.Count; c++)
		{
			columns[c] = best[c];
			Renumber(columns[c]);
		}
	}

	private static void Renumber(List<LayoutItem> column)
	{
		for (int i = 0; i < column.Count; i++) column[i].Order = i;
	}

	private static float PortFraction(float portY, LayoutItem item) =>
		item.Height > 0 ? Mathf.Clamp(portY / item.Height, 0f, 0.99f) : 0.5f;

	private static int CountCrossings(List<List<LayoutItem>> columns)
	{
		int total = 0;
		foreach (var column in columns)
		{
			var links = column.SelectMany(i => i.Down)
				.Select(l => (A: l.Left.Order + PortFraction(l.LeftPortY, l.Left), B: l.Right.Order + PortFraction(l.RightPortY, l.Right)))
				.ToList();
			for (int i = 0; i < links.Count; i++)
				for (int j = i + 1; j < links.Count; j++)
					if ((links[i].A - links[j].A) * (links[i].B - links[j].B) < 0) total++;
		}
		return total;
	}

	// ---- Heights: pull each node toward the ports it's wired to, without overlaps

	private static void PlaceInColumns(List<List<LayoutItem>> columns)
	{
		foreach (var column in columns)
		{
			float y = 0;
			foreach (var item in column) { item.Y = y; y += item.Height + ArrangeRowGap; }
		}
		for (int pass = 0; pass < 16; pass++)
		{
			bool rightward = pass % 2 == 0;
			var sequence = rightward ? Enumerable.Range(0, columns.Count) : Enumerable.Range(0, columns.Count).Reverse();
			foreach (int c in sequence)
			{
				var column = columns[c];
				// Where each item would like to be: its wires level, both sides counted
				var wanted = column.Select(item =>
				{
					var pulls = item.Up.Select(l => l.Left.Y + l.LeftPortY - l.RightPortY)
						.Concat(item.Down.Select(l => l.Right.Y + l.RightPortY - l.LeftPortY)).ToList();
					return pulls.Count > 0 ? pulls.Average() : item.Y;
				}).ToArray();
				var placed = FitInOrder(wanted, column.Select(i => i.Height).ToArray());
				for (int i = 0; i < column.Count; i++) column[i].Y = placed[i];
			}
		}
	}

	/// <summary>
	/// The heights closest to <paramref name="wanted"/> (least squares) that keep the items in
	/// order with a gap between them: pool-adjacent-violators on the gap-adjusted positions.
	/// </summary>
	private static float[] FitInOrder(float[] wanted, float[] heights)
	{
		int n = wanted.Length;
		var offset = new float[n];
		for (int i = 1; i < n; i++) offset[i] = offset[i - 1] + heights[i - 1] + ArrangeRowGap;
		// Blocks of items that move together: (sum of targets, count)
		var sums = new List<float>();
		var counts = new List<int>();
		for (int i = 0; i < n; i++)
		{
			sums.Add(wanted[i] - offset[i]);
			counts.Add(1);
			while (sums.Count > 1 && sums[^2] / counts[^2] > sums[^1] / counts[^1])
			{
				sums[^2] += sums[^1];
				counts[^2] += counts[^1];
				sums.RemoveAt(sums.Count - 1);
				counts.RemoveAt(counts.Count - 1);
			}
		}
		var result = new float[n];
		int k = 0;
		for (int b = 0; b < sums.Count; b++)
			for (int j = 0; j < counts[b]; j++, k++)
				result[k] = sums[b] / counts[b] + offset[k];
		return result;
	}
}
