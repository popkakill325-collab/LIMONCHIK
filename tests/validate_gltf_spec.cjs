#!/usr/bin/env node
"use strict";

const fs = require("node:fs/promises");
const path = require("node:path");
const validator = require("gltf-validator");

async function main() {
  const outputDirectory = process.argv[2];
  if (!outputDirectory || process.argv.length !== 3) {
    throw new Error("Usage: node tests/validate_gltf_spec.cjs OUTPUT_DIRECTORY");
  }

  const entries = await fs.readdir(outputDirectory, { withFileTypes: true });
  const assets = entries
    .filter((entry) => entry.isFile() && entry.name.toLowerCase().endsWith(".glb"))
    .map((entry) => entry.name)
    .sort();

  if (assets.length === 0) {
    throw new Error("Khronos validation found no GLB files in " + outputDirectory);
  }

  let totalErrors = 0;
  let totalWarnings = 0;

  for (const filename of assets) {
    const fullPath = path.join(outputDirectory, filename);
    const bytes = await fs.readFile(fullPath);
    let report;

    try {
      report = await validator.validateBytes(new Uint8Array(bytes), {
        uri: filename,
        format: "glb",
        writeTimestamp: false,
        maxIssues: 0,
      });
    } catch (error) {
      throw new Error("Khronos validator could not process " + filename + ": " + error);
    }

    if (!report || !report.issues ||
        !Number.isInteger(report.issues.numErrors) ||
        !Number.isInteger(report.issues.numWarnings) ||
        !Array.isArray(report.issues.messages)) {
      throw new Error("Khronos validator returned an unexpected report for " + filename);
    }

    const { numErrors, numWarnings, numInfos, numHints, messages } = report.issues;
    totalErrors += numErrors;
    totalWarnings += numWarnings;

    console.log(
      "KHRONOS " + filename + ": " +
      numErrors + " errors, " + numWarnings + " warnings, " +
      numInfos + " infos, " + numHints + " hints"
    );

    const informationalCodes = new Map();
    for (const issue of messages) {
      if (issue.severity <= 1) {
        console.log(
          "  [" + issue.severity + "] " + issue.code +
          (issue.pointer ? " " + issue.pointer : "") + ": " + issue.message
        );
      } else {
        informationalCodes.set(
          issue.code,
          (informationalCodes.get(issue.code) || 0) + 1
        );
      }
    }
    for (const [code, count] of informationalCodes) {
      console.log("  [info/hint summary] " + code + ": " + count);
    }
  }

  console.log(
    "Khronos glTF validation: " + assets.length + " GLBs, " +
    totalErrors + " errors, " + totalWarnings + " warnings."
  );

  if (totalErrors > 0) {
    throw new Error("Khronos glTF Validator reported specification errors.");
  }
}

main().catch((error) => {
  console.error(error && error.stack ? error.stack : error);
  process.exitCode = 1;
});
