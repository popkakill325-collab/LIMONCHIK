import json
import os
import pathlib
import xml.etree.ElementTree as ET

root = pathlib.Path(".")
report_dir = root / "CI_REPORTS"
screenshots = sorted((report_dir / "screenshots").glob("*.png"))
suites = []
for folder in (root / "artifacts-editmode", root / "artifacts-playmode"):
    if not folder.exists():
        continue
    for path in folder.rglob("*.xml"):
        try:
            node = ET.parse(path).getroot()
        except (ET.ParseError, OSError):
            continue
        if node.tag not in ("test-run", "test-suite"):
            continue
        suites.append({
            "file": str(path),
            "total": int(node.attrib.get("total", node.attrib.get("testcasecount", "0"))),
            "passed": int(node.attrib.get("passed", "0")),
            "failed": int(node.attrib.get("failed", "0")),
            "skipped": int(node.attrib.get("skipped", "0")),
            "result": node.attrib.get("result", "Unknown")
        })
report = {
    "commit": os.getenv("COMMIT_SHA", ""),
    "run": os.getenv("RUN_URL", ""),
    "editmode": os.getenv("EDITMODE_OUTCOME", "unknown"),
    "playmode": os.getenv("PLAYMODE_OUTCOME", "unknown"),
    "androidApk": os.getenv("PLAYER_OUTCOME", "unknown"),
    "apkValidation": os.getenv("APK_VALIDATION_OUTCOME", "not_run"),
    "testSuites": suites,
    "screenshots": [str(p) for p in screenshots]
}
(report_dir / "summary.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
lines = [
    "# Neon City CI report", "",
    "- Commit: " + report["commit"],
    "- Run: " + report["run"],
    "- EditMode job: **" + report["editmode"] + "**",
    "- PlayMode job: **" + report["playmode"] + "**",
    "- Android ARM64 APK build: **" + report["androidApk"] + "**",
    "- APK artifact verification: **" + report["apkValidation"] + "**", "",
    "## NUnit results", ""
]
if suites:
    for suite in suites:
        lines.append("- " + suite["file"] + ": " + suite["result"] + " — " +
                     str(suite["passed"]) + "/" + str(suite["total"]) +
                     " passed, " + str(suite["failed"]) + " failed, " +
                     str(suite["skipped"]) + " skipped")
else:
    lines.append("- No NUnit XML reports were found.")
lines += ["", "## Gameplay screenshots", ""]
if screenshots:
    lines += ["- " + p.name + " (" + str(p.stat().st_size) + " bytes)" for p in screenshots]
else:
    lines.append("- No gameplay screenshots were captured.")
lines += ["", "Screenshots are captured from the real NeonCity PlayMode scene after runtime generation, vehicle input and traffic startup."]
(report_dir / "report.md").write_text("\n".join(lines) + "\n", encoding="utf-8")
with open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as f:
    f.write("\n".join(lines) + "\n")
failed = sum(s["failed"] for s in suites)
if not suites:
    raise SystemExit("No NUnit XML reports found.")
if failed:
    raise SystemExit(str(failed) + " NUnit tests failed.")
if len(screenshots) < 2:
    raise SystemExit("Expected at least 2 gameplay PNGs, found " + str(len(screenshots)))
