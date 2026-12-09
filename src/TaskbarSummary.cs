using System;
using System.Collections.Generic;
using System.Linq;

namespace Minibar
{
    internal sealed class SummaryItem
    {
        public readonly int ProviderIndex;
        public readonly string Name;
        public readonly string Value;
        public readonly int Width;

        public SummaryItem(int providerIndex, string name, string value, int width)
        {
            ProviderIndex = providerIndex;
            Name = name;
            Value = value;
            Width = width;
        }
    }

    internal static class TaskbarSummary
    {
        private static readonly string[] ShortNames = { "X", "C", "G", "T" };

        public static SummaryItem[] Build(IEnumerable<Account> accounts, IDictionary<string, Reading> readings,
            Func<string, bool> hasError, DateTimeOffset now)
        {
            var items = new List<SummaryItem>();
            for (int i = 0; i < Data.Providers.Length; i++)
            {
                var group = accounts.Where(a => a.Provider == Data.Providers[i]).OrderByDescending(a => a.Pinned).ToArray();
                foreach (var account in group)
                {
                    Reading reading;
                    if (!readings.TryGetValue(account.Id, out reading) || reading.Windows == null) continue;
                    string marker = hasError(account.Id) || now - reading.Observed > TimeSpan.FromMinutes(10) ? "*" : "";
                    var windows = reading.Windows
                        .Where(q => q != null && (q.Remaining.HasValue || !string.IsNullOrWhiteSpace(q.Amount)) &&
                            (!q.Resets.HasValue || q.Resets > now))
                        .GroupBy(q => Period(q.Window))
                        .OrderBy(q => q.Key == "5h" ? 0 : q.Key == "7d" ? 1 : 2);
                    var values = new List<string>();
                    foreach (var window in windows)
                    {
                        var quota = window.OrderBy(q => q.Remaining ?? double.MaxValue).First();
                        string value = quota.Remaining.HasValue ? quota.Remaining.Value.ToString("0.#") + "%" : quota.Amount;
                        values.Add(ShortNames[i] + window.Key + " " + value + marker);
                    }
                    if (values.Count > 0)
                    {
                        string name = group.Length > 1 ? account.Label ?? "" : "";
                        string text = string.Join("  ", values);
                        int nameWidth = name.Length == 0 ? 0 : Math.Min(72, name.Sum(c => c > 127 ? 12 : 7) + 8);
                        items.Add(new SummaryItem(i, name, text, text.Length * 7 + 12 + nameWidth));
                    }
                }
            }
            return items.ToArray();
        }

        public static SummaryItem[] Fit(SummaryItem[] items, int width)
        {
            if (items.Sum(item => item.Width) <= width) return items;
            const int overflowWidth = 45;
            if (width < overflowWidth) return new SummaryItem[0];
            var visible = new List<SummaryItem>();
            int remaining = width - overflowWidth;
            foreach (var item in items)
            {
                if (item.Width > remaining) break;
                visible.Add(item);
                remaining -= item.Width;
            }
            visible.Add(new SummaryItem(-1, "+" + (items.Length - visible.Count), "", overflowWidth));
            return visible.ToArray();
        }

        private static string Period(string label)
        {
            string window = (label ?? "").Split(' ').LastOrDefault();
            switch ((window ?? "").ToLowerInvariant())
            {
                case "5h": return "5h";
                case "weekly":
                case "week":
                case "7d": return "7d";
                default: return "";
            }
        }
    }
}
