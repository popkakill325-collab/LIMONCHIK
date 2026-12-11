# Mandatory agent instructions — LIMONCHIK

Before changing anything in the NeonCity Unity project, read these documents in full:

1. `NeonCity_6000.6.11f1_URP_Project/AGENTS.md`
2. `NeonCity_6000.6.11f1_URP_Project/Docs/SENIOR_ENGINEERING_REVIEW.md`
3. `NeonCity_6000.6.11f1_URP_Project/Docs/MOBILE_GENERATION_REPAIR_PLAN.md`

These are mandatory engineering requirements, not optional background reading.

## Required workflow
- Work only on a dedicated feature/fix branch. Never push directly to `main`.
- Follow the ordered priorities and acceptance gates in the Senior Engineering Review and repair plan.
- Inspect the current implementation before proposing a new system. Do not duplicate existing functionality.
- Do not claim performance improvements without before/after measurements.
- Do not claim Unity, CI, Addressables, Android Player, or device validation unless that exact check actually ran and passed.
- Preserve the editor-baked chunk pipeline and runtime Addressables streaming. Do not move world mesh generation to runtime.
- No asset creation/asset-pack work is in scope unless explicitly requested.
- Keep changes focused. No speculative ECS/DOTS rewrite or class splitting for appearance.
- Commit work in reviewable increments and keep the PR description/report current.

## Mandatory completion report
After every task, report point-by-point using section 7 of `Docs/SENIOR_ENGINEERING_REVIEW.md`: plan item, files, evidence, implementation, every validation status, before/after measurements, risks, remaining work, blockers, commit SHA and PR/CI links.

A task is not DONE merely because code was written. Use DONE / PARTIAL / BLOCKED / NOT STARTED / NOT APPLICABLE exactly as defined in the review document.
