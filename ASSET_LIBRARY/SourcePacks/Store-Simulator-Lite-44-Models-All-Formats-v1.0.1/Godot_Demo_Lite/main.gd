extends Node3D
# Fly through the example scenes. Keys: 1..1 scene  WASD move  Q/E down/up  Shift fast  Right mouse look  C ceiling  F1 help
var scenes := ["lite_shop"]
var cams := [[[-0.8, 1.55, 1.8], [-0.3, 1.0, -1.5]]]
var current: Node
var yaw := 0.0
var pitch := 0.0
var cam: Camera3D
var hud: Label

func _ready() -> void:
	cam = $Camera3D
	hud = $HUD/Label
	var idx := 0
	for a in OS.get_cmdline_user_args():
		if a.begins_with("scene="): idx = int(a.substr(6)) - 1
	load_scene(clampi(idx, 0, scenes.size() - 1))

func load_scene(i: int) -> void:
	if current: current.queue_free()
	current = load("res://scenes/%s.tscn" % scenes[i]).instantiate()
	add_child(current)
	var c = cams[i]
	cam.position = Vector3(c[0][0], c[0][1], c[0][2])
	cam.look_at(Vector3(c[1][0], c[1][1], c[1][2]))
	yaw = cam.rotation.y
	pitch = cam.rotation.x
	hud.text = scenes[i] + "  -  keys 1..1: scene, WASD/QE: move, Shift: fast, right mouse: look, C: ceiling"

func _unhandled_input(event: InputEvent) -> void:
	if event is InputEventKey and event.pressed:
		var k: int = event.keycode - KEY_1
		if k >= 0 and k < scenes.size(): load_scene(k)
		if event.keycode == KEY_C and current:
			for n in current.get_children():
				if n.is_in_group("ceiling"): n.visible = not n.visible
	if event is InputEventMouseMotion and Input.is_mouse_button_pressed(MOUSE_BUTTON_RIGHT):
		yaw -= event.relative.x * 0.003
		pitch = clamp(pitch - event.relative.y * 0.003, -1.5, 1.5)
		cam.rotation = Vector3(pitch, yaw, 0)

func _process(delta: float) -> void:
	var d := Vector3.ZERO
	if Input.is_key_pressed(KEY_W): d -= cam.global_transform.basis.z
	if Input.is_key_pressed(KEY_S): d += cam.global_transform.basis.z
	if Input.is_key_pressed(KEY_A): d -= cam.global_transform.basis.x
	if Input.is_key_pressed(KEY_D): d += cam.global_transform.basis.x
	if Input.is_key_pressed(KEY_E): d += Vector3.UP
	if Input.is_key_pressed(KEY_Q): d += Vector3.DOWN
	cam.position += d * delta * (6.0 if Input.is_key_pressed(KEY_SHIFT) else 2.0)
