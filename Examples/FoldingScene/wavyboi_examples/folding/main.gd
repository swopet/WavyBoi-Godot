@tool
extends Node3D
## Example scene for WavyBoi's Scene node, ported from an older Godot 3 sketch ("Wavy"): a disc
## folded into a ring of pleats like a paper fan, wrapped in a noise pattern, breathing slowly.
## The exported variables in the "Inputs" group become the node's inputs; WAVYBOI_INFO gives
## their tooltips.

const WAVYBOI_INFO = {
	"speed": "Breathing cycles per second (the original took 6 s per cycle)",
	"phase": "Position in the cycle, 0-1 (wire an LFO or Beat Phase in with Speed 0 to drive it)",
	"pleats": "Number of pleats around the disc (fewer = bigger folds)",
	"radius": "Disc radius (the camera stays put, so this zooms)",
	"fold": "How far each pleat is folded up, in degrees",
	"fold_wave": "How much the fold varies around the disc as it breathes, in degrees",
	"pattern_fold": "Fold angle the noise pattern is wrapped with, in degrees",
	"pattern_wave": "How much the pattern's fold breathes, in degrees",
	"detail": "Scale of the noise pattern (higher = finer)",
	"tint": "Color of the pattern",
}

@export_group("Inputs")
@export_range(0.0, 2.0) var speed := 1.0 / 6.0
@export_range(0.0, 1.0) var phase := 0.0
@export_range(6, 720) var pleats := 360
@export_range(0.5, 4.0) var radius := 2.0
@export_range(0.0, 90.0) var fold := 30.0
@export_range(0.0, 45.0) var fold_wave := 7.5
@export_range(0.0, 90.0) var pattern_fold := 60.0
@export_range(0.0, 45.0) var pattern_wave := 15.0
@export_range(1.0, 60.0) var detail := 15.0
@export var tint := Color.WHITE
@export_group("")

var _cycles := 0.0
var _mesh := ArrayMesh.new()
@onready var _folds: MeshInstance3D = $Folds
@onready var _camera: Camera3D = $Camera3D


func _ready() -> void:
	_folds.mesh = _mesh
	_camera.look_at_from_position(Vector3(0.3, 1.0, 0.3), Vector3.ZERO, Vector3.UP)
	_update()


func _process(delta: float) -> void:
	_cycles += delta * speed
	_update()


func _update() -> void:
	var t := TAU * (_cycles + phase)
	var count := clampi(pleats, 3, 2048)
	_build(radius, count, deg_to_rad(fold), deg_to_rad(fold_wave), t)
	var material := _folds.material_override as ShaderMaterial
	material.set_shader_parameter("resolution", get_viewport().get_visible_rect().size)
	material.set_shader_parameter("reflections", float(count))
	material.set_shader_parameter("fold_angle", deg_to_rad(pattern_fold) + deg_to_rad(pattern_wave) * sin(t + PI / 6.0))
	material.set_shader_parameter("fold_angle_variance", 0.0)
	material.set_shader_parameter("time_mod", t)
	material.set_shader_parameter("detail", detail)
	material.set_shader_parameter("tint", tint)


## A point on the rim at angle theta, folded up about the tangent there.
static func _folded(theta: float, r: float, fold_angle: float, variance: float, t: float) -> Vector3:
	var v := Vector3(cos(theta), 0.0, sin(theta)) * r
	var axis := Vector3(cos(theta + PI / 2.0), 0.0, sin(theta + PI / 2.0))
	return v.rotated(axis, fold_angle + variance * cos(theta + t))


## Rebuilds the disc: per pleat, two triangles from the center to the rim, their shared edge
## pushed out so the pleat folds instead of stretching.
func _build(r: float, count: int, fold_angle: float, variance: float, t: float) -> void:
	var vertices := PackedVector3Array()
	var normals := PackedVector3Array()
	var uvs := PackedVector2Array()
	vertices.resize(count * 6)
	normals.resize(count * 6)
	uvs.resize(count * 6)
	var center_uv := Vector2(0.5, 0.5)
	var alpha := PI / count
	var k := 0
	for i in count:
		var theta_0 := PI / count * i * 2.0
		var theta_1 := PI / count * (i * 2.0 + 1.0)
		var theta_2 := PI / count * (i * 2.0 + 2.0)
		var v0 := _folded(theta_0, r, fold_angle, variance, t)
		var v2 := _folded(theta_2, r, fold_angle, variance, t)
		var beta := asin(clampf(v2.cross(v0).length() / (v0.length() * v2.length()), -1.0, 1.0)) / 2.0
		var theta := acos(clampf(cos(alpha) / cos(beta), -1.0, 1.0))
		var v1 := ((v0 + v2).normalized() * r).rotated((v2 - v0).normalized(), -theta)
		var uv0 := center_uv + 0.5 * Vector2(cos(theta_0), sin(theta_0))
		var uv1 := center_uv + 0.5 * Vector2(cos(theta_1), sin(theta_1))
		var uv2 := center_uv + 0.5 * Vector2(cos(theta_2), sin(theta_2))
		for tri in [[Vector3.ZERO, v0, v1, center_uv, uv0, uv1], [Vector3.ZERO, v1, v2, center_uv, uv1, uv2]]:
			var normal: Vector3 = (tri[1] - tri[0]).cross(tri[0] - tri[2]).normalized()
			for j in 3:
				vertices[k] = tri[j]
				normals[k] = normal
				uvs[k] = tri[3 + j]
				k += 1
	var arrays := []
	arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = vertices
	arrays[Mesh.ARRAY_NORMAL] = normals
	arrays[Mesh.ARRAY_TEX_UV] = uvs
	_mesh.clear_surfaces()
	_mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
