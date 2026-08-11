import { readFile, writeFile } from "node:fs/promises";
import { resolve } from "node:path";

const root = resolve(import.meta.dirname, "..");
const qrCodeLibrary = await readFile(
  resolve(root, "node_modules", "qrcode-generator", "dist", "qrcode.js"),
  "utf8",
);
const moduleNames = [
  "00-core.js",
  "10-subscriptions.js",
  "20-channels.js",
  "30-subscription-editor.js",
  "40-panel.js",
  "50-native-menu.js",
  "60-bootstrap.js",
];
const modules = await Promise.all(moduleNames.map((name) =>
  readFile(resolve(root, "src", "modules", name), "utf8")));
const output = `(() => {\n  "use strict";\n\n${qrCodeLibrary.trimEnd()}\n\n${modules.map((value) => value.trimEnd()).join("\n\n")}\n})();\n`;
const outputPath = resolve(root, "src", "index.js");

if (process.argv.includes("--check")) {
  const current = await readFile(outputPath, "utf8");
  if (current !== output) {
    throw new Error("src/index.js is stale; run npm run build");
  }
} else {
  await writeFile(outputPath, output, "utf8");
}
