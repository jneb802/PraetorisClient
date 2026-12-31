#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;

namespace ValheimEncounters
{
    internal class PayoutEntry
    {
        internal Dictionary<string, int> Ground = new Dictionary<string, int>();
        internal List<BonusReward> Rolls = new List<BonusReward>();
        internal Dictionary<string, int> BonusWave = new Dictionary<string, int>();
        internal Dictionary<string, int> Sky = new Dictionary<string, int>();

        internal bool PaysGround => Ground.Count > 0 || Rolls.Count > 0;

        internal static PayoutEntry From(EncounterDefinition def)
        {
            PayoutEntry entry = new PayoutEntry { Ground = Copy(def?.Rewards), BonusWave = Copy(def?.ExtraWaveRewards), Sky = Copy(def?.SkyArena?.Rewards) };
            foreach (BonusReward bonus in def?.BonusRewards ?? new List<BonusReward>())
            {
                if (bonus == null || string.IsNullOrEmpty(bonus.Item)) { continue; }
                entry.Rolls.Add(new BonusReward
                {
                    Item = bonus.Item, Amount = Math.Max(0, bonus.Amount), Chance = Positive(bonus.Chance), PerPlayer = bonus.PerPlayer,
                    Rarities = bonus.Rarities != null && bonus.Rarities.Count > 0 ? bonus.Rarities.Where(r => !string.IsNullOrEmpty(r.Key)).ToDictionary(r => r.Key, r => Positive(r.Value)) : null
                });
            }
            return entry;
        }

        private static Dictionary<string, int> Copy(Dictionary<string, int> from) =>
            (from ?? new Dictionary<string, int>()).Where(r => !string.IsNullOrEmpty(r.Key)).ToDictionary(r => r.Key, r => Math.Max(0, r.Value));

        private static float Positive(float n) => n > 0f && !float.IsInfinity(n) ? n : 0f;
    }

    internal static class PayoutConfig
    {
        private const string FileName = "Payouts.yaml";
        private static readonly string[] Sections = { "ground", "rolls", "bonusWave", "sky" };

        private static Dictionary<string, PayoutEntry> entries = new Dictionary<string, PayoutEntry>();

        internal static PayoutEntry For(string location) =>
            !string.IsNullOrEmpty(location) && entries.TryGetValue(location, out PayoutEntry found) ? found : null;

        internal static void Clear() { entries = new Dictionary<string, PayoutEntry>(); }

        internal static void Load(Dictionary<string, PayoutEntry> seeds, Dictionary<string, PayoutEntry> builtIn, Dictionary<string, string> names)
        {
            string path = Path.Combine(Path.Combine(Paths.ConfigPath, "ValheimEncounters"), FileName);
            entries = LoadFrom(path, seeds, builtIn, names, s => Jotunn.Logger.LogInfo(s), s => Jotunn.Logger.LogError(s));
        }

        internal static Dictionary<string, PayoutEntry> LoadFrom(string path, Dictionary<string, PayoutEntry> seeds, Dictionary<string, PayoutEntry> builtIn,
            Dictionary<string, string> names, Action<string> info, Action<string> error)
        {
            string text = null;
            Dictionary<string, PayoutEntry> read = new Dictionary<string, PayoutEntry>();
            try
            {
                if (File.Exists(path)) { text = File.ReadAllText(path); read = Parse(text); }
            }
            catch (Exception ex)
            {
                error($"Could not read {path}: {ex.Message}. The file is left as it is; the built-in payouts are used until it is fixed and the server restarted");
                return builtIn;
            }

            List<string> missing = seeds.Keys.Where(k => !read.ContainsKey(k)).ToList();
            if (missing.Count > 0)
            {
                string added = string.Concat(missing.Select(k => "\n" + Write(k, seeds[k], names != null && names.TryGetValue(k, out string name) ? name : null)));
                string whole = (text == null ? Header : text.Length > 0 && !text.EndsWith("\n") ? text + "\n" : text) + added;
                foreach (string location in missing) { read[location] = seeds[location]; }
                try
                {
                    Parse(whole);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    if (text == null) { File.WriteAllText(path, whole); }
                    else { File.AppendAllText(path, whole.Substring(text.Length)); }
                    info($"{(text == null ? "Wrote" : "Added to")} {path}: {string.Join(", ", missing)}");
                }
                catch (Exception ex) { error($"Could not write {path}: {ex.Message}"); }
            }
            info($"Loaded payouts for {read.Count} encounter(s) from {path}");
            return read;
        }

        private const string Header =
            "# ValheimEncounters payouts: everything an encounter pays at its stone.\n" +
            "#\n" +
            "# READ AT SERVER START ONLY. Restart the server (or reload the world when hosting) after a change.\n" +
            "# Only the server uses this file; it is never sent to players.\n" +
            "#\n" +
            "# One entry per encounter, named by its Location in Encounters.json. The parts:\n" +
            "#   ground     item: amount per bound player for clearing the ground waves. Abandoning pays the earned share.\n" +
            "#   rolls      extras on a full clear. chance is in percent. perPlayer: true rolls once for every bound player,\n" +
            "#              false once for the group. With rarities (weights, they need not add up to 100) a hit also picks\n" +
            "#              a rarity, which replaces {Rarity} in the item's name.\n" +
            "#   bonusWave  item: amount per bound player, on top, for clearing the bonus wave.\n" +
            "#   sky        item: amount per bound player, on top, for clearing the cave in the sky.\n" +
            "# A part that is \"none\" or left out pays nothing. To make an encounter pay nothing keep its name and write\n" +
            "# \"none\" after it: an entry that is missing is added again with its default payouts.\n" +
            "#\n" +
            "# Indent with spaces, not tabs. A mistake anywhere is reported in the log with its line, and the built-in\n" +
            "# payouts are used for every encounter until it is fixed.\n";

        internal static string Write(string location, PayoutEntry entry, string name)
        {
            StringBuilder sb = new StringBuilder();
            if (!string.IsNullOrEmpty(name)) { sb.Append("# " + name.Replace('\n', ' ').Replace('\r', ' ') + "\n"); }
            sb.Append(Quote(location) + ":\n");
            Amounts(sb, "ground", entry.Ground);
            if (entry.Rolls.Count == 0) { sb.Append("  rolls: none\n"); }
            else
            {
                sb.Append("  rolls:\n");
                foreach (BonusReward roll in entry.Rolls)
                {
                    sb.Append("    - item: " + Quote(roll.Item) + "\n");
                    sb.Append("      amount: " + roll.Amount.ToString(CultureInfo.InvariantCulture) + "\n");
                    sb.Append("      chance: " + Number(roll.Chance) + "\n");
                    sb.Append("      perPlayer: " + (roll.PerPlayer ? "true" : "false") + "\n");
                    if (roll.Rarities == null || roll.Rarities.Count == 0) { continue; }
                    sb.Append("      rarities:\n");
                    foreach (KeyValuePair<string, float> rarity in roll.Rarities) { sb.Append("        " + Quote(rarity.Key) + ": " + Number(rarity.Value) + "\n"); }
                }
            }
            Amounts(sb, "bonusWave", entry.BonusWave);
            Amounts(sb, "sky", entry.Sky);
            return sb.ToString();
        }

        private static void Amounts(StringBuilder sb, string section, Dictionary<string, int> amounts)
        {
            if (amounts.Count == 0) { sb.Append("  " + section + ": none\n"); return; }
            sb.Append("  " + section + ":\n");
            foreach (KeyValuePair<string, int> item in amounts) { sb.Append("    " + Quote(item.Key) + ": " + item.Value.ToString(CultureInfo.InvariantCulture) + "\n"); }
        }

        private static string Number(float n) => n.ToString("R", CultureInfo.InvariantCulture);

        private static string Quote(string name)
        {
            bool plain = name.Length > 0 && (char.IsLetterOrDigit(name[0]) || name[0] == '_') && !IsNone(name)
                         && name.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '{' || c == '}' || c == '.' || c == '-');
            return plain ? name : "'" + name.Replace("'", "''") + "'";
        }

        private class Node
        {
            internal string Key, Value;
            internal bool Item;
            internal int Indent, Line;
            internal readonly List<Node> Children = new List<Node>();
        }

        internal static Dictionary<string, PayoutEntry> Parse(string text)
        {
            Dictionary<string, PayoutEntry> result = new Dictionary<string, PayoutEntry>();
            foreach (Node location in Tree(text).Children)
            {
                if (location.Item) { throw Bad(location, "expected an encounter's name, not a list"); }
                if (result.ContainsKey(location.Key)) { throw Bad(location, $"'{location.Key}' is in the file twice"); }
                PayoutEntry entry = new PayoutEntry();
                result[location.Key] = entry;
                HashSet<string> seen = new HashSet<string>();
                foreach (Node part in Group(location))
                {
                    string section = Sections.FirstOrDefault(s => string.Equals(s, part.Key, StringComparison.OrdinalIgnoreCase));
                    if (section == null) { throw Bad(part, $"unknown part '{part.Key}'; expected {string.Join(", ", Sections)}"); }
                    if (!seen.Add(section)) { throw Bad(part, $"'{section}' is in '{location.Key}' twice"); }
                    switch (section)
                    {
                        case "ground": entry.Ground = ReadAmounts(part); break;
                        case "rolls": entry.Rolls = ReadRolls(part); break;
                        case "bonusWave": entry.BonusWave = ReadAmounts(part); break;
                        case "sky": entry.Sky = ReadAmounts(part); break;
                    }
                }
            }
            return result;
        }

        private static Dictionary<string, int> ReadAmounts(Node part)
        {
            Dictionary<string, int> amounts = new Dictionary<string, int>();
            foreach (Node item in Group(part))
            {
                if (amounts.ContainsKey(item.Key)) { throw Bad(item, $"'{item.Key}' is in this list twice"); }
                amounts[item.Key] = Whole(item);
            }
            return amounts;
        }

        private static List<BonusReward> ReadRolls(Node part)
        {
            List<BonusReward> rolls = new List<BonusReward>();
            if (part.Value != null && !IsNone(part.Value)) { throw Bad(part, "expected a list of '- item: ...' lines below, or none"); }
            foreach (Node item in part.Children)
            {
                if (!item.Item) { throw Bad(item, "expected a list: start each roll with '- item: ...'"); }
                BonusReward roll = new BonusReward();
                HashSet<string> seen = new HashSet<string>();
                foreach (Node field in item.Children)
                {
                    string key = field.Item ? string.Empty : field.Key.ToLowerInvariant();
                    if (!seen.Add(key)) { throw Bad(field, $"'{field.Key}' is in this roll twice"); }
                    if (key != "rarities" && field.Children.Count > 0) { throw Bad(field.Children[0], "nothing can be indented below this value"); }
                    switch (key)
                    {
                        case "item": roll.Item = field.Value; break;
                        case "amount": roll.Amount = Whole(field); break;
                        case "chance": roll.Chance = Decimal(field, percent: true); break;
                        case "perplayer":
                            if (!bool.TryParse(field.Value, out bool perPlayer)) { throw Bad(field, "perPlayer must be true or false"); }
                            roll.PerPlayer = perPlayer;
                            break;
                        case "rarities":
                            Dictionary<string, float> rarities = new Dictionary<string, float>();
                            foreach (Node rarity in Group(field))
                            {
                                if (rarities.ContainsKey(rarity.Key)) { throw Bad(rarity, $"'{rarity.Key}' is in this list twice"); }
                                rarities[rarity.Key] = Decimal(rarity, percent: false);
                            }
                            roll.Rarities = rarities.Count > 0 ? rarities : null;
                            break;
                        default: throw Bad(field, $"unknown setting '{field.Key}'; expected item, amount, chance, perPlayer, rarities");
                    }
                }
                if (string.IsNullOrEmpty(roll.Item)) { throw Bad(item, "this roll has no item"); }
                rolls.Add(roll);
            }
            return rolls;
        }

        private static List<Node> Group(Node node)
        {
            if (node.Value != null && !IsNone(node.Value)) { throw Bad(node, $"expected indented lines below '{node.Key}', or none; found '{node.Value}'"); }
            Node item = node.Children.FirstOrDefault(c => c.Item);
            if (item != null) { throw Bad(item, "a list is not expected here"); }
            return node.Children;
        }

        private static int Whole(Node node)
        {
            if (node.Children.Count > 0) { throw Bad(node.Children[0], "nothing can be indented below this value"); }
            if (!int.TryParse(node.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n) || n < 0) { throw Bad(node, $"'{node.Key}' must be a whole number, 0 or more; found '{node.Value}'"); }
            return n;
        }

        private static float Decimal(Node node, bool percent)
        {
            if (node.Children.Count > 0) { throw Bad(node.Children[0], "nothing can be indented below this value"); }
            string text = percent ? node.Value?.TrimEnd('%', ' ') : node.Value;
            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float n) || !(n >= 0f) || float.IsInfinity(n)) { throw Bad(node, $"'{node.Key}' must be a number, 0 or more (with a point, not a comma); found '{node.Value}'"); }
            return n;
        }

        private static bool IsNone(string value)
        {
            string v = value.ToLowerInvariant();
            return v == "none" || v == "null" || v == "~" || v == "{}" || v == "[]";
        }

        private static FormatException Bad(Node node, string why) => Bad(node.Line, why);
        private static FormatException Bad(int line, string why) => new FormatException($"line {line}: {why}");

        private static Node Tree(string text)
        {
            Node root = new Node { Indent = -1 };
            Stack<Node> open = new Stack<Node>();
            open.Push(root);
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                int number = i + 1;
                string line = WithoutComment(lines[i]).TrimEnd();
                string body = line.TrimStart(' ');
                if (body.Trim().Length == 0 || line == "---") { continue; }
                if (char.IsWhiteSpace(body[0])) { throw Bad(number, "indent with spaces, not tabs"); }
                int indent = line.Length - body.Length;

                bool item = body == "-" || body.StartsWith("- ");
                if (item)
                {
                    while (open.Peek().Indent > indent || open.Peek().Indent == indent && open.Peek().Item) { open.Pop(); }
                    Node dash = new Node { Item = true, Indent = indent, Line = number };
                    Add(open.Peek(), dash);
                    open.Push(dash);
                    string rest = body.Substring(1).TrimStart(' ');
                    if (rest.Length == 0) { continue; }
                    indent += body.Length - rest.Length;
                    body = rest;
                }
                while (open.Peek().Indent >= indent) { open.Pop(); }
                Node node = Line(body, indent, number);
                Add(open.Peek(), node);
                open.Push(node);
            }
            return root;
        }

        private static void Add(Node parent, Node child)
        {
            if (parent.Indent < 0 && child.Indent != 0) { throw Bad(child, "an encounter's name must start at the beginning of the line"); }
            if (parent.Value != null) { throw Bad(child, $"this line is indented below '{parent.Key}: {parent.Value}'"); }
            if (parent.Children.Count > 0 && parent.Children[0].Indent != child.Indent) { throw Bad(child, "the indentation does not line up with the lines above"); }
            parent.Children.Add(child);
        }

        private static Node Line(string body, int indent, int number)
        {
            int at = 0;
            string key;
            if (body[0] == '\'' || body[0] == '"')
            {
                key = Quoted(body, number, out at);
                if (at >= body.Length || body[at] != ':') { throw Bad(number, "expected ':' after the name"); }
            }
            else
            {
                while (at < body.Length && !(body[at] == ':' && (at + 1 == body.Length || char.IsWhiteSpace(body[at + 1])))) { at++; }
                if (at == body.Length) { throw Bad(number, $"expected 'name: value', found '{body}'"); }
                key = body.Substring(0, at).TrimEnd();
            }
            if (key.Length == 0) { throw Bad(number, "the name before ':' is missing"); }

            string value = body.Substring(at + 1).Trim();
            if (value.Length > 0 && (value[0] == '\'' || value[0] == '"'))
            {
                string inner = Quoted(value, number, out int end);
                if (end != value.Length) { throw Bad(number, "unexpected text after the closing quote"); }
                value = inner;
            }
            return new Node { Key = key, Value = value.Length > 0 ? value : null, Indent = indent, Line = number };
        }

        private static string Quoted(string s, int number, out int end)
        {
            char quote = s[0];
            StringBuilder sb = new StringBuilder();
            for (end = 1; end < s.Length; end++)
            {
                if (s[end] != quote) { sb.Append(s[end]); continue; }
                if (quote == '\'' && end + 1 < s.Length && s[end + 1] == quote) { sb.Append(quote); end++; continue; }
                end++;
                return sb.ToString();
            }
            throw Bad(number, "the closing quote is missing");
        }

        private static string WithoutComment(string line)
        {
            char quote = '\0', before = '\0';
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                bool gap = i == 0 || char.IsWhiteSpace(line[i - 1]);
                if (quote != '\0')
                {
                    if (c != quote) { continue; }
                    if (c == '\'' && i + 1 < line.Length && line[i + 1] == c) { i++; continue; }
                    quote = '\0';
                }
                else if (c == '#' && gap) { return line.Substring(0, i); }
                else if ((c == '\'' || c == '"') && gap && (before == '\0' || before == ':' || before == '-')) { quote = c; }
                if (!char.IsWhiteSpace(c)) { before = c; }
            }
            return line;
        }
    }
}
