using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Minibar
{
    internal static class ClaudeDiscovery
    {
        public static string FindDesktopCli()
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return FindIn(new[] {
                Path.Combine(local, "Claude-Data", "claude_pzs8sxrjxfjjc", "claude-code"),
                Path.Combine(local, "Packages", "Claude_pzs8sxrjxfjjc", "LocalCache", "Roaming", "Claude", "claude-code"),
                Path.Combine(roaming, "Claude", "claude-code")
            });
        }

        internal static string FindIn(IEnumerable<string> roots)
        {
            return roots.SelectMany(Directories)
                .Select(path =>
                {
                    Version version;
                    return new { Path = path, Version = Version.TryParse(Path.GetFileName(path), out version) ? version : null };
                })
                .Where(candidate => candidate.Version != null)
                .OrderByDescending(candidate => candidate.Version)
                .SelectMany(candidate => new[] { candidate.Path }.Concat(Directories(candidate.Path)))
                .Select(folder => Path.Combine(folder, "claude.exe"))
                .FirstOrDefault(File.Exists);
        }

        private static string[] Directories(string folder)
        {
            try { return Directory.GetDirectories(folder); }
            catch (IOException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
        }
    }
}
