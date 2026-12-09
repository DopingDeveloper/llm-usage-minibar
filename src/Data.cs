using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;

namespace Minibar
{
    public sealed class Account
    {
        public string Id { get; set; }
        public string Provider { get; set; }
        public string Label { get; set; }
        public bool Pinned { get; set; }
        public ManualCredit ExtraCredit { get; set; }
    }

    public sealed class ManualCredit
    {
        public decimal Amount { get; set; }
        public string Unit { get; set; }
        public string RecordedAt { get; set; }
    }

    public sealed class Quota
    {
        public string Window { get; set; }
        public double? Remaining { get; set; }
        public string Amount { get; set; }
        public string ResetTime { get; set; }
        [ScriptIgnore]
        public DateTimeOffset? Resets
        {
            get { return Data.Reset(ResetTime); }
            set { ResetTime = value.HasValue ? value.Value.ToString("O", CultureInfo.InvariantCulture) : null; }
        }
    }

    public sealed class Reading
    {
        public string ObservedTime { get; set; }
        public string Credits { get; set; }
        [ScriptIgnore]
        public DateTimeOffset Observed
        {
            get { return Data.Reset(ObservedTime) ?? DateTimeOffset.MinValue; }
            set { ObservedTime = value.ToString("O", CultureInfo.InvariantCulture); }
        }
        public List<Quota> Windows { get; set; }
    }

    internal static class Data
    {
        public static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LlmUsageMinibar");
        public static readonly string[] Providers = { "OpenAI", "Claude", "Gemini", "Grok" };
        public static string ConfigPath { get { return Path.Combine(Root, "accounts.json"); } }
        public static string CodexExecutablePath { get { return Path.Combine(Root, "codex-executable.json"); } }
        public static string Snapshot(string id) { return Path.Combine(Root, "readings", id + ".json"); }
        public static string CodexHome(string id) { return Path.Combine(Root, "codex", id); }
        public static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = 1048576, RecursionLimit = 32 }; }

        public static void Save<T>(string path, T value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, Json().Serialize(value));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { File.Delete(temp); }
        }

        public static T Read<T>(string path)
        {
            if (!File.Exists(path)) return default(T);
            if (new FileInfo(path).Length > 1048576) throw new InvalidDataException();
            return Json().Deserialize<T>(File.ReadAllText(path));
        }

        public static bool ValidId(string id)
        {
            Guid parsed;
            return Guid.TryParseExact(id, "N", out parsed);
        }

        public static void WithSnapshotLock(string id, Action action)
        {
            using (var mutex = new Mutex(false, @"Local\LlmUsageMinibar-Snapshot-" + id))
            {
                bool acquired;
                try { acquired = mutex.WaitOne(3000); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired) throw new TimeoutException();
                try { action(); }
                finally { mutex.ReleaseMutex(); }
            }
        }

        public static object Get(object value, string key)
        {
            var map = value as IDictionary<string, object>;
            object child;
            return map != null && map.TryGetValue(key, out child) ? child : null;
        }

        public static IEnumerable Items(object value)
        {
            return value is IList ? (IList)value : new object[0];
        }

        public static double? Number(object value)
        {
            double number;
            if (!double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                || double.IsNaN(number) || double.IsInfinity(number)) return null;
            return number;
        }

        public static double? Percent(object value)
        {
            double? number = Number(value);
            return number >= 0 && number <= 100 ? number : null;
        }

        public static DateTimeOffset? Reset(object value)
        {
            double? seconds = Number(value);
            if (seconds.HasValue && seconds.Value > 0 && seconds.Value <= 253402300799)
                return new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero).AddSeconds(Math.Floor(seconds.Value));
            DateTimeOffset date;
            return DateTimeOffset.TryParse(value as string, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out date)
                && date > new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero) ? date : (DateTimeOffset?)null;
        }

        public static string Text(object value, int maximum)
        {
            string text = value as string;
            if (text == null) return null;
            return new string(text.Where(c => !char.IsControl(c)).Take(maximum).ToArray()).Trim();
        }

        public static Reading NewReading(IEnumerable<Quota> windows)
        {
            return new Reading { Observed = DateTimeOffset.UtcNow, Windows = windows.ToList() };
        }
    }
}
