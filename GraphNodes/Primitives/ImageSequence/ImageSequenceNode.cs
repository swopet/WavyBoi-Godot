using Godot;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>
/// Plays a numbered sequence of images (frame_0001.png, frame_0002.png, ...) as a video at FPS
/// frames per second: open any one of them. Decoded by ffmpeg like Video, so Speed, Start, Length,
/// Loop and Pause work the same. The sequence runs from the lowest number found up to the first
/// gap in the numbering.
/// </summary>
public partial class ImageSequenceNode : VideoNode
{
	public static readonly string[] ImageExtensions = ["png", "jpg", "jpeg", "bmp", "tga", "tif", "tiff", "webp", "exr", "dpx"];

	private float fps = 30;
	private LineEdit fpsField;

	protected override string RecentKind => RecentFiles.ImageSequence;
	protected override string OpenTooltip => "Choose any image of a numbered sequence";
	protected override string OpenDialogTitle => "Open Image Sequence (pick any frame)";
	protected override string[] OpenDialogFilters =>
		[string.Join(", ", ImageExtensions.Select(e => "*." + e)) + " ; Images", "* ; All files"];

	public float Fps => fps;

	public override void _Ready()
	{
		BuildBaseUI();
		Title = "Image Sequence";
		var fpsRow = new HBoxContainer();
		fpsRow.AddChild(new Label { Text = "FPS", CustomMinimumSize = new Vector2(70, 0), TooltipText = "Images shown per second" });
		fpsField = new LineEdit
		{
			CustomMinimumSize = new Vector2(64, 0),
			Alignment = HorizontalAlignment.Center,
			SelectAllOnFocus = true,
			TooltipText = "Images shown per second (changing it restarts at the current position)",
		};
		fpsField.TextSubmitted += _ => CommitFps();
		fpsField.FocusExited += CommitFps;
		fpsRow.AddChild(fpsField);
		AddChild(fpsRow);
		fpsField.Text = fps.ToString("0.###", CultureInfo.InvariantCulture);
		BuildPlaybackRows();
		RequireTools();
	}

	private void CommitFps()
	{
		if (float.TryParse(fpsField.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
			&& value >= 0.1f && value <= 240 && !Mathf.IsEqualApprox(value, fps))
		{
			// Keep the same image on screen: its time scales with the rate
			double frame = ShownTime * fps;
			fps = value;
			RestartAt(frame / fps);
		}
		fpsField.Text = fps.ToString("0.###", CultureInfo.InvariantCulture);
	}

	/// <summary>A numbered sequence: the ffmpeg pattern (e.g. C:/shots/frame_%04d.png), first number and image count.
	/// A file without a number is a one-image sequence (a still), with its own name as the pattern.</summary>
	public readonly record struct Sequence(string Pattern, int First, int Count, bool Still = false);

	/// <summary>
	/// The sequence a file belongs to: the images in its folder with the same name apart from the
	/// trailing number and the same extension. A name without a number is a still: just that image.
	/// </summary>
	public static Sequence? FindSequence(string file, out string error)
	{
		error = null;
		string dir = Path.GetDirectoryName(file) ?? "";
		string name = Path.GetFileNameWithoutExtension(file);
		string ext = Path.GetExtension(file);
		var match = Regex.Match(name, @"^(.*?)(\d+)$");
		if (!match.Success)
			return new Sequence(file.Replace('\\', '/').Replace("%", "%%"), 0, 1, Still: true);
		string prefix = match.Groups[1].Value;
		var numbered = new Regex("^" + Regex.Escape(prefix) + @"(\d+)" + Regex.Escape(ext) + "$", RegexOptions.IgnoreCase);
		var digits = Directory.Exists(dir)
			? Directory.EnumerateFiles(dir).Select(f => numbered.Match(Path.GetFileName(f))).Where(m => m.Success).Select(m => m.Groups[1].Value).ToList()
			: [];
		if (digits.Count == 0) digits.Add(match.Groups[2].Value);

		var numbers = digits.Select(d => int.Parse(d, CultureInfo.InvariantCulture)).ToHashSet();
		int first = numbers.Min();
		int count = 0;
		while (numbers.Contains(first + count)) count++;
		// Zero-padded names all have the same width; unpadded ones (1, 2, ... 10) don't
		int width = digits[0].Length;
		bool padded = digits.All(d => d.Length == width) && digits.Any(d => d.StartsWith('0'));
		string number = padded ? $"%0{width}d" : "%d";
		string pattern = Path.Combine(dir, prefix.Replace("%", "%%") + number + ext).Replace('\\', '/');
		return new Sequence(pattern, first, count);
	}

	protected override FfmpegVideoDecoder CreateDecoder(string file, bool loop, double startSeconds, double rangeStart, double rangeLength)
	{
		var sequence = FindSequence(file, out string error);
		if (sequence == null)
		{
			ShowError(error);
			return null;
		}
		string rate = fps.ToString("0.###", CultureInfo.InvariantCulture);
		string[] input = sequence.Value.Still
			? ["-f", "image2", "-framerate", rate, "-i", sequence.Value.Pattern]
			:
			[
				"-f", "image2", "-framerate", rate,
				"-start_number", sequence.Value.First.ToString(CultureInfo.InvariantCulture),
				"-i", sequence.Value.Pattern,
			];
		return new FfmpegVideoDecoder(file, loop, startSeconds: startSeconds, inputArgs: input, rangeStart: rangeStart, rangeLength: rangeLength);
	}

	public override Godot.Collections.Dictionary Save()
	{
		var data = base.Save();
		data["fps"] = fps;
		return data;
	}

	public override void Load(Godot.Collections.Dictionary data)
	{
		if (data.ContainsKey("fps")) fps = Mathf.Clamp((float)data["fps"], 0.1f, 240);
		fpsField.Text = fps.ToString("0.###", CultureInfo.InvariantCulture);
		base.Load(data); // loads the file last, so it starts at this rate
	}
}
