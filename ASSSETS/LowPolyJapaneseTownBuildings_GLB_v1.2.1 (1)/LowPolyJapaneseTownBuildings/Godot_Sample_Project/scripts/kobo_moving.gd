extends Node
## Kobo Assets - moving parts for the Godot sample (QUALITY rule 28 / 39). One node per scene, no per-model setup.
## Reads res://moving_parts.json (same file as claude_pipeline/quality/motion/specs/<pack>.json) and finds every
## child node named "<model>_<part>" (the pack's moving parts: origin = pivot, child of the model).
##   kind "rotate": turns around "axis" (model space, glTF/Godot axes) from range[0] to range[1] degrees
##   kind "slide" : moves along "axis" from range[0] to range[1] metres
##   trigger "E"        : E key or left click toggles the part the camera looks at (within 2.2 m)
##   trigger "proximity": opens while the player is within "radius" (default 1.6 m) - automatic doors
##   trigger "loop"     : rotate = keeps spinning at "speed" deg/s; sway = range[0]..range[1] back and forth over "period" s
## "self": true moves the whole model mesh node (named <model>) instead of a child part (sliding fusuma / shoji).
## "bump": {...} (any rotate part, usually hanging / swinging things - lamps, wires, IV bags, swings, noren, curtains):
##   the player's body pushes it - it swings away like a pendulum and settles; idle sway / E motion keeps running underneath.
##   keys: "radius" 0.35 (m, body-to-part distance that counts as touching), "strength" 1.0, "max" 35 (deg),
##         "period" 1.6 (s, swing period), "damping" 1.2 (bigger = settles sooner), "hinge": true = swing only about the
##         part's "axis" (flags on a pole) instead of hanging freely. Player = group "player", node "Player", or the camera.
## Optional per part: "group" (parts with the same group on one model toggle together), "duration" (s, default 0.6),
## "speed", "period", "radius", "label" (on-screen hint, default "open / close").
## Run with "-- --demo" (or set demo = true): every E part opens and closes by itself (for preview videos).

@export var spec_path := "res://moving_parts.json"
@export var reach := 2.2
@export var demo := false

var parts: Array = []        # {node, rest:Transform3D, e:Dictionary, t:float, target:float, phase:float}
var hint: Label
var _demo_clock := 0.0

func _ready() -> void:
	if "--demo" in OS.get_cmdline_user_args() or OS.get_environment("KOBO_DEMO") == "1":
		demo = true
	var f := FileAccess.open(spec_path, FileAccess.READ)
	if f == null:
		push_warning("kobo_moving: no " + spec_path)
		return
	var spec: Dictionary = JSON.parse_string(f.get_as_text())
	var models: Dictionary = spec.get("models", {})
	var want := {}
	for aid in models:
		for e in models[aid]:
			# "self": true = the whole model node (named <model>) moves, e.g. a fusuma / shoji panel sliding in its track
			want[str(aid) if e.get("self", false) else str(aid) + "_" + str(e["part"])] = e
	_collect(get_tree().current_scene if get_tree().current_scene else get_parent(), want)
	var layer := CanvasLayer.new()
	add_child(layer)
	hint = Label.new()
	hint.add_theme_font_size_override("font_size", 22)
	hint.add_theme_color_override("font_outline_color", Color.BLACK)
	hint.add_theme_constant_override("outline_size", 6)
	hint.anchor_left = 0.5; hint.anchor_top = 0.62; hint.anchor_right = 0.5; hint.anchor_bottom = 0.62
	hint.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	hint.grow_horizontal = Control.GROW_DIRECTION_BOTH
	layer.add_child(hint)
	print("kobo_moving: %d moving parts" % parts.size())

func _collect(n: Node, want: Dictionary) -> void:
	for c in n.get_children():
		_collect(c, want)
	if n is Node3D and want.has(String(n.name)):
		var e: Dictionary = want[String(n.name)]
		var mr := _model_root(n)
		# per-instance direction: set metadata "kobo_dir" = -1 on a placed model to mirror its motion
		# (e.g. the 2 panels of a fusuma pair slide towards each other on 2 tracks)
		var sgn := float(mr.get_meta("kobo_dir", 1.0)) if mr else 1.0
		parts.append({"node": n, "rest": n.transform, "e": e, "t": 0.0, "target": 0.0,
			"phase": randf() * TAU, "model": mr, "sign": sgn, "sw": Vector3.ZERO, "sv": Vector3.ZERO})

func _model_root(n: Node) -> Node:
	# the instanced model (.glb scene root) owns every node inside it
	return n.owner if n.owner else n.get_parent()

func _axis(e: Dictionary) -> Vector3:
	var a: Array = e.get("axis", [0, 1, 0])
	return Vector3(a[0], a[1], a[2]).normalized()

func _apply(p: Dictionary, v: float) -> void:
	v *= float(p.get("sign", 1.0))
	var e: Dictionary = p["e"]
	var rest: Transform3D = p["rest"]
	var n: Node3D = p["node"]
	if e.get("kind", "rotate") == "slide":
		n.transform = Transform3D(rest.basis, rest.origin + _axis(e) * v)
	else:
		n.transform = Transform3D(Basis(_axis(e), deg_to_rad(v)) * rest.basis, rest.origin)

func _value(p: Dictionary) -> float:
	var r: Array = p["e"].get("range", [0, 90])
	return lerp(float(r[0]), float(r[1]), smoothstep(0.0, 1.0, p["t"]))

var _body_prev := Vector3.INF

func _body() -> Node3D:
	var g := get_tree().get_nodes_in_group("player")
	if g.size() > 0 and g[0] is Node3D:
		return g[0]
	var s := get_tree().current_scene
	if s and s.has_node("Player"):
		return s.get_node("Player")
	return get_viewport().get_camera_3d()

func _bump(p: Dictionary, dt: float, bpos: Vector3, bvel: Vector3) -> void:
	# 2-axis damped pendulum (angles about the part's parent X / Z, in radians), pushed by the body's horizontal motion
	var b: Dictionary = p["e"]["bump"]
	var n: Node3D = p["node"]
	var par: Node3D = n.get_parent() as Node3D
	var w := TAU / float(b.get("period", 1.6))
	var acc: Vector3 = -w * w * p["sw"] - float(b.get("damping", 1.2)) * p["sv"]
	if demo and fmod(_demo_clock + 1.0, 4.0) < dt:   # preview videos: a push every 4 s
		p["sv"] += (_axis(p["e"]) * 1.6 if b.get("hinge", false) else Vector3(1.6, 0, 0.8)) * float(b.get("strength", 1.0))
	var hv := Vector3(bvel.x, 0, bvel.z)
	if hv.length() > 0.15 and bpos != Vector3.INF:
		var c := _centre(n)
		var feet := bpos.y - 0.05
		var q := Vector3(bpos.x, clamp(c.y, feet, feet + 1.75), bpos.z)   # nearest point of a 1.75 m tall body
		if q.distance_to(c) < float(b.get("radius", 0.35)) + _half_size(n):
			if b.get("hinge", false):   # one-axis swing about the part's own "axis" (flags on a pole, doors of a hanging sign)
				var ax_w: Vector3 = ((par.global_transform.basis if par else Basis()) * _axis(p["e"])).normalized()
				var arm := c - n.global_position
				var tang := ax_w.cross(arm).normalized()
				acc += ((par.global_transform.basis.inverse() * ax_w) if par else ax_w) * sign(tang.dot(hv)) * hv.length() * 6.0 * float(b.get("strength", 1.0))
			else:
				var k := Vector3.DOWN.cross(hv.normalized())               # world axis that swings the bottom along the push
				var kl := (par.global_transform.basis.inverse() * k) if par else k
				acc += Vector3(kl.x, 0, kl.z) * hv.length() * 6.0 * float(b.get("strength", 1.0))
	p["sv"] += acc * dt
	p["sw"] += p["sv"] * dt
	var mx := deg_to_rad(float(b.get("max", 35.0)))
	if p["sw"].length() > mx:
		p["sw"] = p["sw"].normalized() * mx; p["sv"] *= 0.5
	if p["sw"].length() > 1e-5:
		n.transform = Transform3D(Basis(p["sw"].normalized(), p["sw"].length()) * n.transform.basis, n.transform.origin)

func _half_size(n: Node3D) -> float:
	if n is MeshInstance3D and n.mesh:
		var s: Vector3 = n.mesh.get_aabb().size
		return 0.5 * min(s.x, s.z) * 0.5 + 0.05
	return 0.1

func _process(dt: float) -> void:
	var cam := get_viewport().get_camera_3d()
	_demo_clock += dt
	var bd := _body()
	var bpos := bd.global_position if bd else Vector3.INF
	var bvel := Vector3.ZERO
	if bd and _body_prev != Vector3.INF and dt > 0.0:
		bvel = (bpos - _body_prev) / dt
	if bd is Camera3D:
		bpos.y -= 1.6   # camera = eyes; body starts at the feet
	_body_prev = bd.global_position if bd else Vector3.INF
	for p in parts:
		if p["e"].has("bump"):
			_process_part(p, dt, cam)
			_bump(p, dt, bpos, bvel)
		else:
			_process_part(p, dt, cam)
	if hint:
		var best = _aimed(cam)
		hint.text = "" if best == null or demo else "[E] " + str(best["e"].get("label", "open / close"))

func _process_part(p: Dictionary, dt: float, cam: Camera3D) -> void:
		var e: Dictionary = p["e"]
		var trig: String = e.get("trigger", "E")
		if trig == "bump":   # moves only when pushed
			p["node"].transform = p["rest"]
			return
		if trig == "loop":
			if e.get("kind", "rotate") == "rotate" and e.has("speed"):
				p["phase"] += deg_to_rad(float(e["speed"])) * dt
				var n: Node3D = p["node"]
				n.transform = Transform3D(Basis(_axis(e), p["phase"]) * p["rest"].basis, p["rest"].origin)
			else:
				p["phase"] += TAU * dt / float(e.get("period", 3.0))
				p["t"] = 0.5 + 0.5 * sin(p["phase"])
				_apply(p, lerp(float(e["range"][0]), float(e["range"][1]), p["t"]))
			return
		if trig == "proximity" and cam:
			p["target"] = 1.0 if cam.global_position.distance_to(p["node"].global_position) < float(e.get("radius", 1.6)) else 0.0
		elif demo:
			p["target"] = 1.0 if fmod(_demo_clock + float(e.get("demo_offset", 0.0)), 4.0) < 2.0 else 0.0
		var step: float = dt / float(e.get("duration", 0.6))
		p["t"] = move_toward(p["t"], p["target"], step)
		_apply(p, _value(p))

func _aimed(cam: Camera3D):
	if cam == null:
		return null
	var o := cam.global_position
	var fwd := -cam.global_transform.basis.z
	var best = null
	var best_s := 1e9
	for p in parts:
		if p["e"].get("trigger", "E") != "E":
			continue
		var n: Node3D = p["node"]
		var c := _centre(n)
		var d := c - o
		var dist := d.length()
		if dist > reach:
			continue
		var ang := fwd.angle_to(d)
		if ang > 0.6:
			continue
		var s := ang * 2.0 + dist * 0.3
		if s < best_s:
			best_s = s; best = p
	return best

func _centre(n: Node3D) -> Vector3:
	if n is MeshInstance3D and n.mesh:
		return n.global_transform * n.mesh.get_aabb().get_center()
	for c in n.get_children():
		if c is MeshInstance3D and c.mesh:
			return c.global_transform * c.mesh.get_aabb().get_center()
	return n.global_position

func _toggle(p: Dictionary) -> void:
	var nt := 0.0 if p["target"] > 0.5 else 1.0
	var g = p["e"].get("group", null)
	for q in parts:
		if q == p or (g != null and q["e"].get("group", null) == g and q["model"] == p["model"]):
			q["target"] = nt

func _unhandled_input(ev: InputEvent) -> void:
	var press := false
	if ev is InputEventKey and ev.pressed and not ev.echo and ev.keycode == KEY_E:
		press = true
	elif ev is InputEventMouseButton and ev.pressed and ev.button_index == MOUSE_BUTTON_LEFT and Input.mouse_mode == Input.MOUSE_MODE_CAPTURED:
		press = true
	if press:
		var best = _aimed(get_viewport().get_camera_3d())
		if best != null:
			_toggle(best)
