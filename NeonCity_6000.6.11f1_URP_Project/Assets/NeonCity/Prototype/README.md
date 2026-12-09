# NeonCity prototype textures

The procedural city already builds recognizable geometry for buildings, trees, street lamps, bus stops, traffic lights, street furniture and vehicles. This is a temporary visual layer only; gameplay, district generation, chunk generation and streaming do not depend on Kenney texture names.

## Import behavior

The branch contains `PrototypeSources/kenney-prototype-patterns.zip` inside the Unity project root. On first Editor open, the importer extracts the 13 pattern textures into `Assets/NeonCity/Resources/NeonCity/PrototypeTextures` and copies the CC0 license to this folder. No external ZIP selection or manual copy is required.

The 13 pattern families are stored as 64x64 neutral luminance masks. The material factory selects one of six palette colors (Dark, Green, Light, Orange, Purple, Red) and one pattern deterministically from the procedural material key. This avoids storing six duplicate color copies of each pattern while preserving all six visual variants.

Imported textures use repeat wrapping, mipmaps, bilinear filtering and mobile compression. MeshBuilder already writes tiled UVs using `WorldConfig.uvScale`, so patterns repeat across faces instead of stretching once over an entire building.

The import can be run again from **Neon City > Import Kenney Prototype Textures**. If the resources are absent, the existing procedural color materials remain a safe fallback.

## Replacement boundary

This is a temporary material layer only. Do not make gameplay, district generation, chunk streaming or asset identity depend on Kenney texture names. Replacing the prototype geometry/materials with production prefabs must not require changes to those systems.

## License

The included `License.txt` identifies **Prototype Textures 1.0 by Kenney** as **CC0 1.0**. The importer copies it into this folder as `License-Kenney.txt`. Attribution is optional under the supplied license.
