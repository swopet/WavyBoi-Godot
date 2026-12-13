using Godot;

public partial class MultiplyNode : ArithmeticNode
{
	protected override string NodeTitle => "Multiply";
	protected override string Symbol => "×";
	protected override float DefaultB => 1.0f;
	protected override float Combine(float x, float y) => x * y;
}
