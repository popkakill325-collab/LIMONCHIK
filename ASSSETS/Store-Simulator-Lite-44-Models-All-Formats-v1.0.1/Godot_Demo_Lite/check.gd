extends SceneTree
# Headless test: every demo scene loads, instantiates and contains the expected number of models.
func count(n: Node, kind: String) -> int:
	var c := 1 if n.is_class(kind) else 0
	for ch in n.get_children(): c += count(ch, kind)
	return c

func _init() -> void:
	var expected := {"lite_shop": 88}
	var ok := true
	for key in expected:
		var ps = load("res://scenes/%s.tscn" % key)
		if ps == null:
			print("FAIL load ", key); ok = false; continue
		var inst: Node = ps.instantiate()
		var meshes := count(inst, "MeshInstance3D")
		var roots := inst.get_child_count()
		print(key, ": ", roots, " placed models, ", meshes, " mesh nodes")
		if roots != expected[key] or meshes < expected[key]:
			print("FAIL count ", key, " expected ", expected[key]); ok = false
		inst.free()
	var main = load("res://main.tscn")
	if main == null: print("FAIL main.tscn"); ok = false
	print("GODOT_DEMO ", "PASS" if ok else "FAIL")
	quit(0 if ok else 1)
