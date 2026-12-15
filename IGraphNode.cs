using Godot;
using System;

/// <summary>
/// Interface for nodes in the visual graph that can pass data between each other.
/// Implements the visitor pattern to pass data through connections in _Process.
/// </summary>
public interface IGraphNode
{
	/// <summary>
	/// Get the output data for a specific output slot.
	/// </summary>
	/// <param name="outputSlot">The output slot index</param>
	/// <returns>The data to pass to connected nodes</returns>
	Variant GetOutputData(int outputSlot);

	/// <summary>
	/// Receive input data from a connected node on a specific input slot.
	/// </summary>
	/// <param name="inputSlot">The input slot index</param>
	/// <param name="data">The data received from the connected node</param>
	void SetInputData(int inputSlot, Variant data);
}

/// <summary>
/// Implemented by graph nodes that render into a SubViewport and need to match the output resolution.
/// </summary>
public interface IResolutionDependent
{
	void SetResolution(Vector2I resolution);
}

/// <summary>
/// Implemented by graph nodes whose settings are saved with a Module or preset.
/// Save returns JSON-safe data; Load is called after the node has entered the tree.
/// </summary>
public interface ISerializableNode
{
	Godot.Collections.Dictionary Save();
	void Load(Godot.Collections.Dictionary data);
}

/// <summary>What an input does, shown as its tooltip; Min/Max is the suggested range of a numeric input.</summary>
public readonly record struct InputInfo(string Description, float? Min = null, float? Max = null)
{
	public static readonly InputInfo None = new(null);
	public bool IsEmpty => string.IsNullOrWhiteSpace(Description) && Min == null;
}

/// <summary>
/// Implemented by graph nodes that can say what their inputs do (for tooltips) and what value an
/// input currently has (so right-clicking an empty input can create a primitive holding that value).
/// Ports are input port indices, as in IGraphNode.SetInputData.
/// </summary>
public interface IDescribedInputs
{
	InputInfo DescribeInput(int port);

	/// <summary>The value the input uses right now (Nil if unknown or not a plain value).</summary>
	Variant GetCurrentInputValue(int port) => default;
}

/// <summary>
/// Nodes with inputs that can't be wired together (e.g. Period and Frequency): connecting one
/// removes the wires into the others.
/// </summary>
public interface IExclusiveInputs
{
	System.Collections.Generic.IEnumerable<int> ExclusiveWith(int port);
}

/// <summary>
/// Nodes whose outputs are normalized 0-1 signals (knobs, audio levels, LFOs). Module inputs map
/// such a signal onto their range instead of clamping it.
/// </summary>
public interface INormalizedOutput
{
	bool IsNormalizedOutput(int port);

	public static bool IsNormalized(object node, int port) => node is INormalizedOutput n && n.IsNormalizedOutput(port);
}

/// <summary>
/// Nodes whose output is their input from the previous frame (Frame Buffer, Register). Wires out
/// of one don't make this frame depend on anything, so loops through one are allowed.
/// </summary>
public interface IFeedbackNode { }
