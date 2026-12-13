extends Node3D
## Example scene for WavyBoi's Scene node: a ring of shapes orbiting over a floor.
## The exported variables in the "Inputs" group become the node's inputs, and
## WAVYBOI_INFO gives their tooltips (doc comments aren't kept at runtime).

const WAVYBOI_INFO = {
	"speed": "Orbit turns per second",
	"count": "Number of shapes in the ring",
	"radius": "Ring radius",
	"tint": "Shape color",
	"glow": "How strongly the shapes light up on their own",
	"shape": "Shape of each item",
	"spin_axis": "Axis each shape tumbles around",
	"screen": "Image shown on the floor",
}

@export_group("Inputs")
@export_range(-2.0, 2.0) var speed := 0.25
@export_range(1, 32) var count := 8:
	set(value):
		count = clampi(value, 1, 64)
		_rebuild()
@export_range(0.5, 5.0) var radius := 2.0
@export var tint := Color(0.2, 0.6, 1.0)
@export_range(0.0, 4.0) var glow := 0.5
@export_enum("Cube", "Sphere", "Torus") var shape := 0:
	set(value):
		shape = value
		_rebuild()
@export var spin_axis := Vector3(0.3, 1.0, 0.0)
@export var screen: Texture2D
@export_group("")

## Not in the Inputs group, so not an input
@export var debug_label := "orbit"

var _pivot: Node3D
var _material := StandardMaterial3D.new()
var _floor_material := StandardMaterial3D.new()

func _ready() -> void:
	_pivot = Node3D.new()
	add_child(_pivot)
	var floor := MeshInstance3D.new()
	var plane := PlaneMesh.new()
	plane.size = Vector2(8, 8)
	floor.mesh = plane
	floor.position.y = -1.0
	floor.material_override = _floor_material
	add_child(floor)
	_rebuild()

func _rebuild() -> void:
	if _pivot == null:
		return
	for child in _pivot.get_children():
		child.queue_free()
	var mesh: Mesh = [BoxMesh.new(), SphereMesh.new(), TorusMesh.new()][clampi(shape, 0, 2)]
	for i in count:
		var item := MeshInstance3D.new()
		item.mesh = mesh
		item.scale = Vector3.ONE * 0.4
		item.material_override = _material
		_pivot.add_child(item)

func _process(delta: float) -> void:
	_pivot.rotate_y(speed * TAU * delta)
	var axis := spin_axis.normalized() if spin_axis.length() > 0.001 else Vector3.UP
	var items := _pivot.get_children()
	for i in items.size():
		var item: Node3D = items[i]
		var angle := TAU * i / items.size()
		item.position = Vector3(cos(angle), 0.0, sin(angle)) * radius
		item.rotate(axis, delta * 2.0)
	_material.albedo_color = tint
	_material.emission_enabled = glow > 0.0
	_material.emission = tint
	_material.emission_energy_multiplier = glow
	_floor_material.albedo_texture = screen
	_floor_material.albedo_color = Color.WHITE if screen else Color(0.15, 0.15, 0.15)
