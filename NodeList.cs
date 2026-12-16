using Godot;

[GlobalClass]
public partial class NodeList : Resource
{
    [Export] public Godot.Collections.Dictionary<string, PackedScene> Primitives;
    [Export] public Godot.Collections.Dictionary<string, PackedScene> Shaders;

    [Export] public PackedScene VisualBus;

    public const string OtherCategory = "Other";

    /// <summary>
    /// Submenus of the Primitives menu, in order, each listing primitives in menu order.
    /// Primitives not listed here go under "Other".
    /// </summary>
    public static readonly (string Category, string[] Names)[] PrimitiveCategories =
    [
        ("Values", ["Float", "Integer", "Knob"]),
        ("Time & Motion", ["Time", "LFO"]),
        ("Audio", ["Audio Band", "Loudness", "Onset", "Beat Clock"]),
        ("Math", ["Add", "Subtract", "Multiply", "Divide", "Math", "Map Range", "Cis", "Formula"]),
        ("Routing", ["Mux", "Register"]),
        ("Images & Video", ["Gradient", "Video", "Video Glitch", "Image Sequence", "Scene", "Frame Buffer"]),
    ];

    /// <summary>Submenus of the Shaders menu, like PrimitiveCategories.</summary>
    public static readonly (string Category, string[] Names)[] ShaderCategories =
    [
        ("Patterns", ["BwGrid", "BwSpiral", "Rhombi", "SpiralRhombi", "SquareCircles", "BwHemiArcs", "Moire"]),
        ("Color", ["BwGradient", "RadialHueShift", "MappedHueShift", "LumaReveal", "HueKey", "Mix"]),
        ("Stylize", ["HexDither", "HexDitherSpiral", "SquareGrayscale", "GaussianBlur", "BrightnessBloom", "ContourLines"]),
        ("Transform & Time", ["Kaleidoscope", "FeedbackTransform", "MotionExtract", "RingWarp", "LumaFlip", "LumaSwirl", "LumaWave", "RecurseBoxes", "RecurseSmear"]),
    ];

    public System.Collections.Generic.List<(string Category, System.Collections.Generic.List<string> Names)> GroupedPrimitives() =>
        Group(Primitives.Keys, PrimitiveCategories);

    public System.Collections.Generic.List<(string Category, System.Collections.Generic.List<string> Names)> GroupedShaders() =>
        Group(Shaders.Keys, ShaderCategories);

    /// <summary>
    /// The available names grouped into menu categories, in menu order; empty categories are left
    /// out, and names no category lists go under "Other".
    /// </summary>
    public static System.Collections.Generic.List<(string Category, System.Collections.Generic.List<string> Names)> Group(
        System.Collections.Generic.ICollection<string> available, (string Category, string[] Names)[] categories)
    {
        var groups = new System.Collections.Generic.List<(string, System.Collections.Generic.List<string>)>();
        var listed = new System.Collections.Generic.HashSet<string>();
        foreach (var (category, names) in categories)
        {
            var present = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(names, available.Contains));
            listed.UnionWith(names);
            if (present.Count > 0) groups.Add((category, present));
        }
        var other = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(available, name => !listed.Contains(name)));
        if (other.Count > 0) groups.Add((OtherCategory, other));
        return groups;
    }
}
