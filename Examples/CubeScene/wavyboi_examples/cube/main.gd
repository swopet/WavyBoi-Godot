extends Node3D
## The simplest Scene node example: every exported variable becomes an input.
## radius -> one Float input; angles (a Vector3) -> three: angles.x, angles.y, angles.z.

const WAVYBOI_INFO = {
	"radius": "Distance from the cube's center to each face",
	"angles": "Cube rotation in degrees",
}

@export_range(0.1, 3.0) var radius := 1.0
@export_custom(PROPERTY_HINT_RANGE, "-180,180") var angles := Vector3(20, 30, 0)

@onready var _cube: MeshInstance3D = $Cube

func _process(_delta: float) -> void:
	_cube.scale = Vector3.ONE * radius
	_cube.rotation_degrees = angles
