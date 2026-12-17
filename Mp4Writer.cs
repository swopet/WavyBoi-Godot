using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Tasks;

/// <summary>
/// Encodes frames to an H.264 MP4 by piping raw RGBA into ffmpeg (libx264, CRF 16, yuv420p so it
/// plays anywhere, faststart so it streams). Frames are written on a background thread; Add
/// blocks when a few are waiting, so memory stays bounded. If the renderer is killed, ffmpeg sees
/// its input end and still finishes a playable file of what it got.
/// </summary>
public sealed class Mp4Writer
{
	private readonly Process process;
	private readonly BlockingCollection<byte[]> queue = new(boundedCapacity: 8);
	private readonly Task pump;
	private readonly ConcurrentQueue<string> errorTail = new();

	public Mp4Writer(string ffmpeg, string path, int width, int height, double fps)
	{
		var start = new ProcessStartInfo(ffmpeg)
		{
			RedirectStandardInput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
		};
		foreach (var arg in new[]
		{
			"-y", "-loglevel", "error",
			"-f", "rawvideo", "-pix_fmt", "rgba", "-s", $"{width}x{height}",
			"-framerate", fps.ToString(System.Globalization.CultureInfo.InvariantCulture), "-i", "-",
			// x264 with 4:2:0 needs even sizes
			"-vf", "scale=trunc(iw/2)*2:trunc(ih/2)*2",
			"-c:v", "libx264", "-preset", "slow", "-crf", "16", "-pix_fmt", "yuv420p", "-movflags", "+faststart",
			path,
		}) start.ArgumentList.Add(arg);
		process = Process.Start(start);
		process.ErrorDataReceived += (_, e) =>
		{
			if (e.Data == null) return;
			errorTail.Enqueue(e.Data);
			while (errorTail.Count > 10) errorTail.TryDequeue(out string _);
		};
		process.BeginErrorReadLine();
		var stdin = process.StandardInput.BaseStream;
		pump = Task.Run(() =>
		{
			foreach (var frame in queue.GetConsumingEnumerable()) stdin.Write(frame, 0, frame.Length);
			stdin.Close();
		});
	}

	/// <summary>Queue one frame of RGBA8 pixels (width × height × 4 bytes).</summary>
	public void Add(byte[] rgba) => queue.Add(rgba);

	/// <summary>Finish the file; null if it worked, otherwise ffmpeg's last error lines.</summary>
	public string Finish()
	{
		queue.CompleteAdding();
		try { pump.Wait(); } catch (System.AggregateException e) { errorTail.Enqueue(e.InnerException?.Message); }
		process.WaitForExit();
		return process.ExitCode == 0 ? null : string.Join(" / ", errorTail);
	}
}
