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
        public readonly bool HasAccount;

        public SummaryItem(int providerIndex, string name, string value, int width, bool hasAccount)
        {
            ProviderIndex = providerIndex;
            Name = name;
            Value = value;
            Width = width;
            HasAccount = hasAccount;
        }
    }

    internal static class TaskbarSummary
    {
        private static readonly string[] ShortNames = { "OAI", "Claude", "Gemini", "Grok" };

        public static SummaryItem[] Build(IEnumerable<Account> accounts, Func<Account, string> value)
        {
            var items = new List<SummaryItem>();
            for (int i = 0; i < Data.Providers.Length; i++)
            {
                var group = accounts.Where(a => a.Provider == Data.Providers[i]).OrderByDescending(a => a.Pinned).ToArray();
                if (group.Length == 0)
                    items.Add(new SummaryItem(i, ShortNames[i], "—", 88, false));
                else
                    foreach (var account in group)
                    {
                        string name = group.Length > 1 ? ShortNames[i] + " " + account.Label : ShortNames[i];
                        items.Add(new SummaryItem(i, name, value(account), group.Length > 1 ? 131 : 88, true));
                    }
            }
            return items.ToArray();
        }

        public static SummaryItem[] Fit(SummaryItem[] items, int width)
        {
            if (items.Sum(item => item.Width) <= width) return items;
            var active = items.Where(item => item.HasAccount).ToArray();
            if (active.Length == 0)
                return items.Take(Math.Max(0, width / 88)).ToArray();
            if (active.Sum(item => item.Width) <= width) return active;

            const int overflowWidth = 45;
            if (width < overflowWidth) return new SummaryItem[0];
            var visible = new List<SummaryItem>();
            int remaining = width - overflowWidth;
            foreach (var item in active)
            {
                if (item.Width > remaining) break;
                visible.Add(item);
                remaining -= item.Width;
            }
            visible.Add(new SummaryItem(-1, "+" + (active.Length - visible.Count), "", overflowWidth, false));
            return visible.ToArray();
        }
    }
}
