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
        public NeonCityAssetCollider collider;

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

            if (parts == null || parts.Length == 0)
                return Fail("At least one renderable part is required.", out error);

            var partNames = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == null || string.IsNullOrWhiteSpace(parts[i].nodeName))
                    return Fail("Every part must contain a nodeName.", out error);
                if (!partNames.Add(parts[i].nodeName))
                    return Fail("Duplicate part nodeName: " + parts[i].nodeName, out error);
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
                for (int i = 0; i < collider.parts.Length; i++)
                {
                    if (!partNames.Contains(collider.parts[i]))
                        return Fail("Mesh collider references an unknown part: " + collider.parts[i], out error);
                }
            }
            else
            {
                return Fail("Unsupported collider type: " + collider.type, out error);
            }

            return true;
        }

        static bool Fail(string message, out string error)
        {
            error = message;
            return false;
        }

        static bool IsVector3(float[] values)
        {
            return values != null && values.Length == 3 &&
                   IsFinite(values[0]) && IsFinite(values[1]) && IsFinite(values[2]);
        }

        static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }

    /// <summary>
    /// Coordinate conversion shared by asset importers and tests.
    /// Blender local space is Z-up; glTF/Unity asset space is Y-up.
    /// </summary>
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
