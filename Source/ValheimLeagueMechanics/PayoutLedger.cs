#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;

namespace ValheimEncounters
{
    internal class PayoutLedger
    {
        internal const int Step = 20;

        internal int Paid;
        internal int Cap = 100;
        internal bool ExtraPaid, SkyPaid;
        internal int Rolls;
        internal int Players;

        internal bool Ground(int paid, int earned, out int from, out int to)
        {
            to = Math.Min(Floor(earned), Cap);
            from = Math.Max(Paid, Clamp(paid));
            if (to <= from) { return false; }
            Paid = to;
            return true;
        }

        internal bool Extra()
        {
            if (ExtraPaid || (Rolls & RewardPayout.ExtraHit) == 0) { return false; }
            ExtraPaid = true;
            return true;
        }

        internal bool Sky()
        {
            if (SkyPaid || (Rolls & RewardPayout.SkyHit) == 0) { return false; }
            SkyPaid = true;
            return true;
        }

        internal void Close() { Paid = 100; ExtraPaid = SkyPaid = true; }

        internal static int Share(int perPlayer, int players, int from, int to)
        {
            long total = (long)Math.Max(0, perPlayer) * Math.Max(1, players);
            return (int)Math.Min(int.MaxValue, total * to / 100 - total * from / 100);
        }

        internal static int Floor(int percent) => Clamp(percent) / Step * Step;
        private static int Clamp(int percent) => Math.Max(0, Math.Min(100, percent));

        internal string Encode()
        {
            if (Paid == 0 && !ExtraPaid && !SkyPaid && Rolls == 0 && Players == 0) { return string.Empty; }
            return string.Join("|", Text(Paid), Text(ExtraPaid ? 1 : 0), Text(SkyPaid ? 1 : 0), Text(Rolls), Text(Players));
        }

        internal bool Decode(string text)
        {
            string[] parts = (text ?? string.Empty).Split('|');
            if (parts.Length != 5) { return false; }
            List<int> n = new List<int>();
            foreach (string part in parts)
            {
                if (!int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)) { return false; }
                n.Add(value);
            }
            Paid = Clamp(n[0]);
            ExtraPaid = n[1] != 0;
            SkyPaid = n[2] != 0;
            Rolls = n[3];
            Players = Math.Max(0, n[4]);
            return true;
        }

        private static string Text(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
