# CI Reports

This folder is populated by the Unity GitHub Actions workflow.

- screenshots/: PNG captures taken from the real NeonCity PlayMode scene.
- report.md: human-readable build and test summary.
- summary.json: machine-readable results, commit SHA, run URL and screenshot list.

Generated reports are uploaded as the unity-runtime-generation-validation Actions artifact. They are intentionally not committed on every run, to avoid growing the Git history with binary screenshots.
