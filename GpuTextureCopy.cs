using Godot;

/// <summary>
/// A GPU texture that holds a copy of another texture, taken with RenderingDevice.TextureCopy.
/// Taking the copy after a frame has been drawn (RenderingServer.FramePostDraw) captures exactly
/// what the source showed that frame, whatever order Godot drew its viewports in; a capture
/// viewport drawn during the frame instead gets this frame's or last frame's image depending
/// on that order. Matches the source's size and format, re-creating itself when they change.
/// Needs a RenderingDevice renderer (Forward+ or Mobile); check Supported.
/// </summary>
public sealed class GpuTextureCopy : System.IDisposable
{
	public static bool Supported => RenderingServer.GetRenderingDevice() != null;

	/// <summary>The copy, for materials and TextureRects. Null until the first copy.</summary>
	public Texture2Drd Texture { get; private set; }

	private Rid rid;
	private uint width, height;
	private RenderingDevice.DataFormat format;

	/// <summary>Copy <paramref name="source"/> as it is now; false if it has no GPU texture yet or can't be copied.</summary>
	public bool CopyFrom(Texture2D source)
	{
		var rd = RenderingServer.GetRenderingDevice();
		if (rd == null || source == null) return false;
		var sourceRid = RenderingServer.TextureGetRdTexture(source.GetRid());
		if (!sourceRid.IsValid || !rd.TextureIsValid(sourceRid)) return false;
		var sourceFormat = rd.TextureGetFormat(sourceRid);
		if ((sourceFormat.UsageBits & RenderingDevice.TextureUsageBits.CanCopyFromBit) == 0) return false;
		if (!rid.IsValid || sourceFormat.Width != width || sourceFormat.Height != height || sourceFormat.Format != format)
			Create(rd, sourceFormat);
		return rd.TextureCopy(sourceRid, rid, Vector3.Zero, Vector3.Zero, new Vector3(width, height, 1), 0, 0, 0, 0) == Error.Ok;
	}

	/// <summary>Blank the copy to transparent black.</summary>
	public void Clear()
	{
		var rd = RenderingServer.GetRenderingDevice();
		if (rd != null && rid.IsValid) rd.TextureClear(rid, new Color(0, 0, 0, 0), 0, 1, 0, 1);
	}

	private void Create(RenderingDevice rd, RDTextureFormat like)
	{
		Free(rd);
		width = like.Width;
		height = like.Height;
		format = like.Format;
		var textureFormat = new RDTextureFormat
		{
			Format = format,
			Width = width,
			Height = height,
			Depth = 1,
			ArrayLayers = 1,
			Mipmaps = 1,
			TextureType = RenderingDevice.TextureType.Type2D,
			UsageBits = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanCopyToBit
				| RenderingDevice.TextureUsageBits.CanCopyFromBit,
		};
		rid = rd.TextureCreate(textureFormat, new RDTextureView());
		rd.TextureClear(rid, new Color(0, 0, 0, 0), 0, 1, 0, 1);
		Texture ??= new Texture2Drd();
		Texture.TextureRdRid = rid;
	}

	private void Free(RenderingDevice rd)
	{
		if (!rid.IsValid) return;
		if (Texture != null) Texture.TextureRdRid = new Rid();
		rd.FreeRid(rid);
		rid = new Rid();
	}

	public void Dispose()
	{
		var rd = RenderingServer.GetRenderingDevice();
		if (rd != null) Free(rd);
	}
}
