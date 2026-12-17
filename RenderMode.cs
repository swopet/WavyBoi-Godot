/// <summary>
/// Set when this copy of WavyBoi was started to render a project to image files. Godot then runs
/// with a fixed frame rate (every frame advances exactly 1 / Fps seconds, however long it takes),
/// so anything driven by frame time comes out the same at any render speed. Nodes that read
/// outside sources (videos) wait for exactly the frame they need instead of keeping real time.
/// </summary>
public static class RenderMode
{
	public static bool Active { get; set; }
	public static double Fps { get; set; } = 30;
	/// <summary>Frames since the render began.</summary>
	public static long Frame { get; set; }
	/// <summary>Render time of the current frame, in seconds.</summary>
	public static double Time => Frame / Fps;
}
