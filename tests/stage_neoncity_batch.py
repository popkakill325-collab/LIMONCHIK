"""Stage one deterministic FBX/sidecar subset for a Unity importer test process."""
import argparse
import shutil
from pathlib import Path

ARTIFACT_DIR = Path("neoncity-artifact")
UNITY_SOURCE_DIR = Path(
    "NeonCity_6000.6.11f1_URP_Project/Assets/NeonCity/Source/JapanStreet"
)
BATCH_COUNT = 8


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--batch", type=int, choices=range(BATCH_COUNT), required=True)
    batch = parser.parse_args().batch

    fbxs = sorted(ARTIFACT_DIR.glob("*.fbx"), key=lambda path: path.name)
    if not fbxs:
        raise SystemExit("No FBX assets found in " + str(ARTIFACT_DIR))

    UNITY_SOURCE_DIR.mkdir(parents=True, exist_ok=True)
    for pattern in ("*.fbx", "*.neoncity.json"):
        for stale in UNITY_SOURCE_DIR.glob(pattern):
            stale.unlink()

    # These two assets recur together in the batches that killed the hosted
    # runner. Isolate them until Unity proves whether either one is the trigger.
    isolated_batches = {
        "JP_Bench_01": 0,
        "JP_StreetSegment_10x20": 1,
    }
    selected = [
        fbx for fbx in fbxs
        if isolated_batches.get(fbx.stem) == batch
    ]
    remaining = [fbx for fbx in fbxs if fbx.stem not in isolated_batches]
    selected.extend(
        fbx for index, fbx in enumerate(remaining)
        if 2 + (index % (BATCH_COUNT - 2)) == batch
    )
    if not selected:
        raise SystemExit("Batch {} is empty".format(batch))

    for fbx in selected:
        sidecar = fbx.with_suffix(".neoncity.json")
        if not sidecar.is_file():
            raise SystemExit("Missing sidecar: " + str(sidecar))
        shutil.copy2(fbx, UNITY_SOURCE_DIR / fbx.name)
        shutil.copy2(sidecar, UNITY_SOURCE_DIR / sidecar.name)

    print(
        "Staged Unity batch {}: {} of {} FBXs".format(
            batch, len(selected), len(fbxs)
        )
    )
    for fbx in selected:
        print("  " + fbx.name)


if __name__ == "__main__":
    main()
