extends Node
## Day / night switch for the sample scene (press N). Night: sky and fill lights go dark, the pack's
## glowing props (lamps, lanterns, screens) and their "GlowLight" helpers light the scene, bloom on.
@export var night_on_start := false
var night := false
var env: Environment
var saved := {}
var glow_lights: Array = []
var window_mats: Array = []   # "<palette>_WindowGlow": building window glass, lit only at night

func _ready() -> void:
	var we = get_parent().get_node_or_null("WorldEnvironment")
	if we: env = we.environment
	if env:
		saved["bg"] = env.background_color; saved["amb"] = env.ambient_light_energy; saved["bgmode"] = env.background_mode
		saved["fog"] = env.fog_light_color; saved["ambsrc"] = env.ambient_light_source; saved["ambcol"] = env.ambient_light_color
		saved["glow"] = env.glow_enabled
	_collect(get_parent())
	set_night(night_on_start)

func _collect(n: Node) -> void:
	for c in n.get_children():
		if c is MeshInstance3D:
			var mi := c as MeshInstance3D
			for i in (mi.mesh.get_surface_count() if mi.mesh else 0):
				var m = mi.get_active_material(i)
				if m is StandardMaterial3D and String(m.resource_name).contains("_WindowGlow") and not (m in window_mats):
					window_mats.append(m)
		if c is OmniLight3D and c.name.begins_with("GlowLight"):
			glow_lights.append(c); saved[c] = [c.light_energy, c.omni_range]
		elif c is Light3D and c.name != "Flashlight":
			saved[c] = c.light_energy
		if c.name != "Player": _collect(c)

func set_night(on: bool) -> void:
	night = on
	if env:
		env.background_color = Color(0.015, 0.02, 0.05) if on else saved["bg"]
		env.background_mode = Environment.BG_COLOR if on else saved["bgmode"]  # sky backgrounds go dark too
		env.ambient_light_energy = saved["amb"] * (0.15 if on else 1.0)
		env.fog_light_color = Color(0.02, 0.025, 0.05) if on else saved["fog"]  # fog/sky-lit ambient would keep a night scene bright
		env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR if on else saved["ambsrc"]
		env.ambient_light_color = Color(0.35, 0.4, 0.6) if on else saved["ambcol"]
		env.glow_enabled = true if on else saved["glow"]
		if on:
			env.glow_intensity = 0.8; env.glow_bloom = 0.1; env.glow_hdr_threshold = 0.9
	for k in saved.keys():
		if k is Light3D and not (k in glow_lights):
			k.light_energy = saved[k] * (0.06 if on else 1.0)
	for m in window_mats:
		m.emission_enabled = on
		m.emission = Color(1.0, 0.72, 0.4)
		m.emission_energy_multiplier = 1.2
	for g in glow_lights:
		g.light_energy = saved[g][0] * (1.6 if on else 1.0)
		g.omni_range = saved[g][1] * (1.4 if on else 1.0)

func _unhandled_input(e: InputEvent) -> void:
	if e is InputEventKey and e.pressed and not e.echo and e.keycode == KEY_N:
		set_night(not night)
