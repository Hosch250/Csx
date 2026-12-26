// Makes the .vsix file, with the version and the license that the rest of the repo has.
import fs from "node:fs";
import { spawnSync } from "node:child_process";

const version = fs.readFileSync("../../src/Fibra.Sdk/Sdk/Fibra.Version.props", "utf8").match(/<FibraVersion>(.+)<\/FibraVersion>/)[1];
fs.copyFileSync("../../LICENSE", "LICENSE");
const { status } = spawnSync(process.execPath, ["node_modules/@vscode/vsce/vsce", "package", version, "--no-update-package-json", "--no-git-tag-version", "--no-dependencies"], { stdio: "inherit" });
process.exit(status ?? 1);
