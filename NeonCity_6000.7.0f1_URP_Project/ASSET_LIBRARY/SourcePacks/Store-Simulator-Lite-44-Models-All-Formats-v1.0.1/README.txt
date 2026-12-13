Store Simulator Kit Lite  v1.0.0
============================================================

The free starter of Store Simulator Kit: walls, floors, gondolas, fridges, checkout, boxes, pallet and basic products.

CONTENTS  (44 models, Godot 4 demo project)
------------------------------------------------------------
  Structure                3  Wall_2m, Floor_2m_Tile, Floor_2m_Concrete
  Shelving                 4  Shelf_Gondola_1m_3Tier, Shelf_Gondola_1m_4Tier, Rack_Warehouse_1m_2Level, Rack_Warehouse_1m_3Level
  Refrigeration            3  Fridge_Upright_1Door, Fridge_Upright_2Door, Fridge_Upright_3Door
  Checkout                 3  Checkout_Counter_2m, Cash_Register, Scanner_Handheld
  Retail                   3  Basket_Hand, Basket_Hand_Stack, Cart_Shopping
  Warehouse                8  Box_Cardboard_Closed_S, Box_Cardboard_Open_S, Box_Cardboard_Closed_M, Box_Cardboard_Open_M ...
  Products                19  Prop_Can_Food_Red, Prop_Can_Food_Green, Prop_Can_Food_Yellow, Prop_Can_Food_Blue ...
  Signage                  1  Sign_Price_Tag

RULES EVERY MODEL FOLLOWS (measured by validate.py, see validation.json)
------------------------------------------------------------
  Scale: 1 Blender unit = 1 metre. Every model is its real size.
  Pivot: origin at the centre of the footprint, lowest point on z = 0 (hinged and sliding parts have their origin on the hinge or axis).
  Grid: wall module 2.000 x 2.500 m, floor and ceiling 2 x 2 m, gondolas and racks 1 m wide, fridges 1 / 2 / 3 m wide.
  Fixed shelf heights, identical on every shelving model: 0.30 / 0.65 / 1.00 / 1.35 / 1.70 m (top of the shelf plate).
  Every product is at most 0.32 m tall and at least 4 units fit upright into one of the cartons S / M / L (checked per product).
  Pallet 1.2 x 0.8 m takes a 2 x 2 layer of L cartons (0.6 x 0.4 m). Counter work surface 0.92 m.
  One shared colour atlas, no photographic textures. Triangulated, no hidden faces, no duplicate vertices, no flipped normals, watertight.
  Names: SSK_<Group>_<Name>_<Variant>, parts named <Model>_<Part>, all English.

MOVING PARTS (separate objects, origin on the hinge or slide axis)
------------------------------------------------------------
  SSK_Fridge_Upright_1Door_Door_1                hinge  axis Z  - glass door, swings on the outer edge
  SSK_Fridge_Upright_2Door_Door_1                hinge  axis Z  - glass door, swings on the outer edge
  SSK_Fridge_Upright_2Door_Door_2                hinge  axis Z  - glass door, swings on the outer edge
  SSK_Fridge_Upright_3Door_Door_1                hinge  axis Z  - glass door, swings on the outer edge
  SSK_Fridge_Upright_3Door_Door_2                hinge  axis Z  - glass door, swings on the outer edge
  SSK_Fridge_Upright_3Door_Door_3                hinge  axis Z  - glass door, swings on the outer edge
  SSK_Checkout_Counter_2m_Belt                   slide  axis X  - belt strand; slide or scroll the UVs along X
  SSK_Cash_Register_Drawer                       slide  axis Y  - cash drawer, slides out along -Y
  SSK_Cart_Shopping_Seat_Flap                    hinge  axis X  - child seat gate, swings forward
  SSK_Box_Cardboard_Open_S_Flap_Front            hinge  axis X  - major flap
  SSK_Box_Cardboard_Open_S_Flap_Left             hinge  axis Y  - minor flap
  SSK_Box_Cardboard_Open_S_Flap_Back             hinge  axis X  - major flap
  SSK_Box_Cardboard_Open_S_Flap_Right            hinge  axis Y  - minor flap
  SSK_Box_Cardboard_Open_M_Flap_Front            hinge  axis X  - major flap
  SSK_Box_Cardboard_Open_M_Flap_Left             hinge  axis Y  - minor flap
  SSK_Box_Cardboard_Open_M_Flap_Back             hinge  axis X  - major flap
  SSK_Box_Cardboard_Open_M_Flap_Right            hinge  axis Y  - minor flap
  SSK_Box_Cardboard_Open_L_Flap_Front            hinge  axis X  - major flap
  SSK_Box_Cardboard_Open_L_Flap_Left             hinge  axis Y  - minor flap
  SSK_Box_Cardboard_Open_L_Flap_Back             hinge  axis X  - major flap
  SSK_Box_Cardboard_Open_L_Flap_Right            hinge  axis Y  - minor flap

TEXTURE
------------------------------------------------------------
  All models share ONE 128 x 64 px colour atlas (SSK_Atlas.png, 128 flat swatches). Every face is mapped to the centre of one swatch, so recolouring a product is repainting a swatch, and colour variants are the same mesh pointed at another swatch. Glass uses the same atlas with transparency (SSK_Glass); screens, lights and aisle numbers use SSK_Screen (own emissive material).

VALIDATION
------------------------------------------------------------
  1739 checks on 88 exported files (GLB and FBX re-imported in Blender 4.5.10 LTS):
  0 failures. Triangles of one copy of every model: 45954.
  Details per model and per rule: validation.json

ENGINES
------------------------------------------------------------
  Tested: the Godot demo project was imported and its scenes loaded with Godot 4.6.3 (headless import, scene load and node count check, plus frames rendered in the engine). GLB and FBX were re-imported in Blender 4.5.10. NOT tested: Unity, Unreal Engine or other engines - the files are standard GLB / FBX, but please try the free Lite version in your own engine before buying. No Unity scene is included.

LICENCE
------------------------------------------------------------
  See LICENSE.txt. Use in any project, commercial included; no resale or redistribution of the assets.
