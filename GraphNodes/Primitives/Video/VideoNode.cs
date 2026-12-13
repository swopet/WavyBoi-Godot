using Godot;
using System;

/// <summary>
/// Plays a video file and outputs its frames as a texture. Decoding runs in an ffmpeg process
/// (see FfmpegVideoDecoder), off Godot's main thread, so it plays anything ffmpeg reads
/// (.mp4, .mov, .mkv, .ogv, ...) at the file's own resolution. Needs ffmpeg and ffprobe on PATH.
/// Playback follows the node's own clock; if decoding falls behind, it slows down rather than skipping.
/// </summary>
public partial class VideoNode : GraphNode, IGraphNode, ISerializableNode
{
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
	protected double ShownTime { get; private set; }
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
		var openButton = new Button { Text = "Open…", TooltipText = "Choose a video file" };
		openButton.Pressed += ShowOpenDialog;
		fileLabel = new Label
		{
			Text = "(none)",
			ClipText = true,
			CustomMinimumSize = new Vector2(150, 0),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
		};
		fileRow.AddChild(openButton);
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
		controls.AddChild(pauseButton);
		controls.AddChild(loopButton);
		controls.AddChild(restartButton);
		AddChild(controls);

		SetSlotEnabledRight(0, true);
		SetSlotTypeRight(0, (int)SlotType.Texture);
	}

	private void ShowOpenDialog()
	{
		var dialog = new FileDialog
		{
			Title = "Open Video",
			FileMode = FileDialog.FileModeEnum.OpenFile,
			Access = FileDialog.AccessEnum.Filesystem,
			Filters = ["*.mp4, *.mov, *.m4v, *.mkv, *.webm, *.avi, *.ogv ; Video files", "* ; All files"],
			UseNativeDialog = true,
		};
		string dir = path != "" ? path.GetBaseDir() : lastDir;
		if (dir != "") dialog.CurrentDir = dir;
		dialog.FileSelected += file => LoadVideo(file);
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

	public void Restart() => RestartAt(0);

	/// <summary>Start the file over from a time in seconds (keeps showing the current frame until the first new one).</summary>
	protected void RestartAt(double seconds)
	{
		if (!ToolsReady || path == "" || !FileAccess.FileExists(path)) return;
		StopDecoder();
		StartDecoder(seconds);
	}

	private void StartDecoder(double startSeconds = 0)
	{
		decoder = CreateDecoder(ProjectSettings.GlobalizePath(path), Loop, startSeconds);
		clock = 0;
		shownSerial = -1;
		shownError = null;
		if (decoder == null) return;
		ShownTime = startSeconds;
		fileLabel.Text = path.GetFile();
		fileLabel.TooltipText = path;
	}

	/// <summary>Make the decoder for a file (null if it can't be played; show why with ShowError).</summary>
	protected virtual FfmpegVideoDecoder CreateDecoder(string file, bool loop, double startSeconds) =>
		new FfmpegVideoDecoder(file, loop, startSeconds: startSeconds);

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
		// The clock starts with the first frame, so start-up time isn't skipped over
		if (!Paused && shownSerial >= 0) clock += delta;
		double fps = decoder.Fps > 0 ? decoder.Fps : 30.0;
		long due = shownSerial < 0 ? 0 : (long)Math.Floor(clock * fps);

		var frame = decoder.TakeLatest(due);
		if (frame != null)
		{
			Upload(frame);
			shownSerial = frame.Serial;
			ShownTime = frame.Time;
			decoder.Recycle(frame);
		}
		else if (due > shownSerial + 1)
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

	public virtual void SetInputData(int inputSlot, Variant data)
	{
	}

	public virtual Godot.Collections.Dictionary Save() => new() { ["path"] = path, ["paused"] = Paused, ["loop"] = Loop };

	public virtual void Load(Godot.Collections.Dictionary data)
	{
		if (data.ContainsKey("loop")) Loop = (bool)data["loop"];
		if (data.ContainsKey("paused")) Paused = (bool)data["paused"];
		if (data.ContainsKey("path")) LoadVideo((string)data["path"]);
	}
}
