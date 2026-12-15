using Godot;
using System;

/// <summary>
/// Outputs 0-1 from a knob. 0 points at 260°, turning clockwise to 1 at -80°
/// (math angles: 0° = right, counter-clockwise positive), leaving the gap at the bottom.
/// Drag up/down or scroll to turn; hold Shift for fine control.
/// Wired into a module's numeric input, it snaps to the steps that input accepts (whole numbers
/// for an Integer input) and shows the value it sends there.
/// </summary>
public partial class KnobNode : GraphNode, IGraphNode, ISerializableNode, INormalizedOutput
{
	public bool IsNormalizedOutput(int port) => port == 0;

	public const float StartAngleDegrees = 260.0f;
	public const float EndAngleDegrees = -80.0f;
	private const float DragPixelsForFullTurn = 200.0f;
	private const float WheelStep = 0.05f;
	private const float FineFactor = 0.1f;

	private static readonly Color FaceColor = new Color(0.25f, 0.25f, 0.25f); // dark grey
	private static readonly Color OutlineColor = Colors.Black;
	private static readonly Color IndicatorColor = new Color(0.95f, 0.95f, 0.95f);

	private const int MaxTicks = 24;

	private float value = 0.0f;      // as turned, before snapping
	private Control dial;
	// The module input it drives, while wired to one (set by the graph every frame)
	private ModulePort target;
	private ulong targetFrame;
	private Label valueLabel;
	private bool dragging = false;

	/// <summary>The output: the turned value, snapped to the target's steps while it has one.</summary>
	public float Value
	{
		get => Snap(value);
		set
		{
			this.value = Mathf.Clamp(value, 0.0f, 1.0f);
			Refresh();
		}
	}

	/// <summary>Spacing of the snap points in 0-1 (0: no snapping).</summary>
	public float SnapInterval =>
		target is { IsNumeric: true } t && t.Max > t.Min && t.Step > 0 && t.Step < t.Max - t.Min ? t.Step / (t.Max - t.Min) : 0.0f;

	/// <summary>
	/// Snap points are Min, Min + Step, ... in the target's units (where ModulePort.Apply lands), plus
	/// the top of the range.
	/// </summary>
	private float Snap(float v)
	{
		float interval = SnapInterval;
		return interval > 0 ? Mathf.Min(Mathf.Round(v / interval) * interval, 1.0f) : v;
	}

	/// <summary>
	/// Called by the graph each frame this knob feeds a module input: snap to its steps. Without a
	/// call for a frame, the knob goes back to a plain 0-1 knob.
	/// </summary>
	public void SetTarget(ModulePort port)
	{
		ulong frame = Engine.GetProcessFrames();
		// Feeding several: snap to the coarsest steps (an Integer input over a Float one)
		var chosen = frame == targetFrame && target != null && Coarseness(target) >= Coarseness(port) ? target : port;
		targetFrame = frame;
		if (chosen == target) return;
		target = chosen;
		Refresh();
	}

	private static float Coarseness(ModulePort p) => p.Max > p.Min ? p.Step / (p.Max - p.Min) : 0.0f;

	public override void _Process(double delta)
	{
		// No longer fed into a module input: back to plain 0-1
		if (target != null && Engine.GetProcessFrames() > targetFrame + 1)
		{
			target = null;
			Refresh();
		}
	}

	private void Refresh()
	{
		if (valueLabel != null)
		{
			float v = Snap(value);
			valueLabel.Text = target is { IsNumeric: true } t
				? (t.Type == SlotType.Integer ? Mathf.RoundToInt((float)t.Apply(v, normalized: true)).ToString() : ModulePort.Format((float)t.Apply(v, normalized: true)))
				: v.ToString("0.00");
			valueLabel.TooltipText = target != null ? $"Sends {valueLabel.Text} to {target.Label} {target.RangeText} (0-1: {v:0.###})" : "";
		}
		dial?.QueueRedraw();
	}

	/// <summary>Knob angle in degrees for a value, stepping clockwise from 260° to -80°.</summary>
	public static float AngleForValue(float v) => Mathf.Lerp(StartAngleDegrees, EndAngleDegrees, Mathf.Clamp(v, 0.0f, 1.0f));

	public override void _Ready()
	{
		Title = "Knob";
		dial = new Control
		{
			CustomMinimumSize = new Vector2(64, 64),
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
			TooltipText = "Drag up/down or scroll to turn (Shift: fine)",
		};
		dial.Draw += DrawDial;
		dial.GuiInput += OnDialInput;
		AddChild(dial);
		valueLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
		AddChild(valueLabel);
		SetSlotEnabledRight(0, true);
		SetSlotTypeRight(0, (int)SlotType.Float);
		Value = value;
	}

	private void DrawDial()
	{
		Vector2 center = dial.Size / 2;
		float radius = Mathf.Min(dial.Size.X, dial.Size.Y) / 2 - 2;
		dial.DrawCircle(center, radius, FaceColor);
		dial.DrawArc(center, radius, 0, Mathf.Tau, 48, OutlineColor, 2.0f, true);
		// Tick marks at the snap points, when there are few enough to read
		float interval = SnapInterval;
		if (interval > 0 && 1.0f / interval <= MaxTicks)
		{
			for (float t = 0; t <= 1.0f + 0.0001f; t += interval)
			{
				float a = Mathf.DegToRad(AngleForValue(Mathf.Min(t, 1.0f)));
				var d = new Vector2(Mathf.Cos(a), -Mathf.Sin(a));
				dial.DrawLine(center + d * (radius - 5), center + d * (radius - 1), IndicatorColor * new Color(1, 1, 1, 0.6f), 1.5f, true);
			}
		}
		// Screen y points down, so flip the sine to keep math angles counter-clockwise
		float angle = Mathf.DegToRad(AngleForValue(Value));
		var direction = new Vector2(Mathf.Cos(angle), -Mathf.Sin(angle));
		dial.DrawLine(center + direction * radius, center + direction * radius / 2, IndicatorColor, 3.0f, true);
	}

	private void OnDialInput(InputEvent @event)
	{
		switch (@event)
		{
			case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
				dragging = button.Pressed;
				dial.AcceptEvent(); // don't let the graph start dragging the node
				break;
			case InputEventMouseMotion motion when dragging:
				float scale = motion.ShiftPressed ? FineFactor : 1.0f;
				// From the turned value, not the snapped one, so slow drags still reach the next step
				Value = value - motion.Relative.Y / DragPixelsForFullTurn * scale; // up turns clockwise
				dial.AcceptEvent();
				break;
			case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel:
				float step = WheelStep * (wheel.ShiftPressed ? FineFactor : 1.0f);
				// Snapping: one tick moves at least one snap point, from where the knob shows
				float interval = SnapInterval;
				if (interval > 0)
				{
					step = Mathf.Max(step, interval);
					Value = Value + (wheel.ButtonIndex == MouseButton.WheelUp ? step : -step);
				}
				else Value += wheel.ButtonIndex == MouseButton.WheelUp ? step : -step;
				dial.AcceptEvent(); // don't zoom the graph
				break;
		}
	}

	Variant IGraphNode.GetOutputData(int outputSlot) => outputSlot == 0 ? Value : default;

	void IGraphNode.SetInputData(int inputSlot, Variant data)
	{
	}

	public Godot.Collections.Dictionary Save() => new() { ["value"] = Value };

	public void Load(Godot.Collections.Dictionary data) => Value = (float)data["value"];
}
