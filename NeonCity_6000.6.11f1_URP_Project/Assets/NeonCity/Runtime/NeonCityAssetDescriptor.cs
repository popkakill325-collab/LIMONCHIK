using UnityEngine;

namespace NeonCity
{
    /// <summary>
    /// Runtime identity and import metadata for a generated NeonCity asset prefab.
    /// The imported prefab geometry is already in Unity's meter-based coordinate frame.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NeonCityAssetDescriptor : MonoBehaviour
    {
        [SerializeField] int schemaVersion;
        [SerializeField] string assetName;
        [SerializeField] string assetType;
        [SerializeField] string sourceUnits;
        [SerializeField] string sourceFrontAxis;
        [SerializeField] string pivotType;
        [SerializeField] Vector2 lotSizeMeters;
        [SerializeField] Bounds importedBounds;
        [SerializeField] NeonCityAssetModule module;

        public int SchemaVersion => schemaVersion;
        public string AssetName => assetName;
        public string AssetType => assetType;
        public string SourceUnits => sourceUnits;
        public string SourceFrontAxis => sourceFrontAxis;
        public string PivotType => pivotType;
        public Vector2 LotSizeMeters => lotSizeMeters;
        public Bounds ImportedBounds => importedBounds;
        public NeonCityAssetModule Module => module;

        public void Initialize(NeonCityAssetManifest manifest, Vector2 lotSize, Bounds unityBounds)
        {
            if (manifest == null)
                throw new System.ArgumentNullException(nameof(manifest));

            schemaVersion = manifest.schemaVersion;
            assetName = manifest.assetName;
            assetType = manifest.assetType;
            sourceUnits = manifest.units;
            sourceFrontAxis = manifest.frontAxis;
            pivotType = manifest.pivot != null ? manifest.pivot.type : string.Empty;
            lotSizeMeters = lotSize;
            importedBounds = unityBounds;
            module = manifest.module;
        }
    }
}