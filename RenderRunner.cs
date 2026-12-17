using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;

/// <summary>
/// Runs in the copy of WavyBoi that the Render dialog starts (with Godot's --fixed-fps, so each
/// frame is exactly 1 / fps seconds later than the last). After each frame is drawn, saves the
/// output bus as frame_NNNNNN.png (numbered from 0 s, so partial renders line up), skipping frames
/// before Start, and quits at End. Progress goes to a small text file the dialog reads:
/// "frame total", then "done" or "error message".
/// </summary>
public partial class RenderRunner : Node
{
	public sealed record Job(string OutDir, double Fps, double Start, double End, string ProgressFile);

	private readonly Job job;
	private readonly System.Func<Texture2D> output;
	private readonly List<Task> saving = new();
	private long startFrame, endFrame;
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
		RenderMode.Fps = job.Fps;
		RenderMode.Frame = 0;
		startFrame = (long)System.Math.Round(job.Start * job.Fps);
		endFrame = (long)System.Math.Round(job.End * job.Fps);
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
		if (frame >= startFrame)
		{
			var image = output()?.GetImage();
			if (image != null)
			{
				string path = $"{job.OutDir}/frame_{frame:D6}.png";
				saving.Add(Task.Run(() => image.SavePng(path)));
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

	private void Finish(string status)
	{
		finished = true;
		Task.WaitAll(saving.ToArray());
		WriteProgress(status);
		GetTree().Quit();
	}

	private void WriteProgress(string text)
	{
		using var file = FileAccess.Open(job.ProgressFile, FileAccess.ModeFlags.Write);
		file?.StoreString(text);
	}
}
