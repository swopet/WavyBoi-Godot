using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

/// <summary>
/// A Video node that datamoshes as it plays, using FFglitch (https://ffglitch.org):
///   ffgac (re-encode as MPEG-2 with no intra blocks, keyframes only every Keyframe Interval)
///   | ffedit -f mv -s mv_glitch.js (edits every frame's motion vectors)
///   | ffmpeg (decode to RGBA)
/// The motion parameters are live: they're written to a small JSON file that the script reads
/// every frame, and each has a Float input so knobs, Time or Audio Band nodes can drive it.
/// Refresh restarts the chain at the current position, which starts from a clean keyframe.
/// </summary>
public partial class VideoGlitchNode : VideoNode
{
	private sealed class GlitchParam
	{
		public string Name;     // label and save key
		public string Key;      // key in the params file
		public float Default;
		public float Min, Max; // suggested range
		public string Tooltip;
		public float Value;
		public Variant Wired;   // Nil unless an input is connected
		public LineEdit Field;
		public float Effective => Wired.VariantType is Variant.Type.Float or Variant.Type.Int ? (float)Wired : Value;
	}

	private readonly GlitchParam[] glitchParams =
	[
		new() { Name = "Scale X", Key = "scale_x", Default = 1, Min = -2, Max = 2, Tooltip = "Multiplies horizontal motion (negative reverses it)" },
		new() { Name = "Scale Y", Key = "scale_y", Default = 1, Min = -2, Max = 2, Tooltip = "Multiplies vertical motion (negative reverses it)" },
		new() { Name = "Drift X", Key = "drift_x", Default = 0, Min = -8, Max = 8, Tooltip = "Pixels of sideways motion added every frame" },
		new() { Name = "Drift Y", Key = "drift_y", Default = 0, Min = -8, Max = 8, Tooltip = "Pixels of vertical motion added every frame (positive pulls the picture up)" },
		new() { Name = "Jitter", Key = "jitter", Default = 0, Min = 0, Max = 8, Tooltip = "Random pixels of motion per 16x16 block" },
		new() { Name = "Hold", Key = "hold", Default = 0, Min = 0, Max = 1, Tooltip = "1 keeps repeating the motion from when Hold went on" },
		new() { Name = "Swap", Key = "swap", Default = 0, Min = 0, Max = 1, Tooltip = "1 swaps horizontal and vertical motion" },
	];

	private const int FirstParamChild = 3; // after the preview, file and transport rows
	private int keyframeInterval = 0;      // frames between clean keyframes; 0 = only on Refresh
	private bool halfResolution = true;
	private LineEdit keyframeField;
	private CheckButton halfResButton;
	private string paramsFile;
	private string lastParamsJson;

	private static string Tool(string name) => ExternalTools.PathOf(ExternalTools.Ffglitch, name);

	/// <summary>Needs FFmpeg (to probe and decode) and FFglitch (to glitch); asks for each in turn.</summary>
	protected override void RequireTools() =>
		ExternalTools.Require(this, ExternalTools.Ffmpeg,
			() => ExternalTools.Require(this, ExternalTools.Ffglitch, ToolsFound, RemoveSelf),
			RemoveSelf);

	public override void _Ready()
	{
		BuildBaseUI();
		Title = "Video Glitch";
		paramsFile = ProjectSettings.GlobalizePath($"user://ffglitch/params_{GetInstanceId()}.json");

		foreach (var param in glitchParams)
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

		var restartRow = new HBoxContainer();
		var refreshButton = new Button { Text = "Refresh", TooltipText = "Start again from a clean keyframe at the current position" };
		refreshButton.Pressed += Refresh;
		restartRow.AddChild(refreshButton);
		restartRow.AddChild(new Label { Text = "Keyframe every" });
		keyframeField = new LineEdit
		{
			CustomMinimumSize = new Vector2(48, 0),
			Alignment = HorizontalAlignment.Center,
			SelectAllOnFocus = true,
			TooltipText = "Frames between clean keyframes (0: only on Refresh). Changing it restarts at the current position.",
		};
		keyframeField.TextSubmitted += _ => CommitKeyframeInterval();
		keyframeField.FocusExited += CommitKeyframeInterval;
		restartRow.AddChild(keyframeField);
		halfResButton = new CheckButton { Text = "Half res", ButtonPressed = halfResolution, TooltipText = "Glitch at half resolution: much lighter, and the blocks come out bigger" };
		halfResButton.Toggled += on =>
		{
			if (on == halfResolution) return;
			halfResolution = on;
			Refresh();
		};
		restartRow.AddChild(halfResButton);
		AddChild(restartRow);
		keyframeField.Text = keyframeInterval.ToString(CultureInfo.InvariantCulture);

		for (int i = 0; i < glitchParams.Length; i++)
		{
			SetSlotEnabledLeft(FirstParamChild + i, true);
			SetSlotTypeLeft(FirstParamChild + i, (int)SlotType.Float);
		}
		BuildPlaybackRows(); // after the glitch inputs, so saved wires keep their ports
		RequireTools();
	}

	private void ShowValue(GlitchParam p) =>
		p.Field.Text = p.Effective.ToString("0.###", CultureInfo.InvariantCulture);

	private void CommitField(GlitchParam p)
	{
		if (float.TryParse(p.Field.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) && float.IsFinite(value))
			p.Value = value;
		ShowValue(p); // shows the wired value if one is connected
	}

	private void CommitKeyframeInterval()
	{
		if (int.TryParse(keyframeField.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) && value >= 0
			&& value != keyframeInterval)
		{
			keyframeInterval = value;
			Refresh();
		}
		keyframeField.Text = keyframeInterval.ToString(CultureInfo.InvariantCulture);
	}

	/// <summary>Restart the glitch chain at the current position: the picture comes back clean.</summary>
	public void Refresh()
	{
		if (VideoPath == "") return;
		RestartAt(ShownTime);
	}

	public override InputInfo DescribeInput(int port) =>
		port >= 0 && port < glitchParams.Length
			? new InputInfo(glitchParams[port].Tooltip, glitchParams[port].Min, glitchParams[port].Max)
			: base.DescribeInput(port);

	public override Variant GetCurrentInputValue(int port) =>
		port >= 0 && port < glitchParams.Length ? glitchParams[port].Effective : base.GetCurrentInputValue(port);

	public override void SetInputData(int inputSlot, Variant data)
	{
		// The glitch inputs come first (ports 0-6), then the playback ones
		if (inputSlot < 0) return;
		if (inputSlot >= glitchParams.Length) { base.SetInputData(inputSlot, data); return; }
		var p = glitchParams[inputSlot];
		bool wasWired = p.Wired.VariantType != Variant.Type.Nil;
		p.Wired = data.VariantType is Variant.Type.Float or Variant.Type.Int ? data : default;
		if (p.Wired.VariantType != Variant.Type.Nil || wasWired)
		{
			string text = p.Effective.ToString("0.###", CultureInfo.InvariantCulture);
			if (p.Field.Text != text && !p.Field.HasFocus()) p.Field.Text = text;
		}
	}

	public override void _Process(double delta)
	{
		base._Process(delta);
		if (!Engine.IsEditorHint()) WriteParams();
	}

	private string ParamsJson()
	{
		var values = glitchParams.Select(p => $"\"{p.Key}\": {p.Effective.ToString("R", CultureInfo.InvariantCulture)}");
		return "{ " + string.Join(", ", values) + " }";
	}

	/// <summary>Write the live parameters if they changed (atomically, so the script never reads half a file).</summary>
	private void WriteParams(bool force = false)
	{
		string json = ParamsJson();
		if (!force && json == lastParamsJson) return;
		try
		{
			System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(paramsFile)!);
			string temp = paramsFile + ".tmp";
			System.IO.File.WriteAllText(temp, json);
			System.IO.File.Move(temp, paramsFile, overwrite: true);
			lastParamsJson = json;
		}
		catch (Exception)
		{
			// ffedit had the file open at that moment: try again next frame
		}
	}

	/// <summary>The FFglitch script, copied out of the project so ffedit can read it (res:// may be packed).</summary>
	private static string ScriptPath()
	{
		string target = ProjectSettings.GlobalizePath("user://ffglitch/mv_glitch.js");
		using var file = FileAccess.Open("res://GraphNodes/Primitives/VideoGlitch/mv_glitch.js", FileAccess.ModeFlags.Read);
		if (file == null) throw new Exception("mv_glitch.js is missing from the project");
		System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
		System.IO.File.WriteAllText(target, file.GetAsText());
		return target;
	}

	// MPEG-2 only allows these frame rates
	private static readonly double[] Mpeg2Rates = [24000.0 / 1001, 24, 25, 30000.0 / 1001, 30, 50, 60000.0 / 1001, 60];

	protected override FfmpegVideoDecoder CreateDecoder(string file, bool loop, double startSeconds, double rangeStart, double rangeLength)
	{
		string script;
		try
		{
			script = ScriptPath();
			WriteParams(force: true);
		}
		catch (Exception e)
		{
			ShowError(e.Message);
			return null;
		}
		bool half = halfResolution;
		int gop = keyframeInterval;
		string spJson = "{\"params_file\": \"" + paramsFile.Replace("\\", "/") + "\"}";

		VideoInfo Output(VideoInfo source)
		{
			int w = half ? source.Width / 2 : source.Width, h = half ? source.Height / 2 : source.Height;
			// MPEG-2 codes whole 16x16 blocks: any extra rows would be garbage that the motion drags
			// into view, so round to a multiple of 16 (1080 -> 1088, a stretch of under 1%)
			static int Round16(int x) => Math.Max(16, (x + 8) / 16 * 16);
			return new VideoInfo
			{
				Width = Round16(w),
				Height = Round16(h),
				Fps = Mpeg2Rates.OrderBy(r => Math.Abs(r - source.Fps)).First(),
			};
		}

		PipelineStage[] Pipeline(VideoInfo info, double start, double length)
		{
			string fps = info.Fps.ToString("0.######", CultureInfo.InvariantCulture);
			return
			[
				new PipelineStage
				{
					Name = "ffgac",
					Exe = Tool("ffgac"),
					Args =
					[
						"-hide_banner", "-loglevel", "error", "-nostdin",
						"-ss", start.ToString("0.###", CultureInfo.InvariantCulture),
						.. (length > 0 ? new[] { "-t", length.ToString("0.###", CultureInfo.InvariantCulture) } : []),
						"-i", file,
						"-an", "-sn", "-dn",
						"-vf", $"fps={fps},scale={info.Width}:{info.Height}",
						"-c:v", "mpeg2video",
						// No intra blocks or B-frames, motion vectors everywhere: edits are never corrected
						"-mpv_flags", "+nopimb+forcemv",
						"-qscale:v", "1", "-fcode", "6", "-bf", "0",
						"-g", gop > 0 ? gop.ToString(CultureInfo.InvariantCulture) : "max",
						"-sc_threshold", "max",
						"-f", "rawvideo", "pipe:1",
					],
				},
				new PipelineStage
				{
					Name = "ffedit",
					Exe = Tool("ffedit"),
					Args = ["-loglevel", "error", "-i", "-", "-f", "mv", "-s", script, "-sp", spJson, "-o", "-"],
				},
				new PipelineStage
				{
					Name = "ffmpeg",
					Exe = FfmpegVideoDecoder.FfmpegPath,
					Args =
					[
						"-hide_banner", "-loglevel", "fatal", "-nostdin",
						"-f", "mpegvideo", "-i", "pipe:0",
						"-vf", $"scale={info.Width}:{info.Height}",
						"-f", "rawvideo", "-pix_fmt", "rgba", "pipe:1",
					],
				},
			];
		}

		return new FfmpegVideoDecoder(file, loop, Output, Pipeline, startSeconds, rangeStart: rangeStart, rangeLength: rangeLength);
	}

	public override void _Notification(int what)
	{
		base._Notification(what);
		if (what == NotificationPredelete && paramsFile != null)
		{
			try { System.IO.File.Delete(paramsFile); } catch (Exception) { }
		}
	}

	public override Godot.Collections.Dictionary Save()
	{
		var data = base.Save();
		var values = new Godot.Collections.Dictionary();
		foreach (var p in glitchParams) values[p.Name] = p.Value;
		data["glitch"] = values;
		data["keyframe_interval"] = keyframeInterval;
		data["half_resolution"] = halfResolution;
		return data;
	}

	public override void Load(Godot.Collections.Dictionary data)
	{
		if (data.ContainsKey("glitch"))
		{
			var values = (Godot.Collections.Dictionary)data["glitch"];
			foreach (var p in glitchParams)
			{
				if (values.ContainsKey(p.Name)) p.Value = (float)values[p.Name];
				ShowValue(p);
			}
		}
		if (data.ContainsKey("keyframe_interval"))
		{
			keyframeInterval = Math.Max(0, (int)data["keyframe_interval"]);
			keyframeField.Text = keyframeInterval.ToString(CultureInfo.InvariantCulture);
		}
		if (data.ContainsKey("half_resolution"))
		{
			halfResolution = (bool)data["half_resolution"];
			halfResButton.SetPressedNoSignal(halfResolution);
		}
		base.Load(data); // loads the file last, so it starts with these settings
	}
}
