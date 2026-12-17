using Godot;
using System.Linq;

/// <summary>
/// Editor for the output bus's cue list: one row per cue (start time, fade length, a weight per
/// bus), plus Play / Stop to preview the automation live. Edits apply straight away.
/// </summary>
public partial class BusCuesWindow : Window
{
	private readonly VisualBusNode busNode;
	private GridContainer grid;
	private Button playButton;
	private Label timeLabel;
	private Label lengthLabel;

	public BusCuesWindow() { }   // Godot needs one to rebuild the script after a reload

	public BusCuesWindow(VisualBusNode busNode)
	{
		this.busNode = busNode;
		Title = "Bus Cues";
		Size = new Vector2I(640, 420);
		InitialPosition = WindowInitialPosition.CenterMainWindowScreen;
		CloseRequested += QueueFree;
	}

	public override void _Ready()
	{
		var panel = new PanelContainer();
		panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		AddChild(panel);
		var margin = new MarginContainer();
		foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 10);
		panel.AddChild(margin);
		var column = new VBoxContainer();
		margin.AddChild(column);

		column.AddChild(new Label
		{
			Text = "Each cue fades from wherever the buses are when it starts to its own weights. "
				+ "Cues run while rendering (from 0 s) and when you press Play here.",
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
		});

		var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		column.AddChild(scroll);
		grid = new GridContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		scroll.AddChild(grid);

		var buttons = new HBoxContainer();
		column.AddChild(buttons);
		var addButton = new Button { Text = "Add Cue" };
		addButton.Pressed += AddCue;
		buttons.AddChild(addButton);
		playButton = new Button { TooltipText = "Run the cues from 0 s on the live output" };
		playButton.Pressed += () => { if (busNode.CuesPlaying) busNode.StopCues(); else busNode.PlayCues(); };
		buttons.AddChild(playButton);
		timeLabel = new Label();
		buttons.AddChild(timeLabel);
		buttons.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
		lengthLabel = new Label();
		buttons.AddChild(lengthLabel);

		Rebuild();
	}

	public override void _Process(double delta)
	{
		playButton.Text = busNode.CuesPlaying ? "Stop" : "Play";
		timeLabel.Text = busNode.CuesPlaying ? $"{busNode.CueTime:0.0} s" : "";
		// Buses added or removed on the node
		if (grid.Columns != 3 + busNode.BusCount) Rebuild();
	}

	private void AddCue()
	{
		var cues = busNode.Cues;
		var cue = new BusCue { At = BusCues.Length(cues), Fade = cues.Count == 0 ? 0 : 5 };
		// Start from the previous cue's mix (or the current one) so only what changes needs typing
		var previous = cues.OrderBy(c => c.At).LastOrDefault();
		var weights = previous?.Weights ?? busNode.CurrentWeights();
		for (int i = 0; i < BusCue.MaxBuses && i < weights.Length; i++) cue.Weights[i] = weights[i];
		cues.Add(cue);
		Rebuild();
	}

	private void Rebuild()
	{
		foreach (var child in grid.GetChildren()) { grid.RemoveChild(child); child.QueueFree(); }
		int busCount = busNode.BusCount;
		grid.Columns = 3 + busCount;
		grid.AddChild(Header("At (s)"));
		grid.AddChild(Header("Fade (s)"));
		for (int b = 0; b < busCount; b++) grid.AddChild(Header($"Bus {b + 1}"));
		grid.AddChild(new Control());

		foreach (var cue in busNode.Cues)
		{
			grid.AddChild(Field(cue.At, 0, 36000, 0.1, " s", v => cue.At = (float)v, "When the cue starts, in seconds"));
			grid.AddChild(Field(cue.Fade, 0, 36000, 0.1, " s", v => cue.Fade = (float)v, "How long it takes to reach its weights (0 = cut)"));
			for (int b = 0; b < busCount; b++)
			{
				int bus = b;
				grid.AddChild(Field(cue.Weights[b] * 100, 0, 100, 1, " %", v => cue.Weights[bus] = (float)v / 100f, $"Bus {b + 1} weight at the end of the fade"));
			}
			var delete = new Button { Text = "✕", TooltipText = "Delete this cue" };
			delete.Pressed += () => { busNode.Cues.Remove(cue); Rebuild(); };
			grid.AddChild(delete);
		}
		UpdateLength();
	}

	private static Label Header(string text) => new() { Text = text, HorizontalAlignment = HorizontalAlignment.Center };

	private SpinBox Field(double value, double min, double max, double step, string suffix, System.Action<double> onChanged, string tooltip)
	{
		var spin = new SpinBox
		{
			MinValue = min, MaxValue = max, Step = step, Value = value, Suffix = suffix,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, TooltipText = tooltip, SelectAllOnFocus = true,
		};
		spin.ValueChanged += v => { onChanged(v); UpdateLength(); };
		return spin;
	}

	private void UpdateLength() =>
		lengthLabel.Text = busNode.Cues.Count == 0 ? "No cues" : $"Cues end at {BusCues.Length(busNode.Cues):0.##} s";
}
