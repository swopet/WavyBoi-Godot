using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;

/// <summary>
/// Runs in the copy of WavyBoi that the Render dialog starts (with Godot's --fixed-fps, so each
/// frame is exactly 1 / SimFps seconds later than the last). SimFps should be the frame rate the
/// project runs at live: feedback and frame-delay effects step once per frame, so they only look
/// the same at the same frame rate. After each frame is drawn, saves the output bus whenever a new
/// output frame (at OutFps) begins, as frame_NNNNNN.png numbered from 0 s (so partial renders line
/// up), skipping frames before Start, and quits at End. Progress goes to a small text file the dialog reads:
/// "frame total", then "done" or "error message".
/// </summary>
public partial class RenderRunner : Node
{
	public sealed record Job(string OutDir, double SimFps, double OutFps, double Start, double End, string ProgressFile, bool Frames = true, string Mp4Path = null);

	private readonly Job job;
	private readonly System.Func<Texture2D> output;
	private readonly List<Task> saving = new();
	private long startFrame, endFrame;
	private long lastSaved = -1;
	private Mp4Writer mp4;
	private bool finished;

	public RenderRunner() { }   // Godot needs one to rebuild the script after a reload

	public RenderRunner(Job job, System.Func<Texture2D> output)
	{
		this.job = job;
		this.output = output;
	}

	public override void _Ready()
	{
		RenderMode.Active = true;
		RenderMode.Fps = job.SimFps;
		RenderMode.Frame = 0;
		startFrame = (long)System.Math.Round(job.Start * job.SimFps);
		endFrame = (long)System.Math.Round(job.End * job.SimFps);
		DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
		var error = DirAccess.MakeDirRecursiveAbsolute(job.OutDir);
		if (error != Error.Ok && !DirAccess.DirExistsAbsolute(job.OutDir))
		{
			Finish($"error Couldn't create {job.OutDir}: {error}");
			return;
		}
		RenderingServer.FramePostDraw += OnFramePostDraw;
	}

	public override void _ExitTree() => RenderingServer.FramePostDraw -= OnFramePostDraw;

	private void OnFramePostDraw()
	{
		if (finished) return;
		long frame = RenderMode.Frame;
		// The output frame showing at this moment (tiny offset so exact multiples land on their frame)
		long outFrame = (long)System.Math.Floor(frame / job.SimFps * job.OutFps + 1e-6);
		if (frame >= startFrame && outFrame != lastSaved)
		{
			lastSaved = outFrame;
			var image = output()?.GetImage();
			if (image != null)
			{
				if (job.Frames)
				{
					string path = $"{job.OutDir}/frame_{outFrame:D6}.png";
					saving.Add(Task.Run(() => image.SavePng(path)));
				}
				if (job.Mp4Path != null) AddToMp4(image);
			}
			// Don't let unsaved frames pile up in memory
			saving.RemoveAll(t => t.IsCompleted);
			while (saving.Count > System.Environment.ProcessorCount * 2) { saving[0].Wait(); saving.RemoveAll(t => t.IsCompleted); }
		}
		RenderMode.Frame = frame + 1;
		if (frame % 5 == 0 || RenderMode.Frame >= endFrame) WriteProgress($"{RenderMode.Frame} {endFrame}");
		GetWindow().Title = $"WavyBoi rendering {RenderMode.Time:0.0} / {job.End:0.#} s";
		if (RenderMode.Frame >= endFrame) Finish("done");
	}

	private void AddToMp4(Image image)
	{
		if (image.GetFormat() != Image.Format.Rgba8)
		{
			image = (Image)image.Duplicate();
			image.Convert(Image.Format.Rgba8);
		}
		if (mp4 == null)
		{
			try
			{
				mp4 = new Mp4Writer(ExternalTools.PathOf(ExternalTools.Ffmpeg, "ffmpeg"), job.Mp4Path, image.GetWidth(), image.GetHeight(), job.OutFps);
			}
			catch (System.Exception e)
			{
				Finish($"error Couldn't start ffmpeg for the MP4: {e.Message}");
				return;
			}
		}
		mp4.Add(image.GetData());
	}

	private void Finish(string status)
	{
		if (finished) return;
		finished = true;
		Task.WaitAll(saving.ToArray());
		if (mp4 != null && mp4.Finish() is string mp4Error && status == "done") status = "error ffmpeg: " + mp4Error;
		WriteProgress(status);
		GetTree().Quit();
	}

	private void WriteProgress(string text)
	{
		using var file = FileAccess.Open(job.ProgressFile, FileAccess.ModeFlags.Write);
		file?.StoreString(text);
	}
}
