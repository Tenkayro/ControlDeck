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

async function run(command: string[], capture = false, cwd = root, env = process.env) {
  const process = Bun.spawn(command, { cwd, env, stdout: capture ? "pipe" : "inherit", stderr: "inherit", stdin: "inherit" });
  const result = process.stdout ? new Response(process.stdout).text() : Promise.resolve("");
  if (await process.exited !== 0) throw new Error(command.slice(0, 3).join(" ") + " failed");
  return (await result).trim();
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
  await run(["gh", "auth", "status"]);
  const origin = await run(["git", "remote", "get-url", "origin"], true);
  if (!/^(https:\/\/github\.com\/|git@github\.com:)Tenkayro\/ControlDeck(?:\.git)?$/i.test(origin)) {
    throw new Error("origin must point to " + repository);
  }
  if (await run(["git", "status", "--porcelain"], true) || await run(["git", "branch", "--show-current"], true) !== "main") {
    throw new Error("A release requires a clean main branch.");
  }
  const commit = await run(["git", "rev-parse", "HEAD"], true);
  const major = await remoteMajor();
  const signing = await androidSigning(major === 0);
  const version = (major + 1) + ".0.0";
  const tag = "v" + version;
  const output = join(dist, tag);
  await Promise.all([buildAndroid(version, output, signing), buildWindows(version, output)]);
  if (major > 0) {
    const previous = await mkdtemp(join(tmpdir(), "controldeck-previous-"));
    try {
      await run(["gh", "release", "download", "--repo", repository, "--pattern", "ControlDeck.apk", "--dir", previous]);
      await assertUpdateSigner(join(previous, "ControlDeck.apk"), join(output, "ControlDeck.apk"));
    } finally {
      await rm(previous, { recursive: true, force: true });
    }
  }
  if (await run(["git", "rev-parse", "HEAD"], true) !== commit || await run(["git", "status", "--porcelain"], true)) {
    throw new Error("The checkout changed during the release build.");
  }
  await run(["git", "push", "origin", commit + ":refs/heads/main"]);
  // Upload both assets before making the release visible to update clients.
  await run(["gh", "release", "create", tag, join(output, "ControlDeck-Setup.exe"), join(output, "ControlDeck.apk"),
    "--repo", repository, "--target", commit, "--title", "ControlDeck " + version, "--generate-notes", "--draft"]);
  await run(["gh", "release", "edit", tag, "--repo", repository, "--draft=false", "--latest"]);
}

async function startVersion() {
  // Avoid downgrading an existing debug install when starting from a tagged checkout.
  const tag = await run(["git", "describe", "--tags", "--abbrev=0", "--match", "v*.0.0"], true).catch(() => "");
  return versionPattern.test(tag) ? tag.slice(1) : "1.0.0";
}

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
