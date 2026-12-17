using Godot;

/// <summary>
/// Project → Render…: renders the project, as it is now, to a folder of PNG frames. Starts a
/// second copy of WavyBoi with Godot's fixed frame rate, so the render doesn't depend on how fast
/// the machine is: it starts fresh (empty frame buffers, videos at their Start, LFOs at 0), runs the
/// output bus's cues, and saves frames from Start to End. This copy keeps running meanwhile.
/// </summary>
public partial class RenderDialog : Window
{
	public sealed class Settings
	{
		public string Folder = "";
		public double Fps = 30, Start = 0, End = 180;

		public Godot.Collections.Dictionary Save() => new() { ["folder"] = Folder, ["fps"] = Fps, ["start"] = Start, ["end"] = End };

		public static Settings Load(Godot.Collections.Dictionary data) => new()
		{
			Folder = (string)data["folder"], Fps = (double)data["fps"], Start = (double)data["start"], End = (double)data["end"],
		};
	}

	private const string JobFile = "user://render/job.json";
	private const string ProgressFile = "user://render/progress.txt";

	private readonly Settings settings;
	private readonly System.Func<Godot.Collections.Dictionary> getProjectData;
	private readonly Vector2I resolution;
	private readonly float cuesLength;

	private LineEdit folderField;
	private SpinBox fpsField, startField, endField;
	private Button renderButton, openButton;
	private ProgressBar progress;
	private Label status;
	private int pid = -1;
	private double pollTimer;

	public RenderDialog() { }   // Godot needs one to rebuild the script after a reload

	public RenderDialog(Settings settings, System.Func<Godot.Collections.Dictionary> getProjectData, Vector2I resolution, float cuesLength, string projectName)
	{
		this.settings = settings;
		this.getProjectData = getProjectData;
		this.resolution = resolution;
		this.cuesLength = cuesLength;
		Title = "Render";
		Size = new Vector2I(560, 300);
		InitialPosition = WindowInitialPosition.CenterMainWindowScreen;
		CloseRequested += () => { if (pid < 0) QueueFree(); else status.Text = "Cancel the render before closing."; };
		if (settings.Folder == "")
			settings.Folder = OS.GetSystemDir(OS.SystemDir.Movies).PathJoin("WavyBoi").PathJoin(GraphIO.SanitizeName(projectName ?? "Untitled"));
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

		var grid = new GridContainer { Columns = 2 };
		column.AddChild(grid);

		grid.AddChild(new Label { Text = "Folder" });
		var folderRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		folderField = new LineEdit { Text = settings.Folder, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		folderField.TextChanged += t => settings.Folder = t;
		folderRow.AddChild(folderField);
		var browse = new Button { Text = "Browse…" };
		browse.Pressed += Browse;
		folderRow.AddChild(browse);
		grid.AddChild(folderRow);

		grid.AddChild(new Label { Text = "Frames per second" });
		fpsField = Spin(settings.Fps, 1, 240, 1, "", v => settings.Fps = v);
		grid.AddChild(fpsField);
		grid.AddChild(new Label { Text = "Start" });
		startField = Spin(settings.Start, 0, 36000, 0.1, " s", v => settings.Start = v);
		startField.TooltipText = "Frames before this are still run (so feedback has its history) but not saved";
		grid.AddChild(startField);
		grid.AddChild(new Label { Text = "End" });
		var endRow = new HBoxContainer();
		endField = Spin(settings.End, 0.1, 36000, 0.1, " s", v => settings.End = v);
		endRow.AddChild(endField);
		if (cuesLength > 0)
		{
			var toCues = new Button { Text = $"Cues end ({cuesLength:0.##} s)", TooltipText = "End when the output bus's cues finish" };
			toCues.Pressed += () => endField.Value = cuesLength;
			endRow.AddChild(toCues);
		}
		grid.AddChild(endRow);
		grid.AddChild(new Label { Text = "Size" });
		grid.AddChild(new Label { Text = $"{resolution.X} × {resolution.Y} (the output resolution)" });

		progress = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		column.AddChild(progress);
		status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
		column.AddChild(status);

		var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
		column.AddChild(buttons);
		openButton = new Button { Text = "Open Folder", Disabled = !DirAccess.DirExistsAbsolute(settings.Folder) };
		openButton.Pressed += () => OS.ShellOpen(settings.Folder);
		buttons.AddChild(openButton);
		renderButton = new Button { Text = "Render" };
		renderButton.Pressed += () => { if (pid < 0) StartRender(); else CancelRender(); };
		buttons.AddChild(renderButton);
	}

	private static SpinBox Spin(double value, double min, double max, double step, string suffix, System.Action<double> onChanged)
	{
		var spin = new SpinBox { MinValue = min, MaxValue = max, Step = step, Value = value, Suffix = suffix, SelectAllOnFocus = true };
		spin.ValueChanged += v => onChanged(v);
		return spin;
	}

	private void Browse()
	{
		var dialog = new FileDialog
		{
			FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem,
			Title = "Render to Folder", UseNativeDialog = true,
		};
		if (DirAccess.DirExistsAbsolute(settings.Folder)) dialog.CurrentDir = settings.Folder;
		dialog.DirSelected += dir => { folderField.Text = dir; settings.Folder = dir; };
		dialog.VisibilityChanged += () => { if (!dialog.Visible) dialog.QueueFree(); };
		AddChild(dialog);
		dialog.PopupCentered(new Vector2I(800, 500));
	}

	private void StartRender()
	{
		if (settings.End <= settings.Start) { status.Text = "End must be after Start."; return; }
		string folder = settings.Folder.Trim();
		if (folder == "") { status.Text = "Choose a folder."; return; }
		if (DirAccess.DirExistsAbsolute(folder))
		{
			var dir = DirAccess.Open(folder);
			foreach (var file in dir.GetFiles())
				if (file.StartsWith("frame_") && file.EndsWith(".png")) dir.Remove(file);   // frames from an earlier render
		}

		// The project as it is now, at the output resolution
		var project = getProjectData();
		var projectSettings = (Godot.Collections.Dictionary)project["settings"];
		projectSettings["auto_resolution"] = false;
		projectSettings["width"] = resolution.X;
		projectSettings["height"] = resolution.Y;
		var job = new Godot.Collections.Dictionary
		{
			["project"] = project,
			["out_dir"] = folder,
			["fps"] = settings.Fps,
			["start"] = settings.Start,
			["end"] = settings.End,
			["progress_file"] = ProjectSettings.GlobalizePath(ProgressFile),
		};
		DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath("user://render"));
		using (var file = FileAccess.Open(JobFile, FileAccess.ModeFlags.Write)) file.StoreString(Json.Stringify(job));
		using (var file = FileAccess.Open(ProgressFile, FileAccess.ModeFlags.Write)) file.StoreString("0 1");

		var args = new System.Collections.Generic.List<string>();
		// Run from the editor (not an exported build): point the engine at the project folder
		if (!OS.HasFeature("template")) args.AddRange(["--path", ProjectSettings.GlobalizePath("res://")]);
		args.AddRange(["--fixed-fps", ((int)System.Math.Round(settings.Fps)).ToString(), "--audio-driver", "Dummy",
			"--", "--render-job", ProjectSettings.GlobalizePath(JobFile)]);
		pid = OS.CreateProcess(OS.GetExecutablePath(), args.ToArray());
		if (pid <= 0) { pid = -1; status.Text = "Couldn't start the renderer."; return; }
		renderButton.Text = "Cancel";
		status.Text = "Starting…";
		progress.Value = 0;
	}

	private void CancelRender()
	{
		if (pid > 0 && OS.IsProcessRunning(pid)) OS.Kill(pid);
		pid = -1;
		renderButton.Text = "Render";
		status.Text = "Cancelled; frames already saved are kept.";
		openButton.Disabled = !DirAccess.DirExistsAbsolute(settings.Folder);
	}

	public override void _Process(double delta)
	{
		if (pid < 0) return;
		pollTimer -= delta;
		if (pollTimer > 0) return;
		pollTimer = 0.25;
		string text = FileAccess.GetFileAsString(ProgressFile).Trim();
		bool running = OS.IsProcessRunning(pid);
		var parts = text.Split(' ', 2);
		if (parts[0] == "done" || parts[0] == "error" || !running)
		{
			pid = -1;
			renderButton.Text = "Render";
			progress.Value = parts[0] == "done" ? 1 : progress.Value;
			int frames = (int)System.Math.Round((settings.End - settings.Start) * settings.Fps);
			status.Text = parts[0] switch
			{
				"done" => $"Done: {frames} frames in {settings.Folder}",
				"error" => "Render failed: " + (parts.Length > 1 ? parts[1] : ""),
				_ => "The renderer stopped early (see the Godot log).",
			};
			openButton.Disabled = !DirAccess.DirExistsAbsolute(settings.Folder);
			return;
		}
		if (parts.Length == 2 && long.TryParse(parts[0], out long frame) && long.TryParse(parts[1], out long total) && total > 0)
		{
			progress.Value = (double)frame / total;
			double time = frame / settings.Fps;
			status.Text = time < settings.Start
				? $"Running up to Start: {time:0.0} / {settings.Start:0.#} s"
				: $"Rendering {time:0.0} / {settings.End:0.#} s";
		}
	}
}
