using Godot;
using System;
using System.Threading.Tasks;

/// <summary>
/// Lichtenberg, ported from the Processing sketch "tree": a branching network grown cell by cell
/// like an electrical discharge (a Lichtenberg figure). Each step picks cells on the growing edge at random, favouring bright parts
/// of Source (brightness ^ Contrast, so bright areas fill first and the growth traces the picture);
/// each pick joins the figure next to its highest-count neighbour (the sketch's rule). A cell's count
/// is how many cells reach the start through it, so
/// the trunks shine and the tips stay faint. It holds once the frame is full; Reset regrows it.
/// Faster than the sketch: instead of walking every new cell down to the start (millions of cell
/// visits a step), each cell keeps the neighbour it joined and the counts are summed once a frame in
/// one pass back through the fill order. C# because it is far too heavy for GDScript.
/// </summary>
public partial class Lichtenberg : Control
{
	/// <summary>Input tooltips for WavyBoi's Scene node (C# has no script constants).</summary>
	public Godot.Collections.Dictionary WAVYBOI_INFO => new()
	{
		["Source"] = "Image whose bright parts the network grows into first (none: grows evenly in all directions)",
		["Speed"] = "Growth steps per second, in 60s (1 = the sketch's one step per frame at 60 fps; 0 pauses)",
		["Contrast"] = "How strongly brightness steers the growth (the sketch: 2, brightness squared; 0 = ignore Source)",
		["Exponent"] = "Display curve: lower brings out faint tributaries (the sketch: 0.21)",
		["Resolution"] = "Grid width in cells; the height follows the frame's shape (the sketch: 1600). Changing it restarts",
		["StartX"] = "Where the network starts, 0 left to 1 right (used from the next Reset)",
		["StartY"] = "Where the network starts, 0 top to 1 bottom (used from the next Reset)",
		["Reset"] = "Regrows from the start when it rises past 0.5 (wire Onset or a Beat Clock)",
	};

	[ExportGroup("Inputs")]
	[Export] public Texture2D Source { get; set; }
	[Export(PropertyHint.Range, "0,8")] public float Speed { get; set; } = 1f;
	[Export(PropertyHint.Range, "0,8")] public float Contrast { get; set; } = 2f;
	[Export(PropertyHint.Range, "0.02,2")] public float Exponent { get; set; } = 0.21f;
	[Export(PropertyHint.Range, "64,3840")]
	public int Resolution
	{
		get => resolution;
		set { value = Math.Clamp(value, 16, 3840); if (value != resolution) { resolution = value; restartPending = true; } }
	}
	[Export(PropertyHint.Range, "0,1")] public float StartX { get; set; } = 0.5f;
	[Export(PropertyHint.Range, "0,1")] public float StartY { get; set; } = 0.5f;
	[Export(PropertyHint.Range, "0,1")]
	public float Reset
	{
		get => reset;
		set { if (value > 0.5f && reset <= 0.5f) restartPending = true; reset = value; }
	}
	[ExportGroup("")]

	private const double StepRate = 60.0;
	private const double FloorWeight = 0.01 / (255.0 * 255.0);   // the sketch: 0.01 + gray^2, gray in 0-255

	private int resolution = 1600;
	private float reset;
	private bool restartPending = true;
	private int width, height;
	// Filled cells are numbered in fill order; a cell's parent always has a lower number, so one pass
	// from the newest down sums every count, reading memory in order.
	private int[] number;                // per cell: its fill number, or -1 while empty
	private int[] order;                 // per fill number: the cell
	private int[] parent;                // per fill number: the fill number of the neighbour it joined (-1: the start)
	private int[] count;                 // per fill number: cells reaching the start through it, as of the
	                                     // last finished pass (1 for cells filled since), steering new joins
	private int[] countBack;             // the next pass's counts, written on a worker thread
	private byte[] pixelsBack;           // the next pass's image
	private Task pass;                   // the pass in flight, if any
	private int passFilled;              // cells the pass in flight covers
	private int[] shade;                 // count -> brightness, for small counts
	private float shadeExponent = -1f;
	private int shadeTotal;
	private bool countsDirty;
	private float passExponent;
	private bool[] onEdge;               // waiting on the growing edge
	private int[] edge;                  // edge cells, packed
	private int[] edgeSlot;              // a cell's index in edge, or -1
	private int edgeCount;
	private double[] fenwick;            // pick weights of the edge slots, for weighted random picks
	private float[] weight;              // per cell
	private byte[] pixels;
	private Image image;
	private ImageTexture texture;
	private readonly Random rng = new();
	private double pendingSteps;
	private int framesSinceWeights;
	private Texture2D weightsFrom;
	private float weightsContrast = -1f;
	private TextureRect view;

	/// <summary>Cells still waiting on the growing edge (0 once the frame is full).</summary>
	public int EdgeCount => edgeCount;
	/// <summary>Cells filled so far.</summary>
	public int Filled { get; private set; }
	public Vector2I GridSize => new(width, height);
	/// <summary>Growth steps taken since the last restart.</summary>
	public int Steps { get; private set; }

	public override void _Ready()
	{
		view = GetNode<TextureRect>("View");
	}

	private void Restart()
	{
		restartPending = false;
		pass?.Wait();
		pass = null;
		countsDirty = true;
		Vector2 size = GetViewportRect().Size;
		if (size.X < 1 || size.Y < 1) size = new Vector2(1920, 1080);
		width = resolution;
		height = Math.Max(1, (int)Math.Round(resolution * size.Y / size.X));
		int n = width * height;
		number = new int[n];
		Array.Fill(number, -1);
		count = new int[n];
		countBack = new int[n];
		pixelsBack = new byte[n];
		onEdge = new bool[n];
		edge = new int[n];
		edgeSlot = new int[n];
		Array.Fill(edgeSlot, -1);
		fenwick = new double[n + 1];
		weight = new float[n];
		parent = new int[n];
		order = new int[n];
		pixels = new byte[n];
		edgeCount = 0;
		Filled = 0;
		Steps = 0;
		LoadWeights();
		int sx = Math.Clamp((int)(StartX * width), 0, width - 1), sy = Math.Clamp((int)(StartY * height), 0, height - 1);
		AddEdge(sy * width + sx);
		image = Image.CreateFromData(width, height, false, Image.Format.L8, pixels);
		texture = ImageTexture.CreateFromImage(image);
		view.Texture = texture;
	}

	/// <summary>Per-cell pick weights from Source's brightness (the sketch: 0.22 R + 0.71 G + 0.07 B).</summary>
	private void LoadWeights()
	{
		weightsFrom = Source;
		weightsContrast = Contrast;
		framesSinceWeights = 0;
		var lut = new float[256];
		for (int i = 0; i < 256; i++) lut[i] = (float)(FloorWeight + Math.Pow(i / 255.0, Contrast));
		Image img = Source?.GetImage();
		if (img == null || img.IsEmpty() || Contrast <= 0f) Array.Fill(weight, 1f);
		else
		{
			img = (Image)img.Duplicate();
			if (img.IsCompressed()) img.Decompress();
			img.Convert(Image.Format.Rgb8);
			img.Resize(width, height, Image.Interpolation.Bilinear);
			byte[] rgb = img.GetData();
			for (int i = 0; i < weight.Length; i++)
				weight[i] = lut[Math.Clamp((int)(0.22f * rgb[3 * i] + 0.71f * rgb[3 * i + 1] + 0.07f * rgb[3 * i + 2] + 0.5f), 0, 255)];
		}
		// the edge's weights follow
		Array.Clear(fenwick);
		for (int s = 0; s < edgeCount; s++) FenwickAdd(s, weight[edge[s]]);
	}

	private void FenwickAdd(int slot, double delta)
	{
		for (int i = slot + 1; i < fenwick.Length; i += i & -i) fenwick[i] += delta;
	}

	private double FenwickTotal()
	{
		double total = 0;
		for (int i = edgeCount; i > 0; i -= i & -i) total += fenwick[i];
		return total;
	}

	/// <summary>The edge slot whose cumulative weight passes target.</summary>
	private int FenwickFind(double target)
	{
		int pos = 0;
		int step = 1;
		while (step * 2 < fenwick.Length) step *= 2;
		for (; step > 0; step >>= 1)
		{
			int next = pos + step;
			if (next < fenwick.Length && fenwick[next] < target) { pos = next; target -= fenwick[next]; }
		}
		return Math.Min(pos, edgeCount - 1);
	}

	private void AddEdge(int cell)
	{
		onEdge[cell] = true;
		edge[edgeCount] = cell;
		edgeSlot[cell] = edgeCount;
		FenwickAdd(edgeCount, weight[cell]);
		edgeCount++;
	}

	private void RemoveEdgeSlot(int slot)
	{
		int cell = edge[slot];
		int last = edgeCount - 1;
		int lastCell = edge[last];
		FenwickAdd(slot, weight[lastCell] - weight[cell]);
		FenwickAdd(last, -weight[lastCell]);
		edge[slot] = lastCell;
		edgeSlot[lastCell] = slot;
		edgeSlot[cell] = -1;
		onEdge[cell] = false;
		edgeCount--;
	}

	/// <summary>One of the sketch's update() calls: (edge size)^0.95 picks, each joined to the figure.</summary>
	public void Step()
	{
		int picks = (int)Math.Pow(edgeCount, 0.95);
		Span<int> candidates = stackalloc int[4];
		for (int p = 0; p < picks && edgeCount > 0; p++)
		{
			double total = FenwickTotal();
			int slot = total > 0 ? FenwickFind(rng.NextDouble() * total) : rng.Next(edgeCount);
			int cell = edge[slot];
			RemoveEdgeSlot(slot);
			int x = cell % width, y = cell / width;
			int found = 0;
			int best = 1;
			// the sketch's neighbour order and rule: below, left, above, right; keep each that is at
			// least as high as the best so far, then pick one of those at random
			for (int k = 0; k < 4; k++)
			{
				int nx = x, ny = y;
				switch (k) { case 0: ny++; break; case 1: nx--; break; case 2: ny--; break; default: nx++; break; }
				if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
				int neighbour = ny * width + nx;
				int num = number[neighbour];
				if (num < 0) { if (!onEdge[neighbour]) AddEdge(neighbour); }
				else if (count[num] >= best) { best = count[num]; candidates[found++] = num; }
			}
			parent[Filled] = found == 0 ? -1 : candidates[rng.Next(found)];
			count[Filled] = 1;
			number[cell] = Filled;
			order[Filled++] = cell;
		}
		Steps++;
		countsDirty = true;
	}

	/// <summary>
	/// Sums the counts and shades the image in one pass, newest cell first: by the time a cell is
	/// reached every cell joined to it has passed its count on, so its count is final. Runs on a
	/// worker thread; it only reads the first <paramref name="filled"/> cells, which no longer change.
	/// </summary>
	private void SumAndShade(int filled, int[] sums, byte[] image, int[] lut, float exponent, int total)
	{
		int[] parent = this.parent, order = this.order;
		Array.Fill(sums, 1, 0, filled);
		for (int i = filled - 1; i >= 0; i--)
		{
			int c = sums[i];
			image[order[i]] = (byte)(c < lut.Length ? lut[c] : Brightness(c, exponent, total));
			int up = parent[i];
			if (up >= 0) sums[up] += c;
		}
	}

	private static int Brightness(int count, float exponent, int total) =>
		(int)Math.Clamp(Math.Pow(count / (double)total, exponent) * 255.0, 0, 255);

	private int[] ShadeTable()
	{
		int total = width * height;
		if (shade == null || shadeExponent != Exponent || shadeTotal != total)
		{
			shadeExponent = Exponent;
			shadeTotal = total;
			var table = new int[Math.Min(total, 1 << 16) + 1];
			for (int c = 0; c < table.Length; c++) table[c] = Brightness(c, Exponent, total);
			shade = table;
		}
		return shade;
	}

	/// <summary>Shows a finished pass and hands its counts to the growth.</summary>
	private void FinishPass()
	{
		pass = null;
		(count, countBack) = (countBack, count);
		for (int i = passFilled; i < Filled; i++) count[i] = 1;   // filled while the pass ran
		(pixels, pixelsBack) = (pixelsBack, pixels);
		image.SetData(width, height, false, Image.Format.L8, pixels);
		texture.Update(image);
	}

	private void StartPass()
	{
		countsDirty = false;
		passFilled = Filled;
		passExponent = Exponent;
		int[] lut = ShadeTable();
		int filled = Filled, total = width * height;
		int[] sums = countBack;
		byte[] target = pixelsBack;
		float exponent = Exponent;
		pass = Task.Run(() => SumAndShade(filled, sums, target, lut, exponent, total));
	}

	public override void _ExitTree()
	{
		pass?.Wait();
	}

	public override void _Process(double delta)
	{
		if (restartPending || number == null) Restart();
		// Follow Source: at once when it or Contrast changes, every half second for moving pictures
		framesSinceWeights++;
		if (Source != weightsFrom || Contrast != weightsContrast || (Source is ViewportTexture && framesSinceWeights >= 30)) LoadWeights();

		pendingSteps = Math.Min(pendingSteps + delta * StepRate * Speed, 2.0);
		while (pendingSteps >= 1.0 && edgeCount > 0)
		{
			pendingSteps -= 1.0;
			Step();
		}
		if (edgeCount == 0) pendingSteps = 0;   // full: hold until Reset

		// The display runs a frame behind: a pass started this frame is shown on the next
		if (pass != null && pass.IsCompleted) FinishPass();
		if (pass == null && (countsDirty || Exponent != passExponent)) StartPass();
	}
}
