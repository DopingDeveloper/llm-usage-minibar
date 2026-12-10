using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Minibar
{
    internal static class Sources
    {
        private const string CodexOptions = "-c \"cli_auth_credentials_store=\\\"keyring\\\"\"";

        public static Reading Poll(Account account)
        {
            switch (account.Provider)
            {
                case "OpenAI": return Codex(account);
                case "Gemini": return ParseGemini(Run(Command("agy", "usage --json", null), 15000));
                default: return Data.Read<Reading>(Data.Snapshot(account.Id));
            }
        }

        public static void CodexLogin(Account account, bool signOut)
        {
            var command = CodexCommand(account, signOut ? "logout" : "login");
            string result = Run(command, signOut ? 15000 : 180000);
            if (result == null) throw new InvalidOperationException();
        }

        internal const string CodexDeviceUrl = "https://auth.openai.com/codex/device";

        public static void CodexDeviceLogin(Account account, IProgress<string> code, CancellationToken cancellation)
        {
            using (var process = Start(CodexCommand(account, "app-server --listen stdio://")))
            {
                try
                {
                    InitializeCodex(process, cancellation);
                    process.StandardInput.WriteLine("{\"id\":4,\"method\":\"account/login/start\",\"params\":{\"type\":\"chatgptDeviceCode\"}}");
                    var challenge = Response(process, 4, cancellation);
                    string loginId = Data.Get(challenge, "loginId") as string;
                    code.Report(ValidateDeviceCode(challenge));
                    ReadMessage(process, message =>
                    {
                        if (!Equals(Data.Get(message, "method"), "account/login/completed")) return null;
                        object parameters = Data.Get(message, "params");
                        if (!Equals(Data.Get(parameters, "loginId"), loginId)) return null;
                        if (!Equals(Data.Get(parameters, "success"), true))
                            throw new InvalidOperationException("Device sign-in failed. Check whether it is enabled for this account.");
                        return parameters;
                    }, 900000, cancellation);
                }
                finally { Stop(process); }
            }
        }

        internal static string ValidateDeviceCode(object challenge)
        {
            Guid login;
            string code = Data.Get(challenge, "userCode") as string;
            if (!Equals(Data.Get(challenge, "type"), "chatgptDeviceCode") ||
                !Equals(Data.Get(challenge, "verificationUrl"), CodexDeviceUrl) ||
                !Guid.TryParse(Data.Get(challenge, "loginId") as string, out login) ||
                code == null || !Regex.IsMatch(code, @"\A[A-Z0-9]{3,10}-[A-Z0-9]{3,10}\z"))
                throw new InvalidOperationException("Codex returned an unrecognized device sign-in prompt.");
            return code;
        }

        private static ProcessStartInfo CodexCommand(Account account, string args)
        {
            string folder = Data.CodexHome(account.Id);
            Directory.CreateDirectory(folder);
            if (File.Exists(Path.Combine(folder, "auth.json")))
                throw new InvalidOperationException("Plaintext credential file present. Remove or migrate it with Codex before connecting.");
            return Command("codex", CodexOptions + " " + args, folder);
        }

        internal static ProcessStartInfo Command(string program, string args, string home)
        {
            string searchPath = Environment.GetEnvironmentVariable("PATH");
            string executable;
            if (program == "codex")
            {
                executable = CodexDiscovery.Find(Data.Read<string>(Data.CodexExecutablePath), searchPath,
                    CodexDiscovery.RegisteredPackageFolders(), File.Exists);
                if (executable == null)
                    throw new InvalidOperationException("Codex was not found. Install the Codex desktop app or right-click the tray icon and choose Locate Codex.");
            }
            else
            {
                executable = FindProviderCli(program, searchPath);
                if (executable == null)
                    throw new InvalidOperationException(program + ".exe was not found on PATH.");
            }
            return CreateCommand(executable, args, home, false);
        }

        private static ProcessStartInfo CreateCommand(string executable, string args, string home, bool interactive)
        {
            var info = new ProcessStartInfo(executable, args) {
                UseShellExecute = false, CreateNoWindow = !interactive, WorkingDirectory = home ?? Data.Root,
                RedirectStandardInput = !interactive, RedirectStandardOutput = !interactive, RedirectStandardError = !interactive
            };
            foreach (string key in new[] { "OPENAI_API_KEY", "OPENAI_BASE_URL", "OPENAI_ORGANIZATION",
                "OPENAI_ORG_ID", "OPENAI_PROJECT_ID", "CODEX_API_KEY", "CODEX_AUTH_TOKEN",
                "GEMINI_API_KEY", "GOOGLE_API_KEY" }) info.EnvironmentVariables.Remove(key);
            if (home != null) info.EnvironmentVariables["CODEX_HOME"] = home;
            return info;
        }

        private static string FindProviderCli(string program, string searchPath)
        {
            var paths = CodexDiscovery.SearchFolders(searchPath)
                .Concat(CodexDiscovery.SearchFolders(Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User)))
                .Concat(CodexDiscovery.SearchFolders(Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine)));
            if (program == "claude")
                paths = paths.Concat(new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin") });
            if (program == "agy")
                paths = paths.Concat(new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "antigravity-cli") });
            string executable = paths.Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(folder => Path.Combine(folder, program + ".exe")).FirstOrDefault(File.Exists);
            return executable ?? (program == "claude" ? ClaudeDiscovery.FindDesktopCli() : null);
        }

        public static bool OpenProviderLogin(string provider, bool openClaudeSession = false)
        {
            bool claude = provider == "Claude";
            string program = claude ? "claude" : "agy";
            string executable = FindProviderCli(program, Environment.GetEnvironmentVariable("PATH"));
            if (executable == null) return false;
            var command = CreateCommand(executable, claude && !openClaudeSession ? "auth login" : "", null, true);
            Directory.CreateDirectory(command.WorkingDirectory);
            using (var process = Process.Start(command))
                return process != null;
        }

        private static string ReadBounded(StreamReader reader)
        {
            var buffer = new char[1048577];
            int length = reader.ReadBlock(buffer, 0, buffer.Length);
            if (length == buffer.Length) throw new InvalidDataException();
            return new string(buffer, 0, length);
        }

        private static Process Start(ProcessStartInfo command)
        {
            Directory.CreateDirectory(command.WorkingDirectory);
            var process = new Process { StartInfo = command };
            process.ErrorDataReceived += (sender, args) => { };
            try { process.Start(); process.BeginErrorReadLine(); return process; }
            catch { process.Dispose(); throw; }
        }

        private static string Run(ProcessStartInfo command, int timeout)
        {
            using (var process = Start(command))
            {
                try
                {
                    process.StandardInput.Close();
                    var output = Task.Run(() => ReadBounded(process.StandardOutput));
                    if (!process.WaitForExit(timeout) || process.ExitCode != 0 || !output.Wait(3000))
                        throw new InvalidOperationException("The CLI could not complete the request. Check its version and sign-in.");
                    return output.Result;
                }
                finally { Stop(process); }
            }
        }

        private static void Stop(Process process)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
        }

        private static Reading Codex(Account account)
        {
            using (var process = Start(CodexCommand(account, "app-server --listen stdio://")))
            {
                try
                {
                    InitializeCodex(process, CancellationToken.None);
                    process.StandardInput.WriteLine("{\"id\":2,\"method\":\"account/rateLimits/read\"}");
                    return ParseCodex(Response(process, 2, CancellationToken.None));
                }
                finally { Stop(process); }
            }
        }

        private static void InitializeCodex(Process process, CancellationToken cancellation)
        {
            process.StandardInput.AutoFlush = true;
            process.StandardInput.WriteLine("{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"llm_usage_minibar\",\"version\":\"0.2.5\"}}}");
            Response(process, 1, cancellation);
            process.StandardInput.WriteLine("{\"method\":\"initialized\"}");
        }

        private static object Response(Process process, int id, CancellationToken cancellation)
        {
            return ReadMessage(process, answer =>
            {
                if (Data.Number(Data.Get(answer, "id")) != id) return null;
                object result = Data.Get(answer, "result");
                if (result == null)
                    throw new InvalidOperationException("Codex rejected the request. Check the CLI version and account settings.");
                return result;
            }, 15000, cancellation);
        }

        private static object ReadMessage(Process process, Func<object, object> select, int timeout, CancellationToken cancellation)
        {
            var read = Task.Run(() =>
            {
                try
                {
                    for (int count = 0; count < 128; count++)
                    {
                        string line = process.StandardOutput.ReadLine();
                        if (line == null || line.Length > 1048576) break;
                        var result = select(Data.Json().DeserializeObject(line));
                        if (result != null) return result;
                    }
                    return (object)new InvalidOperationException("The Codex connection closed before responding.");
                }
                catch (Exception error) { return error; }
            });
            if (!read.Wait(timeout, cancellation)) throw new TimeoutException("Codex did not respond in time.");
            var failure = read.Result as Exception;
            if (failure != null) throw failure;
            return read.Result;
        }

        internal static Reading ParseCodex(object result)
        {
            var quotas = new List<Quota>();
            object primary = Data.Get(result, "rateLimits");
            string credits = CodexCredits(Data.Get(primary, "credits"));
            AddCodex(quotas, primary, "");
            var pools = Data.Get(result, "rateLimitsByLimitId") as IDictionary<string, object>;
            if (pools != null)
            {
                credits = credits ?? CodexCredits(Data.Get(Data.Get(pools, "codex"), "credits"));
                foreach (var entry in pools.Take(20))
                {
                    if (entry.Key == "codex" && quotas.Count > 0) continue;
                    string label = Data.Text(Data.Get(entry.Value, "limitName"), 45) ?? Data.Text(entry.Key, 45);
                    AddCodex(quotas, entry.Value, label + " ");
                }
            }
            if (credits == null) return RequireWindows(quotas);
            var reading = Data.NewReading(quotas);
            reading.Credits = credits;
            return reading;
        }

        private static string CodexCredits(object credit)
        {
            if (Equals(Data.Get(credit, "unlimited"), true)) return "Unlimited";
            decimal amount;
            if (decimal.TryParse(Data.Get(credit, "balance") as string, NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out amount))
                return amount.ToString("0.############################", CultureInfo.InvariantCulture) + " credits";
            if (Equals(Data.Get(credit, "hasCredits"), false)) return "No credits";
            return Equals(Data.Get(credit, "hasCredits"), true) ? "Available · balance not reported" : null;
        }

        private static void AddCodex(List<Quota> quotas, object source, string prefix)
        {
            foreach (string key in new[] { "primary", "secondary" })
            {
                object window = Data.Get(source, key);
                double? used = Data.Percent(Data.Get(window, "usedPercent"));
                if (!used.HasValue) continue;
                double? minutes = Data.Number(Data.Get(window, "windowDurationMins"));
                string duration = minutes == 300 ? "5h" : minutes == 10080 ? "Week" :
                    minutes.HasValue && minutes.Value > 0 ? minutes.Value.ToString(CultureInfo.InvariantCulture) + " min" :
                    key == "primary" ? "Primary" : "Secondary";
                quotas.Add(new Quota { Window = prefix + duration, Remaining = 100 - used, Resets = Data.Reset(Data.Get(window, "resetsAt")) });
            }
        }

        internal static Reading ParseClaude(object input)
        {
            var quotas = new List<Quota>();
            object limits = Data.Get(input, "rate_limits");
            foreach (string key in new[] { "five_hour", "seven_day" })
            {
                object window = Data.Get(limits, key);
                double? used = Data.Percent(Data.Get(window, "used_percentage"));
                if (used.HasValue)
                    quotas.Add(new Quota { Window = key == "five_hour" ? "5h" : "Week",
                        Remaining = 100 - used, Resets = Data.Reset(Data.Get(window, "resets_at")) });
            }
            return quotas.Count == 0 ? null : Data.NewReading(quotas);
        }

        internal static Reading ParseGemini(string json)
        {
            object response = Data.Json().DeserializeObject(json);
            if (!Equals(Data.Get(response, "status"), "SUCCESS"))
                throw new InvalidOperationException("Antigravity usage failed. Check its CLI sign-in.");
            object data = Data.Get(Data.Get(response, "command"), "data");
            var quotas = new List<Quota>();
            foreach (object group in Data.Items(Data.Get(data, "groups")).Cast<object>().Take(16))
            {
                string name = Data.Text(Data.Get(group, "name"), 54) ?? "Antigravity";
                foreach (object bucket in Data.Items(Data.Get(group, "buckets")).Cast<object>().Take(12))
                {
                    double? fraction = Data.Number(Data.Get(bucket, "remaining_fraction"));
                    double? count = Data.Number(Data.Get(bucket, "remaining_count"));
                    double? percentage = fraction >= 0 && fraction <= 1 ? fraction * 100 : null;
                    string amount = count >= 0 ? count.Value.ToString("0.##", CultureInfo.InvariantCulture) : null;
                    if (!percentage.HasValue && amount == null) continue;
                    string period = Data.Text(Data.Get(bucket, "window"), 24);
                    quotas.Add(new Quota { Window = (name + " " + period).Trim(), Remaining = percentage,
                        Amount = amount, Resets = Data.Reset(Data.Get(bucket, "reset_time")) });
                }
            }
            return RequireWindows(quotas.Take(32).ToList());
        }

        private static Reading RequireWindows(List<Quota> quotas)
        {
            if (quotas.Count == 0)
                throw new InvalidOperationException("The CLI returned no recognizable quota. Check its version and subscription.");
            return Data.NewReading(quotas);
        }
    }
}
