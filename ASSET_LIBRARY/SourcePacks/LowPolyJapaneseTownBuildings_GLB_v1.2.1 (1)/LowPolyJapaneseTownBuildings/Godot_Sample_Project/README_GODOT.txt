Godot 4 sample project (Kobo Assets) - Japanese Town Buildings
================================================================
1. Open Godot 4.3 or newer -> Import -> select this folder's project.godot.
2. Press Play (F5). You start on the sidewalk of the sample street.
3. Controls: WASD / arrow keys = move, Shift = run, mouse = look,
   E or left-click while looking at the garbage station = open / close the lid,
   N = day / night (windows and signs light up), F = flashlight, Esc = free the mouse (click to capture again).

- main.tscn is the sample town: a street with buildings on both sides, a back row of tall apartments and a 24F tower,
  and two blocks built from the stackable modules. Every node under "Town" is an instance of a model in models/
  (the same GLB files as the pack).
- The road, sidewalks, lane marks and street lights are simple presentation shapes made in the scene, NOT part of this pack.
- scripts/town_kit.gd builds exact triangle-mesh collision for every building at start-up and puts an OmniLight3D
  ("GlowLight") on every Light_NN marker. scripts/kobo_moving.gd + moving_parts.json open the garbage-station lid.
- scripts/daynight.gd: N toggles night; every material named *_WindowGlow gets emission (lit windows).
- Renderer: Compatibility (works on most PCs). Switch to Forward+ in Project Settings for nicer lighting.
