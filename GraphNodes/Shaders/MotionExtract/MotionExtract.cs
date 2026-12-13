using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Motion extraction: blends the current Source frame (at 50%) with an inverted copy of the
/// frame from N frames ago (at 50%). With the default Add mode, anything that hasn't moved
/// cancels out to flat grey and only the changes stand out.
/// Keeps its own ring of past frames; before N frames have played it uses the oldest one it has
/// (frame X-N clamps to frame 0).
/// </summary>
public partial class MotionExtract : ShaderNode
{
	/// <summary>Most frames back that can be compared (each held frame is a full-resolution texture).</summary>
	public const int MaxFramesBack = 60;

	/// <summary>Blend modes, in the order the shader's blend_mode uniform numbers them.</summary>
	public static readonly string[] BlendModes =
		["Add", "Subtract", "Difference", "Multiply", "Screen", "Overlay", "Lighten", "Darken"];

	private Parameter source;
	private Parameter framesBack;
	private Parameter blendMode;
	private Label blendModeLabel;

	// Ring of captured frames: history[writeIndex] gets this frame's Source, history[writeIndex - k] is k frames ago
	private readonly List<SubViewport> history = new();
	private readonly List<TextureRect> captures = new();
	private Node historyHolder;
	private int writeIndex = 0;
	private int framesCaptured = 0;
	private Vector2I resolution = new(1920, 1080);
	private Texture2D lastSource;

	public override void _Ready()
	{
		source = new Parameter { Name = "Source", Type = SlotType.Texture, ShaderParameterName = "texture0", Description = "Video to pull motion out of" };
		framesBack = new Parameter { Name = "Frames Back", Type = SlotType.Integer, ShaderParameterName = "", Description = "How many frames back to compare against", Min = 0f, Max = 60f, Value = 5 };
		blendMode = new Parameter { Name = "Blend Mode", Type = SlotType.Integer, ShaderParameterName = "blend_mode", Description = "0 Add, 1 Subtract, 2 Difference, 3 Multiply, 4 Screen, 5 Overlay, 6 Lighten, 7 Darken", Min = 0f, Max = 7f, Value = 0 };
		// The delayed frame is set on texture1 here, not through a port
		Parameters = [source, framesBack, blendMode];
		base._Ready();

		// Not a Control, and under the preview panel, so the parameter rows keep their slot indices
		historyHolder = new Node { Name = "History" };
		GetNode(PreviewPanelPath).AddChild(historyHolder);
		blendModeLabel = GetChild(3).GetChild(0) as Label; // row for parameter 2
	}

	public override void SetResolution(Vector2I newResolution)
	{
		base.SetResolution(newResolution);
		resolution = newResolution;
		foreach (var viewport in history) viewport.Size = newResolution;
	}

	private int FramesBack => Math.Clamp(framesBack.Value.VariantType == Variant.Type.Int ? (int)framesBack.Value : 0, 0, MaxFramesBack);

	/// <summary>Make room for n frames back (n + 1 slots, since this frame's capture takes one). Growing starts the history over.</summary>
	private void EnsureCapacity(int n)
	{
		if (history.Count >= n + 1) return;
		while (history.Count < n + 1)
		{
			var viewport = new SubViewport
			{
				Size = resolution,
				RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
				RenderTargetClearMode = SubViewport.ClearMode.Always,
			};
			var capture = new TextureRect
			{
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.Scale,
			};
			capture.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			viewport.AddChild(capture);
			historyHolder.AddChild(viewport);
			history.Add(viewport);
			captures.Add(capture);
		}
		writeIndex = 0;
		framesCaptured = 0;
	}

	public override void _Process(double delta)
	{
		if (Engine.IsEditorHint()) return;
		int n = FramesBack;
		int mode = blendMode.Value.VariantType == Variant.Type.Int ? (int)blendMode.Value : 0;
		mode = Math.Clamp(mode, 0, BlendModes.Length - 1);
		blendMode.Value = mode;
		if (blendModeLabel != null) blendModeLabel.Text = $"Blend Mode ({BlendModes[mode]})";

		// The base class clears Updated each frame, so read Source before it runs
		Texture2D current = source.Updated && source.Value.VariantType == Variant.Type.Object ? source.Value.As<Texture2D>() : null;
		if (current != lastSource)
		{
			// New or unplugged source: old frames belong to something else
			framesCaptured = 0;
			lastSource = current;
		}

		Texture2D delayed = current;
		if (current != null && n > 0)
		{
			EnsureCapacity(n);
			writeIndex = (writeIndex + 1) % history.Count;
			captures[writeIndex].Texture = current;
			history[writeIndex].RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
			framesCaptured = Math.Min(framesCaptured + 1, history.Count);
			// Frame X-N, clamped to the oldest captured frame; k == 0 means nothing older yet
			int k = Math.Min(n, framesCaptured - 1);
			if (k > 0) delayed = history[(writeIndex - k + history.Count) % history.Count].GetTexture();
		}

		if (_shaderMaterial != null)
		{
			_shaderMaterial.SetShaderParameter("use_texture1", delayed != null);
			if (delayed != null) _shaderMaterial.SetShaderParameter("texture1", delayed);
		}
		base._Process(delta);
	}
}
