import { copyFile, mkdir, mkdtemp, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { startAndroid } from "./start-android";
import { androidSigning, assertUpdateSigner } from "./android-signing";

const root = join(import.meta.dir, "..");
const android = join(root, "projects", "android");
const windows = join(root, "projects", "windows");
const dist = join(root, "dist");
const repository = "Tenkayro/ControlDeck";
const versionPattern = /^v?(0|[1-9]\d*)\.0\.0$/;

const releasing = process.argv[2] === "release";
let step = "Start";

function progress(label: string) {
  step = label;
  console.log("› " + label);
}

function details(output: string) {
  const lines = output.trim().split(/\r?\n/).map(line => line.trim()).filter(Boolean);
  const errors = lines.filter(line => /error[: ]|fatal:|^e: |^>|fehler|denied|rejected/i.test(line) && !line.startsWith("> Task"));
  return [...new Set(errors.length ? errors : lines.slice(-4))].slice(0, 5).join("\n");
}

async function run(command: string[], capture = false, cwd = root, env = process.env) {
  const quiet = capture || releasing;
  const child = Bun.spawn(command, { cwd, env, stdout: quiet ? "pipe" : "inherit",
    stderr: quiet ? "pipe" : "inherit", stdin: "inherit" });
  const [out, err, code] = await Promise.all([
    child.stdout ? new Response(child.stdout).text() : "",
    child.stderr ? new Response(child.stderr).text() : "",
    child.exited,
  ]);
  if (code !== 0) {
    const tool = command[0] === "cmd.exe" ? "Gradle" : command[0];
    throw new Error(details(out + "\n" + err) || tool + " beendet mit Code " + code);
  }
  return out.trim();
}

function gradle(args: string[], env = process.env) {
  args = ["--no-daemon", ...args];
  return run(process.platform === "win32" ? ["cmd.exe", "/d", "/c", "gradlew.bat", ...args] : ["sh", "./gradlew", ...args], false, android, env);
}

async function buildAndroid(version: string, output: string, env = process.env) {
  await gradle([":app:assembleRelease", "-PcontrolDeckVersion=" + version], env);
  await mkdir(output, { recursive: true });
  await copyFile(join(android, "app", "build", "outputs", "apk", "release", "app-release.apk"), join(output, "ControlDeck.apk"));
}

async function buildWindows(version: string, output: string) {
  const payload = await mkdtemp(join(tmpdir(), "controldeck-publish-"));
  try {
    await run(["dotnet", "publish", "--disable-build-servers", "-p:UseSharedCompilation=false", "-c", "Release", "-r", "win-x64", "--self-contained", "false",
      "-p:Version=" + version, "-p:DebugType=none", "-o", payload], false, windows);
    await mkdir(output, { recursive: true });
    const inno = Bun.env.CONTROLDECK_ISCC ?? join(Bun.env.ProgramFiles ?? "C:/Program Files", "Inno Setup 7", "ISCC.exe");
    await run([inno, "/Q", "/DAppVersion=" + version, "/DPayload=" + payload, "/O" + output, join(import.meta.dir, "ControlDeck.iss")]);
  } finally {
    await rm(payload, { recursive: true, force: true });
  }
}

async function remoteMajor() {
  const tags = await run(["git", "ls-remote", "--tags", "--refs", "https://github.com/" + repository + ".git"], true);
  return Math.max(0, ...tags.split("\n").map(line => Number(line.match(/refs\/tags\/v(\d+)\.\d+\.\d+$/)?.[1] ?? 0)));
}

async function release() {
  progress("Git und GitHub prüfen");
  const branch = await run(["git", "branch", "--show-current"]);
  if (branch !== "main") throw new Error("Aktuell auf " + (branch || "abgelöstem HEAD") + ". Bitte zuerst zu main wechseln.");
  const origin = await run(["git", "remote", "get-url", "origin"]);
  if (!/^(https:\/\/github\.com\/|git@github\.com:)Tenkayro\/ControlDeck(?:\.git)?$/i.test(origin))
    throw new Error("Das Git-Remote origin muss auf " + repository + " zeigen.");
  const conflicts = await run(["git", "diff", "--name-only", "--diff-filter=U"]);
  if (conflicts) throw new Error("Zuerst Git-Konflikte lösen:\n" + conflicts);
  await run(["gh", "auth", "status", "--hostname", "github.com"]).catch(error => {
    throw new Error(error.message + "\nGitHub CLI installieren und mit gh auth login anmelden.");
  });

  progress("Version und Android-Signatur vorbereiten");
  const major = await remoteMajor();
  const signing = await androidSigning(major === 0);
  const version = (major + 1) + ".0.0";
  const tag = "v" + version;
  const output = join(dist, tag);
  const status = () => run(["git", "status", "--porcelain"]);
  if (await status()) {
    progress("Projektänderungen für " + tag + " committen");
    const files = await run(["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard"]);
    const sensitive = files.split("\0").filter(file =>
      /(?:^|\/)(?:\.env(?:\..*)?|id_(?:rsa|ed25519)|credentials\.json)$|\.(?:pem|key|pfx|p12|jks|keystore|dpapi)$/i.test(file));
    if (sensitive.length) throw new Error("Mögliche Zugangsdaten vor dem Commit aus Git ausschließen:\n" + sensitive.join("\n"));
    await run(["git", "add", "-A"]);
    await run(["git", "commit", "-m", "Prepare ControlDeck " + tag]);
  }

  const commit = await run(["git", "rev-parse", "HEAD"]);
  progress(tag + " für Android und Windows bauen");
  const builds = await Promise.allSettled([buildAndroid(version, output, signing), buildWindows(version, output)]);
  const failures = builds.flatMap((build, i) => build.status === "rejected"
    ? [(i === 0 ? "Android" : "Windows") + " — " + build.reason.message] : []);
  if (failures.length) throw new Error(failures.join("\n"));
  if (major > 0) {
    progress("Signatur mit der letzten APK vergleichen");
    const previous = await mkdtemp(join(tmpdir(), "controldeck-previous-"));
    try {
      await run(["gh", "release", "download", "--repo", repository, "--pattern", "ControlDeck.apk", "--dir", previous]);
      await assertUpdateSigner(join(previous, "ControlDeck.apk"), join(output, "ControlDeck.apk"));
    } finally {
      await rm(previous, { recursive: true, force: true });
    }
  }
  progress("Stand prüfen und main pushen");
  if (await run(["git", "rev-parse", "HEAD"]) !== commit || await status() ||
      await run(["git", "branch", "--show-current"]) !== "main")
    throw new Error("Das Projekt wurde während des Builds geändert. Bitte bun run release erneut ausführen.");
  await run(["git", "push", "origin", commit + ":refs/heads/main"]);
  progress("GitHub-Entwurf erstellen und beide Dateien hochladen");
  await run(["gh", "release", "create", tag, join(output, "ControlDeck-Setup.exe"), join(output, "ControlDeck.apk"),
    "--repo", repository, "--target", commit, "--title", "ControlDeck " + version, "--generate-notes", "--draft"]);
  progress(tag + " veröffentlichen");
  await run(["gh", "release", "edit", tag, "--repo", repository, "--draft=false", "--latest"]);
  console.log("✓ https://github.com/" + repository + "/releases/tag/" + tag);
}

async function startVersion() {
  // Avoid downgrading an existing debug install when starting from a tagged checkout.
  const tag = await run(["git", "describe", "--tags", "--abbrev=0", "--match", "v*.0.0"], true).catch(() => "");
  return versionPattern.test(tag) ? tag.slice(1) : "1.0.0";
}

async function main() {
  const version = Bun.env.CONTROLDECK_BUILD_VERSION ??
    (process.argv[2]?.startsWith("start:") ? await startVersion() : "1.0.0");
  if (!versionPattern.test(version) || version.startsWith("v")) throw new Error("Expected build version X.0.0");
  switch (process.argv[2]) {
    case "start:android":
      await gradle([":app:assembleDebug", "-PcontrolDeckVersion=" + version]);
      await startAndroid(join(android, "app", "build", "outputs", "apk", "debug", "app-debug.apk"));
      break;
    case "start:windows":
      await run(["dotnet", "build", "--disable-build-servers", "-p:UseSharedCompilation=false",
        "-p:Version=" + version, "-o", "bin/start"], false, windows);
      await run([join(windows, "bin", "start", "ControlDeck.exe"), "--exit-on-close"], false, windows);
      break;
    case "build:android":
      await buildAndroid(version, dist);
      break;
    case "build:windows":
      await buildWindows(version, dist);
      break;
    case "build:all":
      await Promise.all([buildAndroid(version, dist), buildWindows(version, dist)]);
      break;
    case "release":
      await release();
      break;
    default:
      throw new Error("Unknown ControlDeck task");
  }
}

try {
  await main();
} catch (error) {
  const message = error instanceof Error ? error.message : String(error);
  const title = releasing ? "Release gestoppt — " + step : "Fehler bei " + process.argv[2];
  console.error("\n✗ " + title + "\n" + message);
  if (/non-fast-forward|fetch first/i.test(message))
    console.error("Auf GitHub liegen neuere Commits. Mit git pull --rebase integrieren und erneut starten.");
  process.exitCode = 1;
}
