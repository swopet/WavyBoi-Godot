using Godot;

public partial class SubtractNode : ArithmeticNode
{
	protected override string NodeTitle => "Subtract";
	protected override string Symbol => "−";
	protected override float DefaultB => 0.0f;
	protected override float Combine(float x, float y) => x - y;
}
