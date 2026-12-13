using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonCity
{
    [Serializable]
    public sealed class NeonCityAssetManifest
    {
        public int schemaVersion;
        public string assetName;
        public string assetType;
        public string units;
        public float unityUnitsPerMeter;
        public string frontAxis;
        public NeonCityAssetPivot pivot;
        public NeonCityAssetBounds bounds;
        public float[] lotSizeMeters;
        public NeonCityAssetPart[] parts;
        public NeonCityAssetMaterial[] materials;
        public NeonCityAssetCollider collider;
        public NeonCityAssetModule module;

        public static bool TryParse(string json, out NeonCityAssetManifest manifest, out string error)
        {
            manifest = null;
            error = null;
            if (string.IsNullOrWhiteSpace(json))
            {
                error = "Manifest JSON is empty.";
                return false;
            }

            try
            {
                manifest = JsonUtility.FromJson<NeonCityAssetManifest>(json);
                // JsonUtility may materialize an empty nested object for an omitted field.
                // Normalize that representation so optional module metadata stays optional.
                if (manifest != null && manifest.module != null && !manifest.module.HasAnyData())
                    manifest.module = null;
            }
            catch (Exception exception)
            {
                error = "Manifest JSON could not be parsed: " + exception.Message;
                return false;
            }

            if (manifest == null)
            {
                error = "Manifest JSON produced a null object.";
                return false;
            }
            if (!manifest.TryValidate(out error))
            {
                manifest = null;
                return false;
            }
            return true;
        }

        public bool TryValidate(out string error)
        {
            error = null;
            if (schemaVersion != 1)
                return Fail("Unsupported manifest schemaVersion: " + schemaVersion, out error);
            if (string.IsNullOrWhiteSpace(assetName))
                return Fail("assetName is required.", out error);
            if (string.IsNullOrWhiteSpace(assetType))
                return Fail("assetType is required.", out error);
            if (!string.Equals(units, "meters", StringComparison.Ordinal))
                return Fail("Only meter-based assets are accepted.", out error);
            if (!IsFinite(unityUnitsPerMeter) || Mathf.Abs(unityUnitsPerMeter - 1f) > 0.0001f)
                return Fail("unityUnitsPerMeter must equal 1.", out error);
            if (string.IsNullOrWhiteSpace(frontAxis))
                return Fail("frontAxis is required.", out error);
            if (pivot == null || !IsVector3(pivot.localPosition))
                return Fail("pivot.localPosition must contain three finite numbers.", out error);
            if (bounds == null || !IsVector3(bounds.min) || !IsVector3(bounds.max) || !IsVector3(bounds.size))
                return Fail("bounds min/max/size must contain three finite numbers.", out error);

            for (int axis = 0; axis < 3; axis++)
            {
                float extent = bounds.max[axis] - bounds.min[axis];
                if (extent <= 0f || Mathf.Abs(extent - bounds.size[axis]) > 0.001f)
                    return Fail("bounds.size does not match min/max.", out error);
            }

            if (lotSizeMeters != null &&
                (lotSizeMeters.Length != 2 || !IsFinite(lotSizeMeters[0]) ||
                 !IsFinite(lotSizeMeters[1]) || lotSizeMeters[0] <= 0f || lotSizeMeters[1] <= 0f))
                return Fail("lotSizeMeters must contain two positive finite values.", out error);
            if (materials == null || materials.Length == 0)
                return Fail("At least one material definition is required.", out error);
            var materialNames = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < materials.Length; i++)
            {
                NeonCityAssetMaterial material = materials[i];
                if (material == null || string.IsNullOrWhiteSpace(material.name) || !materialNames.Add(material.name))
                    return Fail("Material definitions contain a missing or duplicate name.", out error);
                if (!IsVector3(material.baseColor) ||
                    !IsFinite(material.roughness) || material.roughness < 0f || material.roughness > 1f ||
                    !IsFinite(material.metallic) || material.metallic < 0f || material.metallic > 1f ||
                    !IsFinite(material.emission) || material.emission < 0f)
                    return Fail("Material definition contains invalid PBR values: " + material.name, out error);
            }

            if (parts == null || parts.Length == 0)
                return Fail("At least one renderable part is required.", out error);

            var partNames = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == null || string.IsNullOrWhiteSpace(parts[i].nodeName))
                    return Fail("Every part must contain a nodeName.", out error);
                if (!partNames.Add(parts[i].nodeName))
                    return Fail("Duplicate part nodeName: " + parts[i].nodeName, out error);
                if (parts[i].materials == null || parts[i].materials.Length == 0)
                    return Fail("Every renderable part must declare material slots: " + parts[i].nodeName, out error);
                for (int materialIndex = 0; materialIndex < parts[i].materials.Length; materialIndex++)
                {
                    if (!materialNames.Contains(parts[i].materials[materialIndex]))
                        return Fail("Part references an unknown material: " + parts[i].materials[materialIndex], out error);
                }
            }

            if (collider == null)
                return Fail("Collider contract is required.", out error);
            if (string.Equals(collider.type, "box", StringComparison.Ordinal))
            {
                if (!IsVector3(collider.center) || !IsVector3(collider.size))
                    return Fail("Box collider center/size must contain three finite values.", out error);
                if (collider.size[0] <= 0f || collider.size[1] <= 0f || collider.size[2] <= 0f)
                    return Fail("Box collider size must be positive.", out error);
            }
            else if (string.Equals(collider.type, "mesh", StringComparison.Ordinal))
            {
                if (collider.parts == null || collider.parts.Length == 0)
                    return Fail("Mesh collider requires at least one source part.", out error);
                var colliderParts = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < collider.parts.Length; i++)
                {
                    string partName = collider.parts[i];
                    if (string.IsNullOrWhiteSpace(partName) || !partNames.Contains(partName))
                        return Fail("Mesh collider references an unknown part: " + partName, out error);
                    if (!colliderParts.Add(partName))
                        return Fail("Mesh collider contains a duplicate part: " + partName, out error);
                }
            }
            else
            {
                return Fail("Unsupported collider type: " + collider.type, out error);
            }

            bool expectsModule = assetType.StartsWith("building.module.", StringComparison.Ordinal);
            if (expectsModule != (module != null))
                return Fail(expectsModule
                    ? "Module metadata is required for module assets."
                    : "Module metadata is only valid on module assets.", out error);

            if (module != null)
            {
                if (!module.TryValidate(out error))
                    return false;
                if (!string.Equals(assetType, "building.module." + module.role, StringComparison.Ordinal))
                    return Fail("assetType does not match module.role.", out error);
                if (lotSizeMeters == null ||
                    Mathf.Abs(lotSizeMeters[0] - module.footprintMeters[0]) > 0.001f ||
                    Mathf.Abs(lotSizeMeters[1] - module.footprintMeters[1]) > 0.001f)
                    return Fail("module.footprintMeters must match lotSizeMeters.", out error);
                if (!string.Equals(frontAxis, module.frontAxis, StringComparison.Ordinal))
                    return Fail("module.frontAxis must match asset frontAxis.", out error);
                if (pivot == null || !string.Equals(pivot.type, module.pivotType, StringComparison.Ordinal))
                    return Fail("module.pivotType must match pivot.type.", out error);

                if (string.Equals(module.family, "jp_shop_house_5x10", StringComparison.Ordinal) &&
                    !ValidateVerticalShopHouseSnapPoints(module, out error))
                    return false;
            }
            return true;
        }

        static bool ValidateVerticalShopHouseSnapPoints(NeonCityAssetModule module, out string error)
        {
            error = null;
            NeonCityAssetSnapPoint bottom = null;
            NeonCityAssetSnapPoint top = null;
            foreach (NeonCityAssetSnapPoint point in module.snapPoints)
            {
                if (string.Equals(point.name, "stack_bottom", StringComparison.Ordinal))
                    bottom = point;
                else if (string.Equals(point.name, "stack_top", StringComparison.Ordinal))
                    top = point;
            }

            if (bottom == null || top == null)
                return Fail("Shop-house modules require stack_bottom and stack_top snap points.", out error);
            if (!IsExpectedSnap(bottom.positionMeters, 0f) ||
                !IsExpectedSnap(top.positionMeters, module.moduleHeightMeters))
                return Fail("Shop-house snap points must align with the module's vertical bounds.", out error);
            if (!IsExpectedNormal(bottom.normal, -1f) || !IsExpectedNormal(top.normal, 1f))
                return Fail("Shop-house snap normals must face outward along the vertical axis.", out error);
            return true;
        }

        static bool IsExpectedSnap(float[] position, float height)
        {
            return Mathf.Abs(position[0]) <= 0.001f &&
                   Mathf.Abs(position[1]) <= 0.001f &&
                   Mathf.Abs(position[2] - height) <= 0.001f;
        }

        static bool IsExpectedNormal(float[] normal, float verticalDirection)
        {
            return Mathf.Abs(normal[0]) <= 0.001f &&
                   Mathf.Abs(normal[1]) <= 0.001f &&
                   Mathf.Abs(normal[2] - verticalDirection) <= 0.001f;
        }

        static bool Fail(string message, out string error)
        {
            error = message;
            return false;
        }

        internal static bool IsVector3(float[] values)
        {
            return values != null && values.Length == 3 &&
                   IsFinite(values[0]) && IsFinite(values[1]) && IsFinite(values[2]);
        }

        internal static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }

    [Serializable]
    public sealed class NeonCityAssetModule
    {
        public string family;
        public string role;
        public string variant;
        public float[] footprintMeters;
        public float gridMeters;
        public float moduleHeightMeters;
        public string frontAxis;
        public string pivotType;
        public NeonCityAssetSnapPoint[] snapPoints;
        public string[] compatibleWith;
        public string[] materialSet;

        public bool HasAnyData()
        {
            return !string.IsNullOrEmpty(family) || !string.IsNullOrEmpty(role) ||
                   !string.IsNullOrEmpty(variant) || footprintMeters != null ||
                   gridMeters != 0f || moduleHeightMeters != 0f ||
                   !string.IsNullOrEmpty(frontAxis) || !string.IsNullOrEmpty(pivotType) ||
                   snapPoints != null || compatibleWith != null || materialSet != null;
        }

        public bool TryValidate(out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(family) || string.IsNullOrWhiteSpace(role) ||
                string.IsNullOrWhiteSpace(variant))
                return Fail("module family, role and variant are required.", out error);
            if (footprintMeters == null || footprintMeters.Length != 2 ||
                !NeonCityAssetManifest.IsFinite(footprintMeters[0]) ||
                !NeonCityAssetManifest.IsFinite(footprintMeters[1]) ||
                footprintMeters[0] <= 0f || footprintMeters[1] <= 0f)
                return Fail("module.footprintMeters must contain two positive finite values.", out error);
            if (!NeonCityAssetManifest.IsFinite(gridMeters) || gridMeters <= 0f)
                return Fail("module.gridMeters must be positive and finite.", out error);
            if (!NeonCityAssetManifest.IsFinite(moduleHeightMeters) || moduleHeightMeters <= 0f)
                return Fail("module.moduleHeightMeters must be positive and finite.", out error);
            if (string.IsNullOrWhiteSpace(frontAxis) || string.IsNullOrWhiteSpace(pivotType))
                return Fail("module.frontAxis and module.pivotType are required.", out error);
            if (snapPoints == null || snapPoints.Length < 2)
                return Fail("module.snapPoints must contain bottom and top connection points.", out error);

            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < snapPoints.Length; i++)
            {
                NeonCityAssetSnapPoint point = snapPoints[i];
                if (point == null || string.IsNullOrWhiteSpace(point.name) || !names.Add(point.name))
                    return Fail("module.snapPoints contains an invalid or duplicate name.", out error);
                if (!NeonCityAssetManifest.IsVector3(point.positionMeters) ||
                    !NeonCityAssetManifest.IsVector3(point.normal))
                    return Fail("module snap point positionMeters and normal must be finite Vector3 values.", out error);
                float length = Mathf.Sqrt(point.normal[0] * point.normal[0] +
                                          point.normal[1] * point.normal[1] +
                                          point.normal[2] * point.normal[2]);
                if (Mathf.Abs(length - 1f) > 0.001f)
                    return Fail("module snap point normal must be normalized.", out error);
                if (point.accepts == null)
                    return Fail("module snap point accepts must be an array.", out error);
            }

            if (compatibleWith == null || materialSet == null)
                return Fail("module.compatibleWith and module.materialSet must be arrays.", out error);
            for (int i = 0; i < compatibleWith.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(compatibleWith[i]))
                    return Fail("module.compatibleWith cannot contain empty roles.", out error);
            }
            for (int i = 0; i < materialSet.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(materialSet[i]))
                    return Fail("module.materialSet cannot contain empty material names.", out error);
            }
            return true;
        }

        static bool Fail(string message, out string error)
        {
            error = message;
            return false;
        }
    }

    [Serializable]
    public sealed class NeonCityAssetSnapPoint
    {
        public string name;
        public float[] positionMeters;
        public float[] normal;
        public string[] accepts;
    }

    public static class NeonCityAssetCoordinates
    {
        public static Vector3 BlenderPositionToUnity(Vector3 value)
        {
            return new Vector3(value.x, value.z, -value.y);
        }

        public static Vector3 BlenderSizeToUnity(Vector3 value)
        {
            return new Vector3(value.x, value.z, value.y);
        }
    }

    [Serializable]
    public sealed class NeonCityAssetPivot
    {
        public string type;
        public float[] localPosition;
    }

    [Serializable]
    public sealed class NeonCityAssetBounds
    {
        public float[] min;
        public float[] max;
        public float[] size;
    }

    [Serializable]
    public sealed class NeonCityAssetPart
    {
        public string sourceName;
        public string nodeName;
        public string[] materials;
    }

    [Serializable]
    public sealed class NeonCityAssetMaterial
    {
        public string name;
        public float[] baseColor;
        public float roughness;
        public float metallic;
        public float emission;
    }

    [Serializable]
    public sealed class NeonCityAssetCollider
    {
        public string type;
        public float[] center;
        public float[] size;
        public string[] parts;
    }
}