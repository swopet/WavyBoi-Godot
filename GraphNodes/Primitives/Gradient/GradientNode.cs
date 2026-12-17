using Godot;
using System;
using System.Linq;

public partial class GradientNode : GraphNode, IGraphNode, ISerializableNode, IDescribedInputs
{
    public InputInfo DescribeInput(int port) =>
        port >= 0 && port < colorHBoxes.Length
            ? new InputInfo(port == 0 ? "First color (left end of the gradient)" : port == colorHBoxes.Length - 1 ? "Last color (right end of the gradient)" : $"Color {port + 1} along the gradient")
            : InputInfo.None;

    [Export] public Gradient gradient;
    [Export] public GradientTexture2D gradientTexture;
    private int bands;
    GradientColorHBox[] colorHBoxes = [];
    private bool collapsed;
    private Button collapseButton;
    public override void _Ready()
    {
        bands = 1;
        // Sub-resources from the .tscn are shared by every instance of this scene;
        // give each node its own copy so gradients don't overwrite each other
        gradient = (Gradient)gradient.Duplicate();
        gradientTexture = (GradientTexture2D)gradientTexture.Duplicate();
        gradientTexture.Gradient = gradient;
        GetNode<TextureRect>("GradientPreviewHBox/TextureRect").Texture = gradientTexture;
        colorHBoxes = GetChildren().OfType<GradientColorHBox>().ToArray();
        GD.Print($"Found {colorHBoxes.Length} GradientColorHBoxes");
        colorHBoxes[0].upButton.Disabled = true;
        colorHBoxes[^1].downButton.Disabled = true;
        for(int i = 0; i < colorHBoxes.Length; i++)
        {
            ConnectSignals(colorHBoxes[i]);
            SetSlotEnabledLeft(i+1, true);
            SetSlotTypeLeft(i+1, (int)SlotType.Color);
        }
        AddColor();
        AddColor();
        GetNode<LineEdit>("GradientPreviewHBox/LineEdit").Text = bands.ToString();
        SetSlotEnabledRight(0, true);
        SetSlotTypeRight(0, (int)SlotType.Texture);

        collapseButton = new Button { Flat = true, FocusMode = FocusModeEnum.None };
        collapseButton.Pressed += () => SetCollapsed(!collapsed);
        GetTitlebarHBox().AddChild(collapseButton);
        SetCollapsed(false);
    }

    /// <summary>
    /// Collapsed shows just the gradient preview; each colour row shrinks to a thin strip of its
    /// colour instead of hiding, because a hidden row would shift the ports of the rows below it
    /// and move their wires.
    /// </summary>
    public void SetCollapsed(bool value)
    {
        collapsed = value;
        collapseButton.Text = collapsed ? "▸" : "▾";
        collapseButton.TooltipText = collapsed ? "Show the colour controls" : "Collapse to the preview";
        foreach (var name in new[] { "LineEdit", "Button", "SaveButton" })
            GetNode<Control>("GradientPreviewHBox/" + name).Visible = !collapsed;
        var preview = GetNode<TextureRect>("GradientPreviewHBox/TextureRect");
        preview.SizeFlagsHorizontal = collapsed ? SizeFlags.ExpandFill : SizeFlags.Fill;
        preview.CustomMinimumSize = new Vector2(collapsed ? 120 : 80, collapsed ? 24 : 16);
        foreach (var hbox in colorHBoxes) ApplyCollapsed(hbox);
        // Shrink to fit (Size only grows on its own)
        Size = Vector2.Zero;
    }

    private void ApplyCollapsed(GradientColorHBox hbox)
    {
        foreach (var control in new Control[] { hbox.colorPicker, hbox.deleteButton, hbox.upButton, hbox.downButton })
            control.Visible = !collapsed;
        var swatch = hbox.GetNodeOrNull<ColorRect>("Swatch");
        if (swatch == null)
        {
            swatch = new ColorRect { Name = "Swatch", CustomMinimumSize = new Vector2(0, 8), SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
            hbox.AddChild(swatch);
        }
        swatch.Visible = collapsed;
        swatch.Color = hbox.colorPicker.Color;
    }

    private void ConnectSignals(GradientColorHBox hbox)
    {
        hbox.colorPicker.ColorChanged += (Color _) => UpdateGradient();
        hbox.deleteButton.Pressed += () => DeleteColor(hbox);
        hbox.upButton.Pressed += () => MoveColorUp(hbox);
        hbox.downButton.Pressed += () => MoveColorDown(hbox);
    }

    private void UpdateGradient()
    {
        colorHBoxes = GetChildren().OfType<GradientColorHBox>().ToArray();
        gradient.Colors = colorHBoxes.Select(hbox => hbox.colorPicker.Color).ToArray();
        if (collapseButton != null) foreach (var hbox in colorHBoxes) ApplyCollapsed(hbox);
        if (colorHBoxes.Length == 1)
        {
            gradient.Offsets = new float[] { 0.0f };
            return;
        }
        gradient.Offsets = colorHBoxes.Select((hbox, index) => (float)index / (colorHBoxes.Length - 1)).ToArray();
        gradientTexture.Width = gradient.Colors.Length + (bands-1) * (gradient.Colors.Length - 1);
    }

    public void MoveColorUp(GradientColorHBox hbox)
    {
        int index = Array.IndexOf(colorHBoxes, hbox);
        if (index <= 0) return;
        (colorHBoxes[index].colorPicker.Color, colorHBoxes[index - 1].colorPicker.Color) = (colorHBoxes[index - 1].colorPicker.Color, colorHBoxes[index].colorPicker.Color);
        UpdateGradient();
    }

    public void OnLineEditTextSubmitted(string newText)
    {
        if (int.TryParse(newText, out int newBands) && newBands > 0)
        {
            bands = newBands;
            gradientTexture.Width = gradient.Colors.Length + (bands-1) * (gradient.Colors.Length - 1);
        }
        else
        {
            GetNode<LineEdit>("GradientPreviewHBox/LineEdit").Text = bands.ToString();
        }
    }

    public void MoveColorDown(GradientColorHBox hbox)
    {
        int index = Array.IndexOf(colorHBoxes, hbox);
        if (index < 0 || index >= colorHBoxes.Length - 1) return;
        (colorHBoxes[index].colorPicker.Color, colorHBoxes[index + 1].colorPicker.Color) = (colorHBoxes[index + 1].colorPicker.Color, colorHBoxes[index].colorPicker.Color);
        UpdateGradient();
    }

    public void AddColor()
    {
        colorHBoxes[^1].downButton.Disabled = false;
        var newHBox = colorHBoxes[^1].Duplicate() as GradientColorHBox;
        AddChild(newHBox);
        colorHBoxes = GetChildren().OfType<GradientColorHBox>().ToArray();
        SetSlotEnabledLeft(colorHBoxes.Length, true);
        SetSlotTypeLeft(colorHBoxes.Length, (int)SlotType.Color);
        colorHBoxes[^1].upButton.Disabled = false;
        ConnectSignals(newHBox);
        UpdateGradient();
    }

    public void DeleteColor(GradientColorHBox hbox)
    {
        if (colorHBoxes.Length == 1) return;
        RemoveChild(hbox);
        hbox.QueueFree();
        colorHBoxes = GetChildren().OfType<GradientColorHBox>().ToArray();
        colorHBoxes[^1].downButton.Disabled = true;
        colorHBoxes[0].upButton.Disabled = true;
        UpdateGradient();
    }

    public void OnSavePresetPressed()
    {
        Dialogs.SaveNamed(this, "Save Gradient Preset", GraphIO.GradientDir, "Gradient", Save);
    }

    public Godot.Collections.Dictionary Save()
    {
        var colors = new Godot.Collections.Array();
        foreach (var hbox in colorHBoxes) colors.Add(GraphIO.ToArray(hbox.colorPicker.Color));
        return new Godot.Collections.Dictionary { ["colors"] = colors, ["bands"] = bands, ["collapsed"] = collapsed };
    }

    public void Load(Godot.Collections.Dictionary data)
    {
        var colors = (Godot.Collections.Array)data["colors"];
        if (colors.Count == 0) return;
        while (colorHBoxes.Length < colors.Count) AddColor();
        while (colorHBoxes.Length > colors.Count) DeleteColor(colorHBoxes[^1]);
        for (int i = 0; i < colors.Count; i++)
        {
            // Setting Color from code doesn't emit ColorChanged, so UpdateGradient is called below
            colorHBoxes[i].colorPicker.Color = GraphIO.ToColor(colors[i]);
        }
        bands = Math.Max(1, (int)data["bands"]);
        GetNode<LineEdit>("GradientPreviewHBox/LineEdit").Text = bands.ToString();
        UpdateGradient();
        if (data.ContainsKey("collapsed")) SetCollapsed((bool)data["collapsed"]);
    }

    Variant IGraphNode.GetOutputData(int outputSlot)
    {
        if (outputSlot == 0)
        {
            var gradientTexture = GetChild(0).GetChild<TextureRect>(0).Texture;
            return gradientTexture as Texture2D;
        }
        return default;
    }

    void IGraphNode.SetInputData(int inputSlot, Variant data)
    {
        // Left port N is color row N. Called every frame by the graph, so it must not throw.
        if (data.VariantType != Variant.Type.Color) return;
        if (inputSlot < 0 || inputSlot >= colorHBoxes.Length) return;
        var color = (Color)data;
        if (colorHBoxes[inputSlot].colorPicker.Color == color) return;
        colorHBoxes[inputSlot].colorPicker.Color = color;
        UpdateGradient();
    }

}
