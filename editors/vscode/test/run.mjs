// Runs both kinds of test. VSCODE_PATH, the path of a Code.exe or code binary, avoids downloading VS Code.
import path from "node:path";
import fs from "node:fs";
import os from "node:os";
import { fileURLToPath } from "node:url";
import { spawnSync } from "node:child_process";
import { downloadAndUnzipVSCode, runTests } from "@vscode/test-electron";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const vscode = process.env.VSCODE_PATH ?? await downloadAndUnzipVSCode();

const grammar = fs.globSync("**/extensions/csharp/syntaxes/csharp.tmLanguage.json", { cwd: path.dirname(vscode) })[0];
const { status } = spawnSync(process.execPath, ["--test", path.join(root, "test/grammar.test.mjs")],
  { stdio: "inherit", env: { ...process.env, CSHARP_GRAMMAR: path.join(path.dirname(vscode), grammar) } });
if (status !== 0) process.exit(1);

// Settings and extensions of its own, so that it doesn't touch the user's VS Code.
const profile = fs.mkdtempSync(path.join(os.tmpdir(), "fibra-vscode-"));
const report = path.join(profile, "report.txt");
// The chat view is in this side bar. It takes the focus at the start, and in a window in the background it keeps what the tests type.
const settings = { "workbench.secondarySideBar.defaultVisibility": "hidden" };
fs.mkdirSync(path.join(profile, "data/User"), { recursive: true });
fs.writeFileSync(path.join(profile, "data/User/settings.json"), JSON.stringify(settings));

let code = 0;
try {
  await runTests({
    vscodeExecutablePath: vscode,
    extensionDevelopmentPath: root,
    extensionTestsPath: path.join(root, "test/editor.test.cjs"),
    extensionTestsEnv: { FIBRA_TEST_REPORT: report },
    launchArgs: [path.resolve(root, "../../samples"), "--disable-extensions", "--disable-workspace-trust", "--log=error",
      `--user-data-dir=${path.join(profile, "data")}`, `--extensions-dir=${path.join(profile, "extensions")}`],
  });
} catch (error) {
  console.error(String(error));
  code = 1;
} finally {
  console.log(fs.existsSync(report) ? fs.readFileSync(report, "utf8") : "The tests didn't start.");
  fs.rmSync(profile, { recursive: true, force: true, maxRetries: 10, retryDelay: 300 });
}
process.exit(code);
