extends Control
## Boids, ported from the Processing sketch "Boids": a flock that steers toward its neighbours'
## centre, matches their heading and keeps its distance, held inside a circle. It is drawn as
## soft blobs that merge where boids crowd, in grayscale: black on the boids, white away from
## them. The built-in "Boid Blobs" module feeds this into HexDither for the sketch's hex look.
## The flock lives in the sketch's 512-unit world, fitted to the frame's short side, and steps
## 60 times a second (x Speed), so its numbers are the sketch's per-frame ones.

const WAVYBOI_INFO = {
	"count": "Number of boids (changing it restarts the flock)",
	"speed": "Simulation speed (1 = the sketch's 60 steps a second; 0 freezes)",
	"speed_limit": "Fastest a boid flies, in world units per step",
	"centering": "How strongly boids steer toward the centre of the boids they can see",
	"avoidance": "How strongly boids push away from boids that are too close",
	"matching": "How strongly boids match the heading of the boids they can see",
	"boundary": "Radius of the circle that holds the flock, in world units (the world is 512 across)",
	"blob_radius": "Radius of each boid's blob, in world units",
	"merge": "How far apart blobs still melt together (0 = separate circles)",
	"loop": "Seconds after which the flock returns to where it started, for seamless clips (0 = never; the sketch: 0.4)",
	"flock_seed": "Random seed for the starting flock (changing it restarts the flock)",
}

const WORLD := 512.0
const CELL := 32.0
const GRID := 16
const STEP_RATE := 60.0
const MAX_BOIDS := 512

@export_group("Inputs")
@export_range(1, 512) var count := 240:
	set(value):
		value = clampi(value, 1, MAX_BOIDS)
		if value != count:
			count = value
			_restart_pending = true
@export_range(0.0, 4.0) var speed := 1.0
@export_range(1.0, 60.0) var speed_limit := 20.0
@export_range(0.0, 0.05) var centering := 0.005
@export_range(0.0, 0.1) var avoidance := 0.01
@export_range(0.0, 0.5) var matching := 0.05
@export_range(20.0, 256.0) var boundary := 200.0
@export_range(1.0, 60.0) var blob_radius := 12.0
@export_range(0.0, 100.0) var merge := 36.0
@export_range(0.0, 10.0) var loop := 0.0
@export_range(0, 1000) var flock_seed := 0:
	set(value):
		if value != flock_seed:
			flock_seed = value
			_restart_pending = true
@export_group("")

var _restart_pending := true
var _rng := RandomNumberGenerator.new()
var _pos := PackedVector2Array()
var _vel := PackedVector2Array()
var _last_vel := PackedVector2Array()
var _start_pos := PackedVector2Array()
var _start_vel := PackedVector2Array()
var _vis_range := PackedFloat32Array()
var _min_dist := PackedFloat32Array()
var _grid: Array[PackedInt32Array] = []
var _counter := 0
var _pending_steps := 0.0
var _uniform := PackedVector2Array()
@onready var _blobs: ColorRect = $Blobs


func _ready() -> void:
	_uniform.resize(MAX_BOIDS)
	_grid.resize(GRID * GRID)


func _restart() -> void:
	_restart_pending = false
	_rng.seed = flock_seed
	var centre := Vector2(WORLD / 2.0, WORLD / 2.0)
	_pos.resize(count)
	_vel.resize(count)
	_last_vel.resize(count)
	_start_pos.resize(count)
	_start_vel.resize(count)
	_vis_range.resize(count)
	_min_dist.resize(count)
	for i in count:
		var p := Vector2(_rng.randf_range(-200.0, 200.0), _rng.randf_range(-200.0, 200.0))
		var angle := p.angle() + _rng.randf_range(-PI / 4.0, PI / 4.0)
		var v := Vector2.from_angle(angle) * _rng.randf_range(5.0, 10.0)
		var r := minf(boundary, 200.0)
		if p.length() > r:
			p *= r / p.length()
		p += centre
		_pos[i] = p
		_start_pos[i] = p
		_vel[i] = v
		_last_vel[i] = v
		_start_vel[i] = v
		_vis_range[i] = _rng.randf_range(28.0, 44.0)
		_min_dist[i] = _rng.randf_range(20.0, _vis_range[i] - 2.0)
	_counter = 0
	_index()


func _index() -> void:
	for c in _grid.size():
		_grid[c] = PackedInt32Array()
	for i in _pos.size():
		var cell := clampi(int(_pos[i].y / CELL), 0, GRID - 1) * GRID + clampi(int(_pos[i].x / CELL), 0, GRID - 1)
		_grid[cell].append(i)


## The sketch's assign_start_positions_naive: hand each starting spot to the nearest boid not yet
## given one, so the flock can be steered back to its start without crossing itself much.
func _assign_starts() -> void:
	var n := _pos.size()
	var spots := PackedVector2Array(_start_pos)
	var spot_vel := PackedVector2Array(_start_vel)
	var order := range(n)
	order.shuffle()
	var taken := PackedByteArray()
	taken.resize(n)
	for k in order:
		var best := -1
		var best_d := INF
		for i in n:
			if taken[i] == 0:
				var d := _pos[i].distance_squared_to(spots[k])
				if d < best_d:
					best_d = d
					best = i
		taken[best] = 1
		_start_pos[best] = spots[k]
		_start_vel[best] = spot_vel[k]


func _step() -> void:
	var n := _pos.size()
	var loop_steps := 0
	if loop > 0.0:
		loop_steps = int(round(loop * STEP_RATE))
	var loop_start := loop_steps / 2
	var loop_factor := 0.0
	if loop_steps >= 4:
		if _counter % loop_steps == loop_start:
			_assign_starts()
		loop_factor = smoothstep(float(loop_start), float(loop_steps), float(_counter % loop_steps))
	var centre := Vector2(WORLD / 2.0, WORLD / 2.0)

	for i in n:
		var v := _vel[i]
		# limit speed
		var sp := v.length()
		if sp > speed_limit:
			v = v / sp * speed_limit
		if sp < 1.0:
			v *= 1.1
		if sp < 0.01:
			v += Vector2(_rng.randf_range(-0.02, 0.02), _rng.randf_range(-0.02, 0.02))
		# the boids this one can see
		var p := _pos[i]
		var vr := _vis_range[i]
		var md := _min_dist[i]
		var reach := ceili(vr / CELL)
		var cx := int(p.x / CELL)
		var cy := int(p.y / CELL)
		var seen := 0
		var mass := Vector2.ZERO
		var heading := Vector2.ZERO
		var push := Vector2.ZERO
		for gy in range(maxi(cy - reach, 0), mini(cy + reach, GRID - 1) + 1):
			for gx in range(maxi(cx - reach, 0), mini(cx + reach, GRID - 1) + 1):
				for j in _grid[gy * GRID + gx]:
					if j == i:
						continue
					var d := p - _pos[j]
					var dl := d.length()
					if dl > vr:
						continue
					seen += 1
					mass += _pos[j]
					heading += _last_vel[j]
					if dl < md:
						push += d * (1.1 - dl / md)
						if dl < md / 4.0:
							push += Vector2(_rng.randf_range(-md, md), _rng.randf_range(-md, md))
		if seen > 0:
			v += (mass / seen - p) * centering
			v += (heading / seen - v) * matching
		v += push * avoidance
		# steer back toward the start when looping
		if loop_factor > 0.0:
			var target := _start_pos[i] - _start_vel[i] * (4.0 - 4.0 * loop_factor) - p
			target /= float(loop_steps - _counter % loop_steps)
			v = v.lerp(target, loop_factor)
		# held inside the circle
		var out := p - centre
		if out.length() > boundary:
			v -= out.normalized() * 2.0
		_vel[i] = v

	for i in n:
		_pos[i] = (_pos[i] + _vel[i]).clamp(Vector2.ZERO, Vector2(WORLD - 1.0, WORLD - 1.0))
		_last_vel[i] = _vel[i]
	_index()
	_counter += 1


func _process(delta: float) -> void:
	if _restart_pending:
		_restart()
	_pending_steps = minf(_pending_steps + delta * STEP_RATE * speed, 4.0)
	while _pending_steps >= 1.0:
		_pending_steps -= 1.0
		_step()
	for i in _pos.size():
		_uniform[i] = _pos[i]
	var material := _blobs.material as ShaderMaterial
	material.set_shader_parameter("boids", _uniform)
	material.set_shader_parameter("count", _pos.size())
	material.set_shader_parameter("size", get_viewport_rect().size)
	material.set_shader_parameter("blob_radius", blob_radius)
	material.set_shader_parameter("merge", merge)
