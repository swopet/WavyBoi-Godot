using Godot;

public partial class AddNode : ArithmeticNode
{
	protected override string NodeTitle => "Add";
	protected override string Symbol => "+";
	protected override float DefaultB => 0.0f;
	protected override float Combine(float x, float y) => x + y;
}
