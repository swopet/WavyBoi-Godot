using Godot;
using System;
using System.Linq;

/// <summary>
/// Plays a video file and outputs its frames as a texture. Decoding runs in an ffmpeg process
/// (see FfmpegVideoDecoder), off Godot's main thread, so it plays anything ffmpeg reads
/// (.mp4, .mov, .mkv, .ogv, ...) at the file's own resolution. Needs ffmpeg and ffprobe on PATH.
/// Playback follows the node's own clock; if decoding falls behind, it slows down rather than skipping.
/// Speed, Start and Length (typed or wired) set the playback rate and the part of the file that
/// plays and loops.
/// </summary>
public partial class VideoNode : GraphNode, IGraphNode, ISerializableNode, IDescribedInputs
{
	/// <summary>A number typed into the node or wired in.</summary>
	protected sealed class PlaybackParam
	{
		public string Name;     // label and save key
		public string Tooltip;
		public float Default, Min, Max;
		public float Value;
		public Variant Wired;   // Nil unless an input is connected
		public LineEdit Field;
		public bool IsWired => Wired.VariantType is Variant.Type.Float or Variant.Type.Int;
		public float Effective => IsWired ? (float)Wired : Value;
	}

	private readonly PlaybackParam speedParam = new() { Name = "Speed", Default = 1, Min = 0, Max = 4, Tooltip = "Playback rate: 1 = normal, 0.5 = half speed, 2 = double (0 holds the frame)" };
	private readonly PlaybackParam startParam = new() { Name = "Start (s)", Default = 0, Min = 0, Max = 60, Tooltip = "Seconds into the file where playback (and each loop) starts" };
	private readonly PlaybackParam lengthParam = new() { Name = "Length (s)", Default = 0, Min = 0, Max = 60, Tooltip = "Seconds to play from Start before looping (0 = to the end of the file)" };
	private PlaybackParam[] playbackParams;
	private int firstPlaybackPort = -1; // input port of Speed: after any inputs a subclass adds
	private (double Start, double Length) sentRange;

	/// <summary>Playback rate (never negative).</summary>
	public float Speed => Mathf.Max(0, speedParam.Effective);
	/// <summary>Seconds into the file where playback and each loop start.</summary>
	public float RangeStart => Mathf.Max(0, startParam.Effective);
	/// <summary>Seconds that play from RangeStart before looping (0 = to the end).</summary>
	public float RangeLength => Mathf.Max(0, lengthParam.Effective);

	private TextureRect preview;
	private Label fileLabel;
	private CheckButton pauseButton;
	private CheckButton loopButton;
	private string path = "";
	private static string lastDir = "";

	private FfmpegVideoDecoder decoder;
	private ImageTexture texture;
	private Image image;
	private double clock;            // seconds into playback, counting loops
	private long shownSerial = -1;   // serial of the frame on screen, -1 before the first
	private string shownError;
	/// <summary>Seconds into the file of the frame on screen.</summary>
	public double ShownTime { get; private set; }
	/// <summary>The loaded file (absolute path), or "".</summary>
	protected string VideoPath => path;
	/// <summary>True once the external programs this node runs have been found.</summary>
	protected bool ToolsReady { get; private set; }

	public bool Paused
	{
		get => pauseButton?.ButtonPressed ?? false;
		set { if (pauseButton != null) pauseButton.ButtonPressed = value; }
	}

	public bool Loop
	{
		get => loopButton?.ButtonPressed ?? true;
		set { if (loopButton != null) loopButton.ButtonPressed = value; }
	}

	public override void _Ready()
	{
		Title = "Video";
		BuildBaseUI();
		BuildPlaybackRows();
		RequireTools();
	}

	/// <summary>
	/// Make sure the programs this node runs exist, asking the user to locate them if not;
	/// cancelling removes the node. Calls ToolsFound when they're available.
	/// </summary>
	protected virtual void RequireTools() =>
		ExternalTools.Require(this, ExternalTools.Ffmpeg, ToolsFound, RemoveSelf);

	protected void ToolsFound()
	{
		FfmpegVideoDecoder.FfmpegPath = ExternalTools.PathOf(ExternalTools.Ffmpeg, "ffmpeg");
		FfmpegVideoDecoder.FfprobePath = ExternalTools.PathOf(ExternalTools.Ffmpeg, "ffprobe");
		ToolsReady = true;
		// A video loaded while the tools were missing starts now
		if (decoder == null && path != "" && FileAccess.FileExists(path)) StartDecoder();
	}

	/// <summary>Take this node out of its graph (with its connections).</summary>
	protected void RemoveSelf()
	{
		StopDecoder();
		if (GetParent() is VisualsGraphEdit graph) graph.DeleteNodes([this]);
		else QueueFree();
	}

	/// <summary>Preview (output slot 0), file row and transport row: children 0-2.</summary>
	protected void BuildBaseUI()
	{
		preview = new TextureRect
		{
			CustomMinimumSize = new Vector2(240, 135),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			TooltipText = "No video loaded",
		};
		AddChild(preview);

		var fileRow = new HBoxContainer();
		var openButton = new Button { Text = "Open…", TooltipText = OpenTooltip };
		openButton.Pressed += ShowOpenDialog;
		fileLabel = new Label
		{
			Text = "(none)",
			ClipText = true,
			CustomMinimumSize = new Vector2(150, 0),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
		};
		fileRow.AddChild(openButton);
		RecentFiles.AddMenu(fileRow, RecentKind, OpenChosen);
		fileRow.AddChild(fileLabel);
		AddChild(fileRow);

		var controls = new HBoxContainer();
		pauseButton = new CheckButton { Text = "Pause" };
		loopButton = new CheckButton { Text = "Loop", ButtonPressed = true };
		loopButton.Toggled += loop =>
		{
			if (decoder == null) return;
			if (loop && decoder.Ended && !decoder.HasQueuedFrames) Restart(); // it had stopped at the end
			else decoder.Loop = loop;
		};
		var restartButton = new Button { Text = "Restart", TooltipText = "Play from the beginning" };
		restartButton.Pressed += Restart;
		restartButton.TooltipText = "Play from Start";
		controls.AddChild(pauseButton);
		controls.AddChild(loopButton);
		controls.AddChild(restartButton);
		AddChild(controls);

		SetSlotEnabledRight(0, true);
		SetSlotTypeRight(0, (int)SlotType.Texture);
	}

	/// <summary>
	/// Rows for Speed, Start and Length, each with an input. Call after any input rows a subclass
	/// adds, so its ports keep their numbers.
	/// </summary>
	protected void BuildPlaybackRows()
	{
		playbackParams = [speedParam, startParam, lengthParam];
		int firstRow = GetChildCount();
		firstPlaybackPort = Enumerable.Range(0, firstRow).Count(IsSlotEnabledLeft);
		foreach (var param in playbackParams)
		{
			param.Value = param.Default;
			var row = new HBoxContainer();
			row.AddChild(new Label { Text = param.Name, CustomMinimumSize = new Vector2(70, 0), TooltipText = param.Tooltip });
			param.Field = new LineEdit
			{
				CustomMinimumSize = new Vector2(64, 0),
				Alignment = HorizontalAlignment.Center,
				SelectAllOnFocus = true,
				TooltipText = param.Tooltip + " (wire a Float in to drive it)",
			};
			var p = param;
			p.Field.TextSubmitted += _ => CommitField(p);
			p.Field.FocusExited += () => CommitField(p);
			row.AddChild(p.Field);
			AddChild(row);
			ShowValue(p);
		}
		for (int i = 0; i < playbackParams.Length; i++)
		{
			SetSlotEnabledLeft(firstRow + i, true);
			SetSlotTypeLeft(firstRow + i, (int)SlotType.Float);
		}
	}

	private static void ShowValue(PlaybackParam p) =>
		p.Field.Text = p.Effective.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

	private static void CommitField(PlaybackParam p)
	{
		if (float.TryParse(p.Field.Text.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float value) && float.IsFinite(value))
			p.Value = Mathf.Max(0, value);
		ShowValue(p); // shows the wired value if one is connected
	}

	/// <summary>Which recent-files list this node's Open button uses.</summary>
	protected virtual string RecentKind => RecentFiles.Video;
	protected virtual string OpenTooltip => "Choose a video file";
	protected virtual string OpenDialogTitle => "Open Video";
	protected virtual string[] OpenDialogFilters => ["*.mp4, *.mov, *.m4v, *.mkv, *.webm, *.avi, *.ogv ; Video files", "* ; All files"];

	/// <summary>A file chosen by hand (dialog or Recent): load it and remember it.</summary>
	private void OpenChosen(string file)
	{
		LoadVideo(file);
		if (FileAccess.FileExists(file)) RecentFiles.Add(RecentKind, file);
	}

	private void ShowOpenDialog()
	{
		var dialog = new FileDialog
		{
			Title = OpenDialogTitle,
			FileMode = FileDialog.FileModeEnum.OpenFile,
			Access = FileDialog.AccessEnum.Filesystem,
			Filters = OpenDialogFilters,
			UseNativeDialog = true,
		};
		string dir = path != "" ? path.GetBaseDir() : lastDir;
		if (dir != "") dialog.CurrentDir = dir;
		dialog.FileSelected += OpenChosen;
		dialog.VisibilityChanged += () =>
		{
			if (!dialog.Visible) dialog.QueueFree();
		};
		GetTree().Root.AddChild(dialog);
		dialog.PopupCentered(new Vector2I(800, 500));
	}

	/// <summary>Load and start playing a video file; a missing file leaves the node empty but remembers the path.</summary>
	public void LoadVideo(string file)
	{
		path = file ?? "";
		StopDecoder();
		texture = null;
		preview.Texture = null;
		if (path == "")
		{
			fileLabel.Text = "(none)";
			fileLabel.TooltipText = "";
			preview.TooltipText = "No video loaded";
			return;
		}
		lastDir = path.GetBaseDir();
		fileLabel.TooltipText = path;
		if (!FileAccess.FileExists(path))
		{
			fileLabel.Text = $"missing: {path.GetFile()}";
			preview.TooltipText = $"File not found: {path}";
			return;
		}
		fileLabel.Text = path.GetFile();
		preview.TooltipText = path;
		if (!ToolsReady)
		{
			fileLabel.Text = $"{path.GetFile()} (waiting)";
			preview.TooltipText = "Waiting for the video tools to be located";
			return;
		}
		StartDecoder();
	}

	/// <summary>Play from Start.</summary>
	public void Restart() => RestartAt(RangeStart);

	/// <summary>Start the file over from a time in seconds (keeps showing the current frame until the first new one).</summary>
	protected void RestartAt(double seconds)
	{
		if (!ToolsReady || path == "" || !FileAccess.FileExists(path)) return;
		StopDecoder();
		StartDecoder(seconds);
	}

	private void StartDecoder(double? startSeconds = null)
	{
		double start = startSeconds ?? RangeStart;
		sentRange = (RangeStart, RangeLength);
		decoder = CreateDecoder(ProjectSettings.GlobalizePath(path), Loop, start, sentRange.Start, sentRange.Length);
		clock = 0;
		shownSerial = -1;
		shownError = null;
		if (decoder == null) return;
		ShownTime = start;
		fileLabel.Text = path.GetFile();
		fileLabel.TooltipText = path;
	}

	/// <summary>
	/// Make the decoder for a file (null if it can't be played; show why with ShowError). It plays
	/// from startSeconds, then loops the range from rangeStart for rangeLength seconds (0 = to the end).
	/// </summary>
	protected virtual FfmpegVideoDecoder CreateDecoder(string file, bool loop, double startSeconds, double rangeStart, double rangeLength) =>
		new FfmpegVideoDecoder(file, loop, startSeconds: startSeconds, rangeStart: rangeStart, rangeLength: rangeLength);

	/// <summary>Show a problem on the node (file label and tooltips).</summary>
	protected void ShowError(string message)
	{
		fileLabel.Text = $"error: {path.GetFile()}";
		fileLabel.TooltipText = message;
		preview.TooltipText = message;
		GD.PushWarning($"{Title} '{path}': {message}");
	}

	private void StopDecoder()
	{
		decoder?.Stop();
		decoder = null;
	}

	public override void _Process(double delta)
	{
		if (Engine.IsEditorHint() || decoder == null) return;
		if (decoder.Error != null && decoder.Error != shownError)
		{
			shownError = decoder.Error;
			ShowError(shownError);
		}
		var range = (Start: (double)RangeStart, Length: (double)RangeLength);
		if (range != sentRange)
		{
			sentRange = range;
			decoder.SetRange(range.Start, range.Length);
		}
		// The clock starts with the first frame, so start-up time isn't skipped over
		if (!Paused && shownSerial >= 0) clock += delta * Speed;
		double fps = decoder.Fps > 0 ? decoder.Fps : 30.0;
		long due = shownSerial < 0 ? 0 : (long)Math.Floor(clock * fps);

		var frame = decoder.TakeLatest(due);
		if (RenderMode.Active && !Paused)
		{
			// Rendering doesn't keep real time: wait for exactly the frame this moment needs
			var waited = System.Diagnostics.Stopwatch.StartNew();
			while ((frame?.Serial ?? shownSerial) < due && decoder.Error == null
				&& !(decoder.Ended && !decoder.HasQueuedFrames) && waited.Elapsed.TotalSeconds < 20)
			{
				System.Threading.Thread.Sleep(1);
				var next = decoder.TakeLatest(due);
				if (next != null)
				{
					if (frame != null) decoder.Recycle(frame);
					frame = next;
				}
			}
		}
		if (frame != null)
		{
			Upload(frame);
			shownSerial = frame.Serial;
			ShownTime = frame.Time;
			decoder.Recycle(frame);
		}
		else if (due > shownSerial + 1 && !RenderMode.Active)
		{
			// Decoding is behind: hold the clock at the next frame instead of jumping ahead later
			clock = (shownSerial + 1) / fps;
		}
	}

	private void Upload(VideoFrame frame)
	{
		image ??= new Image();
		image.SetData(frame.Width, frame.Height, false, Image.Format.Rgba8, frame.Data);
		if (texture != null && texture.GetSize() == new Vector2(frame.Width, frame.Height))
		{
			texture.Update(image);
		}
		else
		{
			texture = ImageTexture.CreateFromImage(image);
			preview.Texture = texture;
		}
	}

	public override void _Notification(int what)
	{
		if (what == NotificationPredelete) StopDecoder(); // never leave an ffmpeg process behind
	}

	protected void StopPlayback() => StopDecoder();

	public virtual Variant GetOutputData(int outputSlot) =>
		outputSlot == 0 && texture != null ? texture : default;

	private PlaybackParam PlaybackParamAt(int port)
	{
		int i = port - firstPlaybackPort;
		return firstPlaybackPort >= 0 && playbackParams != null && i >= 0 && i < playbackParams.Length ? playbackParams[i] : null;
	}

	public virtual void SetInputData(int inputSlot, Variant data)
	{
		var p = PlaybackParamAt(inputSlot);
		if (p == null) return;
		bool wasWired = p.IsWired;
		p.Wired = data.VariantType is Variant.Type.Float or Variant.Type.Int ? data : default;
		if ((p.IsWired || wasWired) && !p.Field.HasFocus())
		{
			string text = p.Effective.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
			if (p.Field.Text != text) p.Field.Text = text;
		}
	}

	public virtual InputInfo DescribeInput(int port) =>
		PlaybackParamAt(port) is PlaybackParam p ? new InputInfo(p.Tooltip, p.Min, p.Max) : InputInfo.None;

	public virtual Variant GetCurrentInputValue(int port) =>
		PlaybackParamAt(port) is PlaybackParam p ? p.Effective : default;

	public virtual Godot.Collections.Dictionary Save()
	{
		var data = new Godot.Collections.Dictionary { ["path"] = path, ["paused"] = Paused, ["loop"] = Loop };
		if (playbackParams != null)
		{
			data["speed"] = speedParam.Value;
			data["range_start"] = startParam.Value;
			data["range_length"] = lengthParam.Value;
		}
		return data;
	}

	public virtual void Load(Godot.Collections.Dictionary data)
	{
		if (data.ContainsKey("loop")) Loop = (bool)data["loop"];
		if (data.ContainsKey("paused")) Paused = (bool)data["paused"];
		if (playbackParams != null)
		{
			foreach (var (key, p) in new[] { ("speed", speedParam), ("range_start", startParam), ("range_length", lengthParam) })
			{
				if (data.ContainsKey(key)) p.Value = Mathf.Max(0, (float)data[key]);
				ShowValue(p);
			}
		}
		if (data.ContainsKey("path")) LoadVideo((string)data["path"]); // last, so it starts with these settings
	}
}
