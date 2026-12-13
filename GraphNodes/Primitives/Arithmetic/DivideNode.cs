using Godot;

/// <summary>Division by zero gives 0 rather than infinity, so wires downstream stay usable.</summary>
public partial class DivideNode : ArithmeticNode
{
	protected override string NodeTitle => "Divide";
	protected override string Symbol => "÷";
	protected override float DefaultB => 1.0f;
	protected override float Combine(float x, float y) => y == 0.0f ? 0.0f : x / y;
}
