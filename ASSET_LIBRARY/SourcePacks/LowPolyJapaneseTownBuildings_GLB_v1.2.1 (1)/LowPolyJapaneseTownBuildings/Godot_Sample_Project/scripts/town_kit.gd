extends Node
## Kobo Assets - Town Background Buildings sample helper.
## At start-up: gives every placed building / prop under "kit_path" a static triangle-mesh collision
## (shadow planes and glass are skipped), and puts a GlowLight on every Light_NN marker (lit at night by daynight.gd).
@export var kit_path: NodePath = ^"../Town"

func _ready() -> void:
	var kit := get_node_or_null(kit_path)
	if kit == null:
		return
	var n := 0
	for mi in kit.find_children("*", "MeshInstance3D", true, false):
		var m := mi as MeshInstance3D
		if String(m.name).ends_with("_shadow"):
			continue
		m.create_trimesh_collision()
		n += 1
	for mk in kit.find_children("Light_*", "Node3D", true, false):
		var l := OmniLight3D.new()
		l.name = "GlowLight_" + String(mk.name)
		l.light_color = Color(1.0, 0.86, 0.66)
		l.light_energy = 0.6
		l.omni_range = 6.0
		mk.add_child(l)
	print("town_kit: collision on %d meshes" % n)
