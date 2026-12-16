import { randomBytes } from "node:crypto";
import { mkdir, mkdtemp, readFile, readdir, rename, rm, rmdir } from "node:fs/promises";
import { join, resolve } from "node:path";

const alias = "controldeck";
const names = ["CONTROLDECK_KEYSTORE", "CONTROLDECK_STORE_PASSWORD",
  "CONTROLDECK_KEY_ALIAS", "CONTROLDECK_KEY_PASSWORD"] as const;

async function checked(command: string[], env = process.env) {
  const child = Bun.spawn(command, { env, stdout: "pipe", stderr: "pipe" });
  const [output, error, exitCode] = await Promise.all([
    new Response(child.stdout).text(), new Response(child.stderr).text(), child.exited,
  ]);
  if (exitCode !== 0) throw new Error(error.trim() || command[0] + " failed");
  return output.trim();
}

function protect(password: string, decrypt = false) {
  const command = decrypt
    ? "[Text.Encoding]::UTF8.GetString([Security.Cryptography.ProtectedData]::Unprotect([Convert]::FromBase64String($env:CONTROLDECK_DPAPI_INPUT), $null, 'CurrentUser'))"
    : "[Convert]::ToBase64String([Security.Cryptography.ProtectedData]::Protect([Text.Encoding]::UTF8.GetBytes($env:CONTROLDECK_DPAPI_INPUT), $null, 'CurrentUser'))";
  const load = "[void][Reflection.Assembly]::Load('System.Security, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a'); ";
  return checked(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", "$ErrorActionPreference='Stop'; " + load + command],
    { ...process.env, CONTROLDECK_DPAPI_INPUT: password });
}

export async function androidSigning(firstRelease: boolean) {
  const configured = names.filter(name => process.env[name]);
  if (configured.length > 0) {
    if (configured.length !== names.length) throw new Error("Set all four CONTROLDECK signing variables together or unset them to use the local release key.");
    const keystore = resolve(process.env.CONTROLDECK_KEYSTORE!);
    if (!await Bun.file(keystore).exists()) throw new Error("Android release keystore was not found.");
    return { ...process.env, CONTROLDECK_KEYSTORE: keystore };
  }

  if (process.platform !== "win32" || !process.env.LOCALAPPDATA)
    throw new Error("The automatic release key requires Windows. Set the four CONTROLDECK signing variables to use an existing key.");

  const parent = join(process.env.LOCALAPPDATA, "ControlDeck", "release-keys");
  const directory = join(parent, "android");
  const keystore = join(directory, "release.p12");
  const passwordFile = join(directory, "password.dpapi");

  async function create() {
    await mkdir(parent, { recursive: true });
    const temporary = await mkdtemp(join(parent, "pending-"));
    try {
      const password = randomBytes(32).toString("hex");
      await checked(["keytool", "-genkeypair", "-storetype", "PKCS12", "-keystore", join(temporary, "release.p12"),
        "-storepass:env", "CONTROLDECK_STORE_PASSWORD", "-alias", alias, "-keyalg", "RSA", "-keysize", "3072",
        "-validity", "10000", "-dname", "CN=ControlDeck, O=Tenkayro"],
        { ...process.env, CONTROLDECK_STORE_PASSWORD: password });
      await Bun.write(join(temporary, "password.dpapi"), await protect(password));
      try {
        await rename(temporary, directory);
        console.log("Created the permanent Android release key in " + directory);
      } catch (error) {
        if (!await Bun.file(keystore).exists() || !await Bun.file(passwordFile).exists()) throw error;
      }
    } finally {
      // Remove only the two known files from our temporary directory.
      for (const name of ["release.p12", "password.dpapi"]) await rm(join(temporary, name), { force: true });
      try { await rmdir(temporary); } catch (error) {
        if ((error as NodeJS.ErrnoException).code !== "ENOENT") throw error;
      }
    }
  }

  const entries = await readdir(directory).catch(error => {
    if (error.code === "ENOENT") return null;
    throw error;
  });
  if (entries === null) {
    if (!firstRelease) throw new Error("Restore the Android key used for the previous release or supply the four signing variables. A new key cannot update existing installs.");
    await create();
  }
  if (!await Bun.file(keystore).exists() || !await Bun.file(passwordFile).exists())
    throw new Error("The local Android release key is incomplete. Restore its backup before releasing.");
  const password = await protect((await readFile(passwordFile, "utf8")).trim(), true);
  if (!password) throw new Error("The local Android release key password could not be unlocked.");
  return {
    ...process.env,
    CONTROLDECK_KEYSTORE: keystore,
    CONTROLDECK_STORE_PASSWORD: password,
    CONTROLDECK_KEY_ALIAS: alias,
    CONTROLDECK_KEY_PASSWORD: password,
  };
}

export async function assertUpdateSigner(previous: string, next: string) {
  const sdk = process.env.ANDROID_HOME ?? process.env.ANDROID_SDK_ROOT ??
    join(process.env.LOCALAPPDATA ?? "", "Android", "Sdk");
  const buildTools = join(sdk, "build-tools");
  const versions = (await readdir(buildTools)).sort((left, right) =>
    right.localeCompare(left, undefined, { numeric: true }));
  const apksigner = versions.map(version => join(buildTools, version, "lib", "apksigner.jar"));
  const checks = await Promise.all(apksigner.map(path => Bun.file(path).exists()));
  const jar = apksigner[checks.indexOf(true)];
  if (!jar) throw new Error("Android SDK Build Tools with apksigner are required to verify update compatibility.");

  async function fingerprints(apk: string) {
    const output = await checked(["java", "-jar", jar, "verify", "--print-certs", apk]);
    const certificates = Array.from(output.matchAll(/^(.+) certificate SHA-256 digest: ([a-f0-9]{64})\s*$/gmi))
      .filter(([, label]) => !/^Source Stamp Signer:?$/i.test(label));
    // Build Tools 37 prefixes signer labels with the signature scheme and adds a colon.
    const signerLabel = /^(?:V\d+(?:\.\d+)? )?Signer(?: #\d+:?|:)$/i;
    if (certificates.length === 0 || certificates.some(([, label]) => !signerLabel.test(label))) {
      throw new Error("Could not read the APK signing certificate: " + apk);
    }
    return certificates.map(([, , digest]) => digest.toLowerCase()).sort().join(",");
  }
  const [before, after] = await Promise.all([fingerprints(previous), fingerprints(next)]);
  if (before !== after)
    throw new Error("The new APK uses a different signing key than the previous release. Restore the original key before publishing.");
}
