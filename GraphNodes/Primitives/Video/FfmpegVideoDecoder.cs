using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

/// <summary>A decoded RGBA8 frame. Serial counts up from 0 across loops.</summary>
public sealed class VideoFrame
{
	public byte[] Data;
	public int Width;
	public int Height;
	public long Serial;
	public double Time; // seconds into the file
}

/// <summary>Size and frame rate of the frames a decoder delivers.</summary>
public struct VideoInfo
{
	public int Width, Height;
	public double Fps;
}

/// <summary>One process in a decode pipeline: its stdout feeds the next stage's stdin.</summary>
public sealed class PipelineStage
{
	public string Name;  // for error messages
	public string Exe;
	public string[] Args;
}

/// <summary>
/// Decodes a video file by running ffmpeg as a separate process (multithreaded, hardware decoding
/// where available) and reading raw RGBA frames from its stdout on a worker thread. Holds at most
/// a few decoded frames, so ffmpeg blocks while playback is paused or behind.
/// Plays any format ffmpeg reads (.mp4, .mov, .ogv, ...). One decoder plays one file once; Stop it
/// and make a new one to restart. Nothing here touches Godot objects, so it's safe off the main thread.
/// A custom pipeline (e.g. ffgac | ffedit | ffmpeg) can replace the single ffmpeg process: its stages
/// are chained stdout-to-stdin, and the last one must write raw RGBA frames of the given size.
/// </summary>
public sealed class FfmpegVideoDecoder : IDisposable
{
	/// <summary>ffmpeg/ffprobe executables; bare names are looked up on PATH.</summary>
	public static string FfmpegPath = "ffmpeg";
	public static string FfprobePath = "ffprobe";

	private const int QueueCapacity = 4;

	public string File { get; }
	/// <summary>Read by the worker at the end of each pass: true starts the file over.</summary>
	public volatile bool Loop;
	/// <summary>Frames per second, known once the first frame has been queued.</summary>
	public double Fps { get; private set; }
	/// <summary>Set if the file couldn't be decoded (worker stops).</summary>
	public volatile string Error;
	/// <summary>True once the file has played through and won't loop.</summary>
	public volatile bool Ended;

	private readonly ConcurrentQueue<VideoFrame> frames = new();
	private readonly SemaphoreSlim freeSlots = new(QueueCapacity, QueueCapacity);
	private readonly ConcurrentBag<byte[]> pool = new();
	private readonly CancellationTokenSource cancel = new();
	private readonly Thread worker;
	// Processes still running (the current pass and the one waiting to take over for a loop)
	private readonly System.Collections.Generic.List<Process> live = new();
	private readonly Func<VideoInfo, VideoInfo> outputSize;
	private readonly Func<VideoInfo, double, double, PipelineStage[]> pipeline;
	private readonly double startSeconds;
	private readonly string[] inputArgs;

	// The part of the file that plays: from rangeStart, for rangeLength seconds (0 = to the end)
	private readonly object rangeLock = new();
	private double rangeStart, rangeLength;

	/// <param name="outputSize">Size/rate of the delivered frames, from the file's own (default: the same).</param>
	/// <param name="pipeline">
	/// Stages for one pass, given the output info, the start time and how many seconds to play
	/// (0 = to the end) (default: one ffmpeg).
	/// </param>
	/// <param name="startSeconds">Where the first pass starts; loops start from the range start.</param>
	/// <param name="inputArgs">ffmpeg/ffprobe input arguments (default: "-i", file), e.g. for an image sequence.</param>
	public FfmpegVideoDecoder(string file, bool loop,
		Func<VideoInfo, VideoInfo> outputSize = null,
		Func<VideoInfo, double, double, PipelineStage[]> pipeline = null,
		double startSeconds = 0,
		string[] inputArgs = null,
		double rangeStart = 0, double rangeLength = 0)
	{
		File = file;
		Loop = loop;
		this.outputSize = outputSize ?? (info => info);
		this.pipeline = pipeline ?? DefaultPipeline;
		this.startSeconds = Math.Max(0, startSeconds);
		this.inputArgs = inputArgs ?? ["-i", file];
		SetRange(rangeStart, rangeLength);
		worker = new Thread(Run) { IsBackground = true, Name = $"Video decode: {Path.GetFileName(file)}" };
		worker.Start();
	}

	/// <summary>
	/// Take the newest queued frame whose serial is at most maxSerial (older ones are dropped),
	/// or null if none is due. Hand it back with Recycle once uploaded.
	/// </summary>
	public VideoFrame TakeLatest(long maxSerial)
	{
		VideoFrame latest = null;
		while (frames.TryPeek(out var next) && next.Serial <= maxSerial && frames.TryDequeue(out next))
		{
			if (latest != null) Recycle(latest);
			latest = next;
			freeSlots.Release();
		}
		return latest;
	}

	public bool HasQueuedFrames => !frames.IsEmpty;

	/// <summary>
	/// Play only from start for length seconds (0 = to the end). Takes effect at once if
	/// playback is outside the new range, otherwise when the range next loops.
	/// </summary>
	public void SetRange(double start, double length)
	{
		lock (rangeLock)
		{
			rangeStart = Math.Max(0, start);
			rangeLength = Math.Max(0, length);
		}
	}

	public (double Start, double Length) Range
	{
		get { lock (rangeLock) return (rangeStart, rangeLength); }
	}

	/// <summary>Seconds a pass from `from` should play to stay within the range (0 = to the end).</summary>
	private static double LengthFrom(double from, (double Start, double Length) range) =>
		range.Length <= 0 ? 0 : Math.Max(0, range.Start + range.Length - from);

	public void Recycle(VideoFrame frame)
	{
		if (frame?.Data != null) pool.Add(frame.Data);
	}

	public void Stop()
	{
		if (cancel.IsCancellationRequested) return;
		cancel.Cancel();
		KillAll(); // unblocks a pending read; the worker disposes the processes
	}

	public void Dispose() => Stop();

	private void KillAll()
	{
		lock (live)
		{
			foreach (var p in live) Kill(p);
		}
	}

	private static void Kill(Process p)
	{
		try
		{
			if (!p.HasExited) p.Kill(entireProcessTree: true);
		}
		catch (Exception) { /* already gone */ }
	}

	/// <summary>One run of the pipeline over the whole file.</summary>
	private sealed class Pass
	{
		public readonly System.Collections.Generic.List<Process> Processes = new();
		public readonly System.Collections.Generic.List<Thread> Pumps = new();
		public readonly System.Text.StringBuilder Errors = new();
		public Stream Output => Processes[^1].StandardOutput.BaseStream;
	}

	private void Run()
	{
		Pass pass = null, next = null;
		try
		{
			var info = outputSize(Probe(inputArgs));
			Fps = info.Fps;
			long serial = 0;
			var range = Range;
			double passStart = startSeconds;
			// A start outside the range plays the range instead
			if (passStart < range.Start || (range.Length > 0 && passStart >= range.Start + range.Length)) passStart = range.Start;
			pass = StartPass(info, passStart, LengthFrom(passStart, range));
			(double Start, double Length) nextRange = default;
			int emptyPasses = 0;
			while (!cancel.IsCancellationRequested)
			{
				long before = serial;
				var stdout = pass.Output;
				int frameBytes = info.Width * info.Height * 4;
				bool pastEnd = false, beforeStart = false;
				while (!cancel.IsCancellationRequested)
				{
					// Start the next pass early: it decodes its first frame and waits, so a loop has no gap
					if (Loop && next == null && serial > before)
					{
						nextRange = Range;
						next = StartPass(info, nextRange.Start, nextRange.Length);
					}
					if (!pool.TryTake(out var buffer) || buffer.Length != frameBytes) buffer = new byte[frameBytes];
					if (!ReadExactly(stdout, buffer)) { pool.Add(buffer); break; } // end of file (or of the range)
					freeSlots.Wait(cancel.Token);
					frames.Enqueue(new VideoFrame { Data = buffer, Width = info.Width, Height = info.Height, Serial = serial, Time = passStart + (serial - before) / info.Fps });
					serial++;

					// The range moved: stop this pass if the next frame would be outside it
					range = Range;
					double nextTime = passStart + (serial - before) / info.Fps;
					pastEnd = range.Length > 0 && nextTime >= range.Start + range.Length - 1e-6;
					// (a Start moving later only jumps once this pass has played a moment, so a wired, moving Start doesn't restart ffmpeg every frame)
					beforeStart = nextTime < range.Start - 0.5 / info.Fps && serial - before >= info.Fps / 4;
					if (pastEnd || beforeStart) break;
				}
				bool cut = pastEnd || beforeStart;
				string errors = EndPass(pass, kill: cut);
				pass = null;
				if (cancel.IsCancellationRequested) return;
				// No frames at all, or twice running, means there's nothing to play. A single empty pass
				// after others can happen when the range changes right at the end of a loop.
				if (serial == before && (serial == 0 || ++emptyPasses >= 2))
				{
					Error = string.IsNullOrWhiteSpace(errors) ? "nothing to play (is the start past the end of the file?)" : errors.Trim();
					return;
				}
				if (serial > before) emptyPasses = 0;
				if (!Loop && !beforeStart)
				{
					Ended = true;
					return;
				}
				// The pass started early is only good if the range hasn't changed since
				range = Range;
				if (next != null && nextRange != range)
				{
					EndPass(next, kill: true);
					next = null;
				}
				pass = next ?? StartPass(info, range.Start, range.Length);
				next = null;
				passStart = range.Start;
			}
		}
		catch (OperationCanceledException) { }
		catch (Exception e)
		{
			if (!cancel.IsCancellationRequested) Error = e.Message;
		}
		finally
		{
			if (pass != null) EndPass(pass, kill: true);
			if (next != null) EndPass(next, kill: true);
		}
	}

	/// <summary>Input arguments for one pass: seek to start, read length seconds (0 = to the end).</summary>
	public string[] SeekInputArgs(double start, double length)
	{
		var args = new System.Collections.Generic.List<string> { "-ss", start.ToString("0.###", CultureInfo.InvariantCulture) };
		if (length > 0) args.AddRange(["-t", length.ToString("0.###", CultureInfo.InvariantCulture)]);
		args.AddRange(inputArgs);
		return args.ToArray();
	}

	private PipelineStage[] DefaultPipeline(VideoInfo info, double start, double length)
	{
		string fps = info.Fps.ToString("0.######", CultureInfo.InvariantCulture);
		return
		[
			new PipelineStage
			{
				Name = "ffmpeg",
				Exe = FfmpegPath,
				Args =
				[
					"-hide_banner", "-loglevel", "error", "-nostdin",
					"-hwaccel", "auto",
					.. SeekInputArgs(start, length),
					"-an", "-sn", "-dn",
					// Constant frame rate and exact size, so frame N is at N / fps and every frame is the same size
					"-vf", $"fps={fps},scale={info.Width}:{info.Height}",
					"-f", "rawvideo", "-pix_fmt", "rgba", "pipe:1",
				],
			},
		];
	}

	private Pass StartPass(VideoInfo info, double start, double length)
	{
		var stages = pipeline(info, start, length);
		var pass = new Pass();
		try
		{
			foreach (var stage in stages)
			{
				var startInfo = new ProcessStartInfo
				{
					FileName = stage.Exe,
					UseShellExecute = false,
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					RedirectStandardInput = true, // the first stage gets an empty stdin, so it never waits on the console
					CreateNoWindow = true,
				};
				foreach (var arg in stage.Args) startInfo.ArgumentList.Add(arg);
				Process p;
				lock (live)
				{
					cancel.Token.ThrowIfCancellationRequested();
					try { p = Process.Start(startInfo) ?? throw new Exception("no process"); }
					catch (Exception e) { throw new Exception($"Couldn't start {stage.Name} ({stage.Exe}): {e.Message}"); }
					live.Add(p);
				}
				pass.Processes.Add(p);
				string name = stage.Name;
				p.ErrorDataReceived += (_, e) =>
				{
					if (e.Data == null) return;
					lock (pass.Errors) if (pass.Errors.Length < 4000) pass.Errors.AppendLine(stages.Length > 1 ? $"{name}: {e.Data}" : e.Data);
				};
				p.BeginErrorReadLine();
			}
			pass.Processes[0].StandardInput.Close();
			for (int i = 0; i + 1 < pass.Processes.Count; i++)
			{
				var from = pass.Processes[i].StandardOutput.BaseStream;
				var to = pass.Processes[i + 1].StandardInput.BaseStream;
				var pump = new Thread(() => Pump(from, to)) { IsBackground = true, Name = $"Video pipe {i}" };
				pass.Pumps.Add(pump);
				pump.Start();
			}
		}
		catch (Exception)
		{
			EndPass(pass, kill: true);
			throw;
		}
		return pass;
	}

	/// <summary>Copy one stage's output into the next stage's input, then close it so the next stage sees the end.</summary>
	private static void Pump(Stream from, Stream to)
	{
		try
		{
			from.CopyTo(to, 1 << 16);
		}
		catch (Exception) { /* a stage was killed or exited */ }
		finally
		{
			try { to.Close(); } catch (Exception) { }
		}
	}

	/// <summary>Wait for (or kill) a pass's processes, then dispose them; returns what they printed to stderr.</summary>
	private string EndPass(Pass pass, bool kill = false)
	{
		if (kill) foreach (var p in pass.Processes) Kill(p);
		foreach (var p in pass.Processes)
		{
			try
			{
				if (!p.WaitForExit(2000)) Kill(p);
				p.WaitForExit(); // also waits for the stderr reader, so it's done before Dispose
			}
			catch (Exception) { }
		}
		foreach (var pump in pass.Pumps) pump.Join(2000);
		lock (live) foreach (var p in pass.Processes) live.Remove(p);
		foreach (var p in pass.Processes) p.Dispose();
		lock (pass.Errors) return pass.Errors.ToString();
	}

	private bool ReadExactly(Stream stream, byte[] buffer)
	{
		int read = 0;
		while (read < buffer.Length)
		{
			int n;
			try { n = stream.Read(buffer, read, buffer.Length - read); }
			catch (Exception) when (cancel.IsCancellationRequested) { return false; }
			if (n <= 0) return false;
			read += n;
		}
		return true;
	}

	private static VideoInfo Probe(string[] inputArgs)
	{
		var start = new ProcessStartInfo
		{
			FileName = FfprobePath,
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			CreateNoWindow = true,
		};
		foreach (var arg in new[]
		{
			"-v", "error", "-select_streams", "v:0",
			"-show_entries", "stream=width,height,r_frame_rate,avg_frame_rate:stream_side_data=rotation",
			"-of", "json",
		}.Concat(inputArgs)) start.ArgumentList.Add(arg);

		Process p;
		try { p = Process.Start(start); }
		catch (Exception e) { throw new Exception($"Couldn't run ffprobe ({e.Message}). Is ffmpeg installed and on PATH?"); }
		using (p)
		{
			var errTask = p.StandardError.ReadToEndAsync();
			string json = p.StandardOutput.ReadToEnd();
			p.WaitForExit();
			if (string.IsNullOrWhiteSpace(json)) throw new Exception($"Not a playable video: {errTask.Result.Trim()}");
			using var doc = JsonDocument.Parse(json);
			if (!doc.RootElement.TryGetProperty("streams", out var streams) || streams.GetArrayLength() == 0)
			{
				string why = errTask.Result.Trim();
				throw new Exception(why == "" ? "No video stream found" : $"Not a playable video: {why}");
			}
			var s = streams[0];
			int width = s.GetProperty("width").GetInt32();
			int height = s.GetProperty("height").GetInt32();
			// ffmpeg turns rotated (phone) video upright, so a quarter turn swaps the output size
			if (s.TryGetProperty("side_data_list", out var sideData))
				foreach (var item in sideData.EnumerateArray())
					if (item.TryGetProperty("rotation", out var rotation) && Math.Abs(rotation.GetDouble()) % 180 == 90)
						(width, height) = (height, width);
			double fps = ParseRate(s, "r_frame_rate");
			if (fps <= 0 || fps > 240) fps = ParseRate(s, "avg_frame_rate");
			if (fps <= 0 || fps > 240) fps = 30;
			return new VideoInfo { Width = width, Height = height, Fps = fps };
		}
	}

	private static double ParseRate(JsonElement stream, string key)
	{
		if (!stream.TryGetProperty(key, out var value)) return 0;
		var parts = (value.GetString() ?? "").Split('/');
		if (parts.Length == 2
			&& double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double num)
			&& double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double den)
			&& den > 0)
			return num / den;
		return 0;
	}
}
