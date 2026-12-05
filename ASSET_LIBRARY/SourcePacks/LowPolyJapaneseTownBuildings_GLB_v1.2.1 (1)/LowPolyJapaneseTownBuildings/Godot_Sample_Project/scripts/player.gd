extends CharacterBody3D
## Simple first-person walker for previewing the kit. WASD/arrows move, Shift runs, mouse looks, F = flashlight.
@export var speed := 2.8
@export var run_speed := 6.0
@export var mouse_sensitivity := 0.003
@export var step_height := 0.3     # climbs stair treads and door sills up to this height
@export var auto_dir := Vector2.ZERO  # for automated tests / demos: overrides the keyboard when not zero
var pitch := 0.0
@onready var cam: Camera3D = $Camera3D
@onready var light: SpotLight3D = $Camera3D/Flashlight

func _ready() -> void:
	Input.mouse_mode = Input.MOUSE_MODE_CAPTURED
	floor_snap_length = 0.35

func _unhandled_input(e: InputEvent) -> void:
	if e is InputEventMouseMotion and Input.mouse_mode == Input.MOUSE_MODE_CAPTURED:
		rotate_y(-e.relative.x * mouse_sensitivity)
		pitch = clamp(pitch - e.relative.y * mouse_sensitivity, -1.4, 1.4)
		cam.rotation.x = pitch
	elif e is InputEventKey and e.pressed and not e.echo:
		if e.keycode == KEY_ESCAPE:
			Input.mouse_mode = Input.MOUSE_MODE_VISIBLE
		elif e.keycode == KEY_F:
			light.visible = not light.visible
	elif e is InputEventMouseButton and e.pressed:
		Input.mouse_mode = Input.MOUSE_MODE_CAPTURED

func _physics_process(delta: float) -> void:
	if not is_on_floor():
		velocity.y -= 9.8 * delta
	var v := auto_dir
	if v == Vector2.ZERO:
		if Input.is_key_pressed(KEY_W) or Input.is_key_pressed(KEY_UP): v.y -= 1
		if Input.is_key_pressed(KEY_S) or Input.is_key_pressed(KEY_DOWN): v.y += 1
		if Input.is_key_pressed(KEY_A) or Input.is_key_pressed(KEY_LEFT): v.x -= 1
		if Input.is_key_pressed(KEY_D) or Input.is_key_pressed(KEY_RIGHT): v.x += 1
	var dir := (transform.basis * Vector3(v.x, 0, v.y)).normalized()
	var sp := run_speed if Input.is_key_pressed(KEY_SHIFT) else speed
	velocity.x = dir.x * sp
	velocity.z = dir.z * sp
	move_and_slide()
	if dir != Vector3.ZERO and is_on_floor() and is_on_wall():   # step up stairs / sills
		var fwd := dir * 0.12    # a short hop is enough: the house stairs have 0.25 m treads
		for h in [0.1, 0.2, step_height]:
			var up := Vector3(0, h, 0)
			if not test_move(global_transform, up) and not test_move(global_transform.translated(up), fwd):
				global_position += up + fwd
				break
