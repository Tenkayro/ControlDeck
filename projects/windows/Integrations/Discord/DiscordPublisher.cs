using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace ControlDeck.Integrations.Discord;

// A local process can claim a Discord pipe name. Check the owning executable before sending a bearer token.
internal static class DiscordPublisher
{
    internal static bool Trusted(uint pid)
    {
        using var process = Process.GetProcessById((int)pid);
        if (process.MainModule?.FileName is not { } path) return false;
        using var file = File.OpenRead(path);
        var info = new FileInfoData { Size = (uint)Marshal.SizeOf<FileInfoData>(), Path = path, Handle = file.SafeFileHandle.DangerousGetHandle() };
        var pointer = Marshal.AllocHGlobal(Marshal.SizeOf<FileInfoData>());
        Marshal.StructureToPtr(info, pointer, false);
        try
        {
            var policy = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
            var data = new TrustData
            {
                Size = (uint)Marshal.SizeOf<TrustData>(), UiChoice = 2, UnionChoice = 1,
                File = pointer, Action = 1, Flags = 0x1000 // WTD_CACHE_ONLY_URL_RETRIEVAL
            };
            try
            {
                if (WinVerifyTrust(-1, ref policy, ref data) != 0) return false;
                // Read the signer that Windows actually verified, including on multi-signed binaries.
                var provider = WTHelperProvDataFromStateData(data.State);
                if (provider == 0) return false;
                var signer = WTHelperGetProvSignerFromChain(provider, 0, false, 0);
                if (signer == 0) return false;
                var cert = WTHelperGetProvCertFromChain(signer, 0);
                if (cert == 0) return false;
                var context = Marshal.PtrToStructure<ProviderCertificateHeader>(cert).Context;
                using var publisher = new X509Certificate2(context);
                return publisher.GetNameInfo(X509NameType.SimpleName, false) == "Discord Inc." && !process.HasExited;
            }
            finally
            {
                data.Action = 2; // WTD_STATEACTION_CLOSE
                WinVerifyTrust(-1, ref policy, ref data);
            }
        }
        finally
        {
            Marshal.DestroyStructure<FileInfoData>(pointer);
            Marshal.FreeHGlobal(pointer);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileInfoData
    {
        public uint Size;
        public string Path;
        public nint Handle, Subject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public nint Policy, Sip;
        public uint UiChoice, Revocation, UnionChoice;
        public nint File;
        public uint Action;
        public nint State, Url;
        public uint Flags, UiContext;
        public nint Signature;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProviderCertificateHeader
    {
        public uint Size;
        public nint Context;
    }

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern nint WTHelperProvDataFromStateData(nint state);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern nint WTHelperGetProvSignerFromChain(nint provider, uint index, bool counter, uint counterIndex);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern nint WTHelperGetProvCertFromChain(nint signer, uint index);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(nint window, ref Guid action, ref TrustData data);
}
