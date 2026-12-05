"""Stage one deterministic GLB/sidecar subset for a Unity importer test process."""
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

    glbs = sorted(ARTIFACT_DIR.glob("*.glb"), key=lambda path: path.name)
    if not glbs:
        raise SystemExit("No GLB assets found in " + str(ARTIFACT_DIR))

    UNITY_SOURCE_DIR.mkdir(parents=True, exist_ok=True)
    for pattern in ("*.glb", "*.neoncity.json"):
        for stale in UNITY_SOURCE_DIR.glob(pattern):
            stale.unlink()

    # These two assets recur together in the batches that killed the hosted
    # runner. Isolate them until Unity proves whether either one is the trigger.
    isolated_batches = {
        "JP_Bench_01": 0,
        "JP_StreetSegment_10x20": 1,
    }
    selected = [
        glb for glb in glbs
        if isolated_batches.get(glb.stem) == batch
    ]
    remaining = [glb for glb in glbs if glb.stem not in isolated_batches]
    selected.extend(
        glb for index, glb in enumerate(remaining)
        if 2 + (index % (BATCH_COUNT - 2)) == batch
    )
    if not selected:
        raise SystemExit("Batch {} is empty".format(batch))

    for glb in selected:
        sidecar = glb.with_suffix(".neoncity.json")
        if not sidecar.is_file():
            raise SystemExit("Missing sidecar: " + str(sidecar))
        shutil.copy2(glb, UNITY_SOURCE_DIR / glb.name)
        shutil.copy2(sidecar, UNITY_SOURCE_DIR / sidecar.name)

    print(
        "Staged Unity batch {}: {} of {} GLBs".format(
            batch, len(selected), len(glbs)
        )
    )
    for glb in selected:
        print("  " + glb.name)


if __name__ == "__main__":
    main()
