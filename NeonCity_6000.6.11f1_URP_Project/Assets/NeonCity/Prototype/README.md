# NeonCity prototype textures

The procedural city already builds recognizable geometry for buildings, trees, street lamps, bus stops, traffic lights, street furniture and vehicles. This folder documents the temporary visual layer; gameplay and chunk generation do not depend on these textures.

## Install the Kenney set

1. Open the Unity project.
2. Select **Neon City > Import Kenney Prototype Textures...**.
3. Choose the original `kenney_prototypeTextures.zip` archive.
4. The importer extracts all 78 PNGs (6 color sets x 13 patterns) to `Assets/NeonCity/Resources/NeonCity/PrototypeTextures`, configures repeat wrapping, mipmaps and 256px compressed imports, and preserves Kenney's license.
5. Let Unity finish importing, then run the normal city bake/build workflow.

The runtime material factory chooses a stable color/pattern variant from each procedural material key. MeshBuilder already writes tiled UVs using WorldConfig.uvScale, so the textures repeat across faces instead of stretching once over an entire building.

If the texture resources are absent, materials retain the existing procedural color palette. This keeps the project runnable before the archive is imported.

## Replacement boundary

This is a temporary material layer only. Do not make gameplay, district generation, chunk streaming or asset identity depend on Kenney texture names. Replacing the prototype geometry/materials with production prefabs must not require changes to those systems.

## License

The source archive's `License.txt` identifies **Prototype Textures 1.0 by Kenney** as **CC0 1.0**. The importer copies that license into this folder as `License-Kenney.txt`. Attribution is optional under the supplied license.
