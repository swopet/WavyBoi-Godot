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
		/// <summary>Frame rate to run the project at (0 = the monitor's refresh rate, what it runs at live).</summary>
		public double RunFps = 0;
		/// <summary>0 PNG frames, 1 MP4, 2 both.</summary>
		public int Output = 0;

		public Godot.Collections.Dictionary Save() => new() { ["folder"] = Folder, ["fps"] = Fps, ["run_fps"] = RunFps, ["start"] = Start, ["end"] = End, ["output"] = Output };

		public static Settings Load(Godot.Collections.Dictionary data) => new()
		{
			Folder = (string)data["folder"], Fps = (double)data["fps"], Start = (double)data["start"], End = (double)data["end"],
			RunFps = data.ContainsKey("run_fps") ? (double)data["run_fps"] : 0,
			Output = data.ContainsKey("output") ? (int)data["output"] : 0,
		};
	}

	private const string JobFile = "user://render/job.json";
	private const string ProgressFile = "user://render/progress.txt";

	private readonly Settings settings;
	private readonly System.Func<Godot.Collections.Dictionary> getProjectData;
	private readonly Vector2I resolution;
	private readonly float cuesLength;
	private readonly string videoName;

	private LineEdit folderField;
	private SpinBox fpsField, runFpsField, startField, endField;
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
		videoName = GraphIO.SanitizeName(projectName ?? "Untitled") + ".mp4";
		Title = "Render";
		Size = new Vector2I(560, 300);
		WrapControls = true;   // grow to fit the rows, so the buttons are never cut off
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

		grid.AddChild(new Label { Text = "Save as" });
		var outputSelect = new OptionButton();
		outputSelect.AddItem("PNG frames");
		outputSelect.AddItem($"MP4 video ({videoName})");
		outputSelect.AddItem("Both");
		outputSelect.Selected = Mathf.Clamp(settings.Output, 0, 2);
		outputSelect.TooltipText = "MP4 is H.264 at high quality (CRF 16), encoded by ffmpeg as the frames come out";
		outputSelect.ItemSelected += i => settings.Output = (int)i;
		grid.AddChild(outputSelect);

		grid.AddChild(new Label { Text = "Video frames per second" });
		fpsField = Spin(settings.Fps, 1, 240, 1, "", v => settings.Fps = v);
		fpsField.TooltipText = "Frames saved per second of video";
		grid.AddChild(fpsField);
		grid.AddChild(new Label { Text = "Run at (fps)" });
		var runRow = new HBoxContainer();
		runFpsField = Spin(settings.RunFps > 0 ? settings.RunFps : LiveFps, 1, 480, 1, "", v => settings.RunFps = v);
		runFpsField.TooltipText = "Frames per second the project is run at while rendering. Feedback, Frame Buffers and "
			+ "Motion Extract step once per frame, so this should match the rate it runs at live "
			+ $"(your monitor: {LiveFps} Hz) for the render to look the same. Saving picks the frames it needs.";
		runRow.AddChild(runFpsField);
		var liveButton = new Button { Text = $"Live ({LiveFps})", TooltipText = "Your monitor's refresh rate, which the app runs at live" };
		liveButton.Pressed += () => runFpsField.Value = LiveFps;
		runRow.AddChild(liveButton);
		grid.AddChild(runRow);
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

	private static int LiveFps
	{
		get
		{
			float rate = DisplayServer.ScreenGetRefreshRate(DisplayServer.WindowGetCurrentScreen());
			return rate > 0 ? Mathf.RoundToInt(rate) : 60;
		}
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
		bool frames = settings.Output != 1, video = settings.Output != 0;
		if (frames && DirAccess.DirExistsAbsolute(folder))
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
			["run_fps"] = runFpsField.Value,
			["start"] = settings.Start,
			["end"] = settings.End,
			["progress_file"] = ProjectSettings.GlobalizePath(ProgressFile),
			["frames"] = frames,
			["mp4"] = video ? folder.PathJoin(videoName) : "",
		};
		DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath("user://render"));
		using (var file = FileAccess.Open(JobFile, FileAccess.ModeFlags.Write)) file.StoreString(Json.Stringify(job));
		using (var file = FileAccess.Open(ProgressFile, FileAccess.ModeFlags.Write)) file.StoreString("0 1");

		var args = new System.Collections.Generic.List<string>();
		// Run from the editor (not an exported build): point the engine at the project folder
		if (!OS.HasFeature("template")) args.AddRange(["--path", ProjectSettings.GlobalizePath("res://")]);
		args.AddRange(["--fixed-fps", ((int)System.Math.Round(runFpsField.Value)).ToString(), "--audio-driver", "Dummy",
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
				"done" => settings.Output == 1 ? $"Done: {settings.Folder.PathJoin(videoName)}" : $"Done: {frames} frames in {settings.Folder}" + (settings.Output == 2 ? $", and {videoName}" : ""),
				"error" => "Render failed: " + (parts.Length > 1 ? parts[1] : ""),
				_ => "The renderer stopped early (see the Godot log).",
			};
			openButton.Disabled = !DirAccess.DirExistsAbsolute(settings.Folder);
			return;
		}
		if (parts.Length == 2 && long.TryParse(parts[0], out long frame) && long.TryParse(parts[1], out long total) && total > 0)
		{
			progress.Value = (double)frame / total;
			double time = frame / runFpsField.Value;
			status.Text = time < settings.Start
				? $"Running up to Start: {time:0.0} / {settings.Start:0.#} s"
				: $"Rendering {time:0.0} / {settings.End:0.#} s";
		}
	}
}
