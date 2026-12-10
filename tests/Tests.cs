using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Minibar
{
    internal static class Tests
    {
        private static object Parse(string text) { return Data.Json().DeserializeObject(text); }
        private static void Assert(bool condition, string name)
        {
            if (!condition) throw new Exception(name);
        }

        private static int Main(string[] args)
        {
            try
            {
                Check();
                if (args.SequenceEqual(new[] { "--verify-installed-codex" })) VerifyInstalledCodex();
                if (args.SequenceEqual(new[] { "--verify-desktop-claude" })) VerifyDesktopClaude();
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error.GetType().Name + ": " + error.Message); return 1; }
        }

        private static void VerifyDesktopClaude()
        {
            string exe = ClaudeDiscovery.FindDesktopCli();
            Assert(exe != null, "Claude Desktop's bundled executable must be discoverable");
            using (var process = Process.Start(new ProcessStartInfo(exe, "--version") {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
            }))
            {
                if (!process.WaitForExit(10000)) { process.Kill(); throw new TimeoutException("Claude --version timed out"); }
                string version = process.StandardOutput.ReadToEnd().Trim();
                Assert(process.ExitCode == 0 && version.Contains("Claude Code"), "The bundled Claude Code executable must run");
                Console.WriteLine("Detected and launched bundled Claude Code: " + version);
            }
        }

        private static void VerifyInstalledCodex()
        {
            string exe = CodexDiscovery.Find(null, "", CodexDiscovery.RegisteredPackageFolders(), File.Exists);
            Assert(exe != null, "Codex desktop must be discoverable with PATH empty");
            using (var process = Process.Start(new ProcessStartInfo(exe, "--version") {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
            }))
            {
                if (!process.WaitForExit(10000)) { process.Kill(); throw new TimeoutException("Codex --version timed out"); }
                string version = process.StandardOutput.ReadToEnd().Trim();
                Assert(process.ExitCode == 0 && version.IndexOf("codex", StringComparison.OrdinalIgnoreCase) >= 0,
                    "The bundled Codex CLI must run outside the desktop app");
                Console.WriteLine("Detected and launched the registered desktop CLI with PATH lookup disabled: " + version);
            }
        }

        private static void Check()
        {
            var work = new Account { Id = "a", Provider = "OpenAI", Label = "Work", Pinned = true };
            var personal = new Account { Id = "b", Provider = "OpenAI", Label = "Personal" };
            var claudeAccount = new Account { Id = "c", Provider = "Claude" };
            var now = DateTimeOffset.UtcNow;
            var readings = new Dictionary<string, Reading> {
                { work.Id, Data.NewReading(new[] {
                    new Quota { Window = "Week", Remaining = 0 },
                    new Quota { Window = "5h", Remaining = 100 },
                    new Quota { Window = "Other Week", Remaining = 50 }
                }) },
                { personal.Id, Data.NewReading(new[] {
                    new Quota { Window = "Week", Remaining = 49 },
                    new Quota { Window = "5h", Remaining = 20, Resets = now.AddMinutes(-1) }
                }) }
            };
            var summary = TaskbarSummary.Build(new[] { personal, work, claudeAccount }, readings, id => false, now);
            Assert(summary.Length == 2 && summary[0].Name == "Work" && summary[0].Value == "X5h 100%  X7d 0%" &&
                summary[1].Name == "Personal" && summary[1].Value == "X7d 49%",
                "Show available quota windows, including zero, without missing or expired placeholders");
            int needed = summary.Sum(item => item.Width);
            Assert(TaskbarSummary.Fit(summary, needed).Length == 2, "Both account summaries fit at their measured allocation");
            var narrow = TaskbarSummary.Fit(summary, summary[0].Width + 45);
            Assert(narrow.Length == 2 && narrow[0] == summary[0] && narrow[1].Name == "+1",
                "Overflow counts accounts hidden from the minibar");
            Assert(TaskbarSummary.Build(new[] { claudeAccount }, readings, id => false, now).Length == 0,
                "No account data means no minibar items");
            string desktopRoot = @"C:\Program Files\WindowsApps\OpenAI.Codex_test";
            string packaged = Path.Combine(desktopRoot, "app", "resources", "codex.exe");
            string explicitPath = @"D:\Tools\codex.exe";
            string pathCli = @"C:\CLI\codex.exe";
            string npmCli = @"C:\npm\node_modules\@openai\codex\node_modules\@openai\codex-win32-x64\vendor\x86_64-pc-windows-msvc\bin\codex.exe";
            Assert(CodexDiscovery.Find(null, "", new[] { desktopRoot }, p => p == packaged) == packaged,
                "The registered desktop package does not require PATH");
            Assert(CodexDiscovery.Find(explicitPath, @"C:\CLI", new[] { desktopRoot }, p => true) == explicitPath,
                "An explicitly selected executable takes precedence");
            Assert(CodexDiscovery.Find(null, @"relative;C:\CLI", new string[0], p => p == pathCli) == pathCli,
                "Native CLI on PATH remains supported");
            Assert(CodexDiscovery.Find(null, @"C:\npm", new string[0], p => p == npmCli) == npmCli,
                "Global npm installs can resolve the native CLI without running a shell shim");
            Assert(!CodexDiscovery.IsCodexExecutable(@"tools\codex.exe") && !CodexDiscovery.IsCodexExecutable(@"C:\Tools\other.exe"),
                "Only an absolute path to codex.exe is accepted");
            Reading codex = Sources.ParseCodex(Parse(@"{
                ""rateLimits"":{""primary"":{""usedPercent"":28,""windowDurationMins"":300,""resetsAt"":1800000000}},
                ""rateLimitsByLimitId"":{""codex"":{""primary"":{""usedPercent"":28}},""other"":{
                    ""limitName"":""Additional"",""secondary"":{""usedPercent"":0,""windowDurationMins"":10080}}}}"));
            Assert(codex.Windows.Count == 2 && codex.Windows[0].Remaining == 72 &&
                codex.Windows[1].Window == "Additional Week", "Codex base and additional quota");
            Assert(codex.Credits == null, "Absent Codex credits are not shown as zero");
            var creditsOnly = Sources.ParseCodex(Parse(@"{""rateLimits"":{""credits"":{""hasCredits"":true,""balance"":""25.50"",""unlimited"":false}}}"));
            Assert(creditsOnly.Windows.Count == 0 && creditsOnly.Credits == "25.5 credits", "Codex returns credits without quota windows");
            var zeroCredits = Sources.ParseCodex(Parse(@"{""rateLimitsByLimitId"":{""codex"":{""credits"":{""hasCredits"":false,""balance"":""0""}}}}"));
            Assert(zeroCredits.Credits == "0 credits", "Zero credit balance from Codex primary pool");
            var unlimited = Sources.ParseCodex(Parse(@"{""rateLimits"":{""credits"":{""hasCredits"":true,""unlimited"":true}}}"));
            Assert(unlimited.Credits == "Unlimited", "Unlimited credits are not a numeric allowance");

            string challenge = @"{""type"":""chatgptDeviceCode"",""loginId"":""44d04a1b-8a2c-4f20-93c5-22aa611f8ded"",
                ""verificationUrl"":""https://auth.openai.com/codex/device"",""userCode"":""ABCD-1234""}";
            Assert(Sources.ValidateDeviceCode(Parse(challenge)) == "ABCD-1234", "Official device code");
            try
            {
                Sources.ValidateDeviceCode(Parse(challenge.Replace("auth.openai.com", "auth.example")));
                throw new Exception("Never show a code from a different verification host");
            }
            catch (InvalidOperationException) { }

            Reading claude = Sources.ParseClaude(Parse(@"{
                ""rate_limits"":{""five_hour"":{""used_percentage"":42.25,""resets_at"":1800000000},
                ""seven_day"":{""used_percentage"":101}},
                ""transcript_path"":""private-path"",""access_token"":""example-secret""}"));
            Assert(claude.Windows.Count == 1 && claude.Windows[0].Remaining == 57.75, "Claude valid windows only");
            Assert(Sources.ParseClaude(Parse(@"{}")) == null, "Claude no sample before quota data");

            Reading gemini = Sources.ParseGemini(@"{
                ""status"":""SUCCESS"",""command"":{""data"":{""groups"":[{""name"":""Gemini Models"",""buckets"":[
                    {""window"":""weekly"",""remaining_fraction"":0.6,""reset_time"":""2027-01-01T03:00:00Z""},
                    {""window"":""5h"",""remaining_fraction"":1,""reset_time"":""1970-01-01T00:00:00Z""}
                ]}]}}}");
            Assert(gemini.Windows.Count == 2 && gemini.Windows[0].Window == "Gemini Models weekly" &&
                gemini.Windows[0].Remaining == 60 && gemini.Windows[0].Resets.HasValue &&
                !gemini.Windows[1].Resets.HasValue, "Antigravity quota format and reset sentinel");
            try { Sources.ParseGemini(@"{""status"":""ERROR""}"); throw new Exception("Antigravity errors must fail"); }
            catch (InvalidOperationException) { }

            string path = Path.Combine(Path.GetTempPath(), "minibar-test-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                Data.Save(path, claude);
                Data.Save(path, claude);
                string bytes = File.ReadAllText(path);
                Assert(!bytes.Contains("private-path") && !bytes.Contains("example-secret"), "Claude storage projection");
                var again = Data.Read<Reading>(path);
                Assert(again.Windows.Single().Resets == claude.Windows.Single().Resets && again.Observed == claude.Observed,
                    "Snapshot date round-trip");
                var account = new Account { Provider = "Claude", Label = "Example" };
                Data.Save(path, account);
                Assert(Data.Read<Account>(path).ExtraCredit == null, "Existing account has no manual credit entry");
                account.ExtraCredit = new ManualCredit { Amount = 0, Unit = "USD", RecordedAt = DateTimeOffset.UtcNow.ToString("O") };
                Data.Save(path, account);
                Assert(Data.Read<Account>(path).ExtraCredit.Amount == 0, "Manual zero credit amount survives serialization");
            }
            finally { File.Delete(path); }
            Assert(!Data.ValidId("../auth.json"), "Reject file traversal in status-line account ID");
            Console.WriteLine("Quota and privacy tests passed.");
        }
    }
}
