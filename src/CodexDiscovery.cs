using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Minibar
{
    internal static class CodexDiscovery
    {
        internal const string PackageFamily = "OpenAI.Codex_2p2nqsd0c76g0";
        private const int BufferTooSmall = 122;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetPackagesByPackageFamily(string family, ref int count, IntPtr names, ref int length, IntPtr buffer);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetPackagePathByFullName(string package, ref int length, StringBuilder path);

        public static string Find(string configuredPath, string searchPath, IEnumerable<string> packageFolders, Func<string, bool> exists)
        {
            if (!string.IsNullOrWhiteSpace(configuredPath))
            {
                if (IsCodexExecutable(configuredPath) && exists(configuredPath)) return configuredPath;
                throw new InvalidOperationException("The selected codex.exe is unavailable. Right-click the tray icon and choose Locate Codex.");
            }

            foreach (string folder in packageFolders)
            {
                string candidate = Path.Combine(folder, "app", "resources", "codex.exe");
                if (exists(candidate)) return candidate;
            }
            foreach (string folder in SearchFolders(searchPath))
            {
                string candidate = Path.Combine(folder, "codex.exe");
                if (exists(candidate)) return candidate;
                foreach (string native in NpmCandidates(folder))
                    if (exists(native)) return native;
            }
            return null;
        }

        public static bool IsCodexExecutable(string path)
        {
            return IsLocalAbsolutePath(path) && string.Equals(Path.GetFileName(path), "codex.exe", StringComparison.OrdinalIgnoreCase);
        }

        internal static IEnumerable<string> SearchFolders(string searchPath)
        {
            return (searchPath ?? "").Split(';').Select(part => part.Trim().Trim('"')).Where(IsLocalAbsolutePath);
        }

        private static bool IsLocalAbsolutePath(string path)
        {
            return !string.IsNullOrEmpty(path) && path.Length >= 3 && char.IsLetter(path[0]) &&
                path[1] == ':' && (path[2] == '\\' || path[2] == '/') && path.IndexOfAny(Path.GetInvalidPathChars()) < 0;
        }

        private static IEnumerable<string> NpmCandidates(string folder)
        {
            string npm = Path.Combine(folder, "node_modules");
            string primary = Path.Combine(npm, "@openai", "codex");
            string[] architectures = string.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"), "ARM64",
                StringComparison.OrdinalIgnoreCase) ? new[] { "arm64", "x64" } : new[] { "x64", "arm64" };
            foreach (string architecture in architectures)
            {
                string package = "codex-win32-" + architecture;
                string target = architecture == "x64" ? "x86_64-pc-windows-msvc" : "aarch64-pc-windows-msvc";
                foreach (string root in new[] { Path.Combine(primary, "node_modules", "@openai", package),
                    Path.Combine(npm, "@openai", package), primary })
                {
                    yield return Path.Combine(root, "vendor", target, "bin", "codex.exe");
                    yield return Path.Combine(root, "vendor", target, "codex", "codex.exe");
                }
            }
        }

        public static IEnumerable<string> RegisteredPackageFolders()
        {
            int count = 0, length = 0;
            if (GetPackagesByPackageFamily(PackageFamily, ref count, IntPtr.Zero, ref length, IntPtr.Zero) != BufferTooSmall ||
                count < 1 || count > 64 || length < 1 || length > 65536) return new string[0];
            var packages = new List<string>();
            IntPtr names = Marshal.AllocHGlobal(count * IntPtr.Size);
            try
            {
                IntPtr buffer = Marshal.AllocHGlobal(length * sizeof(char));
                try
                {
                    if (GetPackagesByPackageFamily(PackageFamily, ref count, names, ref length, buffer) != 0)
                        return new string[0];
                    for (int i = 0; i < count; i++)
                        packages.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(names, i * IntPtr.Size)));
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
            finally { Marshal.FreeHGlobal(names); }
            return packages.Where(name => !string.IsNullOrEmpty(name))
                .OrderByDescending(PackageVersion).Select(PackagePath).Where(path => path != null).ToArray();
        }

        private static Version PackageVersion(string fullName)
        {
            string[] parts = fullName.Split('_');
            Version version;
            return parts.Length > 1 && Version.TryParse(parts[1], out version) ? version : new Version();
        }

        private static string PackagePath(string package)
        {
            int size = 0;
            if (GetPackagePathByFullName(package, ref size, null) != BufferTooSmall || size < 1 || size > 32768) return null;
            var path = new StringBuilder(size);
            return GetPackagePathByFullName(package, ref size, path) == 0 ? path.ToString() : null;
        }
    }
}
