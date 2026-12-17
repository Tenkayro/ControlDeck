import { createConnection } from "node:net";
import { join } from "node:path";

const app = "com.controldeck.mobile";
const sdk = Bun.env.ANDROID_HOME ?? Bun.env.ANDROID_SDK_ROOT;
const exe = process.platform === "win32" ? ".exe" : "";
const adb = sdk ? join(sdk, "platform-tools", "adb" + exe) : "adb";
const emulator = sdk ? join(sdk, "emulator", "emulator" + exe) : "emulator";

function listening(port: number): Promise<boolean> {
  return new Promise(resolve => {
    const socket = createConnection(port, "127.0.0.1");
    socket.once("connect", () => { socket.destroy(); resolve(true); });
    socket.once("error", () => resolve(false));
  });
}

async function command(args: string[], timeout = 15000) {
  const child = Bun.spawn(args, { stdout: "pipe", stderr: "pipe", timeout });
  const [out, err, code] = await Promise.all([
    new Response(child.stdout).text(), new Response(child.stderr).text(), child.exited,
  ]);
  if (code !== 0) throw new Error(err.trim() || out.trim() || args[0] + " failed");
  return out.trim();
}

async function devices() {
  const list = await command([adb, "devices"]);
  return list.split(/\r?\n/).slice(1).filter(Boolean).map(line => {
    const [serial, state] = line.split(/\s+/);
    return { serial, state };
  });
}

async function freePort() {
  for (let port = 5554; port < 5682; port += 2) {
    if (!await listening(port) && !await listening(port + 1)) return port;
  }
  throw new Error("No free Android emulator port.");
}

export async function startAndroid(apk: string) {
  // Leave shared/custom ADB servers and pre-existing devices running.
  const ownServer = !Bun.env.ADB_SERVER_SOCKET && !Bun.env.ANDROID_ADB_SERVER_PORT &&
    !Bun.env.ANDROID_ADB_SERVER_ADDRESS && !await listening(5037);
  let child: Bun.Subprocess | undefined;
  let serial = Bun.env.ANDROID_SERIAL;
  let stopped = false;
  const stop = () => { stopped = true; };
  const target = (...args: string[]) => [adb, "-s", serial!, ...args];
  process.on("SIGINT", stop);
  process.on("SIGTERM", stop);
  try {
    const connected = await devices();
    const online = connected.filter(d => d.state === "device");
    if (!serial && online.length > 1) throw new Error("Select a device with ANDROID_SERIAL.");
    serial ??= online[0]?.serial;
    if (!serial) {
      if (connected.some(d => d.state === "unauthorized")) throw new Error("Authorize USB debugging on your phone.");
      const avds = (await command([emulator, "-list-avds"])).split(/\r?\n/).filter(Boolean);
      const avd = Bun.env.CONTROLDECK_AVD ?? avds[0];
      if (!avd || !avds.includes(avd)) throw new Error("Connect an Android device or create an AVD in Android Studio.");
      const port = await freePort();
      serial = "emulator-" + port;
      console.log("Starting " + avd + " (Ctrl+C to stop) …");
      child = Bun.spawn([emulator, "-avd", avd, "-port", String(port), "-no-snapshot-save"],
        { stdout: "ignore", stderr: "inherit" });
      const deadline = Date.now() + 180000;
      while (!stopped) {
        if (child.exitCode !== null) throw new Error("Android emulator exited during startup.");
        if (Date.now() > deadline) throw new Error("Android emulator boot timed out.");
        const boot = await command(target("shell", "getprop", "sys.boot_completed")).catch(() => "");
        if (boot === "1") break;
        await Bun.sleep(1000);
      }
    }
    if (stopped) return;
    console.log("Installing ControlDeck on " + serial);
    console.log(await command(target("install", "-r", apk), 120000));
    if (stopped) return;
    const result = await command(target("shell", "am", "start", "-W", "-n", app + "/.MainActivity"), 45000);
    if (!result.includes("Status: ok")) throw new Error(result);
    if (!child) return;

    console.log("Close the emulator, return to its home screen or press Ctrl+C to finish.");
    let idle = 0;
    while (!stopped && child.exitCode === null) {
      await Bun.sleep(1500);
      if (stopped || child.exitCode !== null) break;
      const activities = await command(target("shell", "dumpsys", "activity", "activities")).catch(() => "");
      const resumed = activities.split("\n").find(line => /(?:ResumedActivity|topResumedActivity)[:=]/.test(line));
      const home = resumed && /launcher|\.home\b/i.test(resumed);
      idle = !activities.includes(app + "/") || home ? idle + 1 : 0;
      if (idle >= 4) break;
    }
  } finally {
    if (child && child.exitCode === null) {
      await command(target("emu", "kill"), 5000).catch(() => {});
      await Promise.race([child.exited, Bun.sleep(8000)]);
      if (child.exitCode === null) child.kill();
    }
    if (ownServer && await listening(5037)) {
      const remaining = await devices().catch(() => null);
      if (remaining?.every(d => d.state === "offline")) await command([adb, "kill-server"]);
    }
    process.off("SIGINT", stop);
    process.off("SIGTERM", stop);
  }
}
