using System;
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

        private static int Main()
        {
            try { Check(); return 0; }
            catch (Exception error) { Console.Error.WriteLine(error.GetType().Name + ": " + error.Message); return 1; }
        }

        private static void Check()
        {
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
