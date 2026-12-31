// Spirit Island Korean translation core (engine-independent; netstandard2.0 compatible).
// Loads a runtime translation file and translates English display strings produced by the game
// (input of TextHelper.ReplaceTemplates) into Korean.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SpiritIslandKo
{
    public sealed class Part
    {
        public string Lit; public string Slot; public bool Raw; // Raw: slot inside an icon token {...} or a tag <...> -> never translated
        public bool InBrace;   // slot inside an icon token {...}: its value is (part of) an icon name, without braces
        public override string ToString() => Lit ?? ("⟦" + Slot + "⟧");
    }

    public sealed class Pattern
    {
        public readonly List<Part> Parts = new List<Part>();
        public readonly string Source;
        static readonly Regex SlotRx = new Regex("⟦([^⟦⟧]+)⟧");
        public Pattern(string s)
        {
            Source = s; int i = 0;
            foreach (Match m in SlotRx.Matches(s))
            {
                if (m.Index > i) Parts.Add(new Part { Lit = s.Substring(i, m.Index - i) });
                Parts.Add(new Part { Slot = m.Groups[1].Value });
                i = m.Index + m.Length;
            }
            if (i < s.Length) Parts.Add(new Part { Lit = s.Substring(i) });
            // A slot written inside an icon token {...} or a rich-text tag <...> builds a sprite or markup name
            // ({⟦LandType⟧Right}, <sprite name=⟦ElementType⟧>, {RangeArrow⟦N⟧}): its value is kept as it is.
            int brace = 0; bool tag = false;
            foreach (var part in Parts)
            {
                if (part.Slot != null) { part.Raw = brace > 0 || tag; part.InBrace = brace > 0; continue; }
                var lit = part.Lit;
                for (int k = 0; k < lit.Length; k++)
                {
                    char ch = lit[k];
                    if (ch == '{') brace++;
                    else if (ch == '}') { if (brace > 0) brace--; }
                    else if (ch == '<') { if (k + 1 >= lit.Length || char.IsLetter(lit[k + 1]) || lit[k + 1] == '/') tag = true; }
                    else if (ch == '>') tag = false;
                }
            }
        }
        public bool HasSlots => Parts.Any(p => p.Slot != null);
    }

    public sealed class Alt { public Pattern En; public Pattern Ko; }

    public sealed class Domain
    {
        public string Name; public bool Free; public readonly List<Alt> Alts = new List<Alt>();
    }

    // ElemKo: Korean item pattern (null: the item pattern itself). SepKo: Korean words between the items (null: see JoinKo)
    public sealed class SlotMeta { public string Kind; public string Sep; public Pattern Elem; public Pattern ElemKo; public string SepKo; }

    public sealed class Template
    {
        public string Id; public Pattern En; public Pattern Ko;
        public readonly Dictionary<string, Domain> Locals = new Dictionary<string, Domain>();
        public readonly Dictionary<string, SlotMeta> Slots = new Dictionary<string, SlotMeta>();
        internal Regex Rx; internal List<string> GroupSlots; internal string Anchor; internal int LiteralLength;
        public bool StrictOnly;   // only in the first pass (free slots must hold a name or a translatable text)
        public bool MultiLine;    // its English has a line break (otherwise a free slot may not take one in the first pass)
        public bool Status;       // 'status' flag: for TranslateStatus alone
        public bool ForceMultiLine;   // 'multi' flag: a one-line pattern whose free slot takes a whole multi-line title ('x⟦N⟧: ⟦$text⟧')
        internal bool TakesLines;     // it fits a text of several lines without taking them into a free slot
    }

    public sealed class Translator
    {
        readonly Dictionary<string, string> exact = new Dictionary<string, string>();
        readonly Dictionary<string, string> savedExact = new Dictionary<string, string>();   // SX: text saved in scene / prefab labels
        readonly Dictionary<string, List<KeyValuePair<string, string>>> savedAt = new Dictionary<string, List<KeyValuePair<string, string>>>();   // SXP: saved text -> (scene object, Korean under it)
        readonly Dictionary<string, string> noBullets = new Dictionary<string, string>();    // exact lines without their bullet marks
        readonly Dictionary<string, Domain> globals = new Dictionary<string, Domain>();
        readonly Dictionary<string, SlotMeta> globalSlots = new Dictionary<string, SlotMeta>();
        readonly Dictionary<string, string> names = new Dictionary<string, string>();   // card / spirit / board titles
        readonly Dictionary<string, string> tokenReading = new Dictionary<string, string>(); // {Dahan} -> 다한
        readonly Dictionary<string, string> tokenWord = new Dictionary<string, string>();    // an icon's word where text has no icons, if it is not the reading: {Slow} -> 느린
        readonly List<string> pieceWords = new List<string>();   // CNT: pieces that have a name instead of an icon (도둑)
        readonly Dictionary<string, KeyValuePair<string, string>> achievements = new Dictionary<string, KeyValuePair<string, string>>();   // id -> title, description
        readonly List<Template> templates = new List<Template>();
        readonly Dictionary<string, string> cache = new Dictionary<string, string>();
        readonly Dictionary<string, Regex> rxCache = new Dictionary<string, Regex>();
        // remembered results; a long game with counters and player names must not fill the memory with them
        const int CacheLimit = 20000;
        static void Keep(Dictionary<string, string> results, string text, string ko) { if (results.Count >= CacheLimit) results.Clear(); results[text] = ko; }
        public int TemplateCount => templates.Count; public int ExactCount => exact.Count; public int SavedCount => savedExact.Count;
        public Action<string> OnMiss;
        /// <summary>The Korean title and description of an achievement; their English comes from Steam.</summary>
        public bool TryAchievement(string id, out string title, out string description)
        {
            var found = achievements.TryGetValue(id ?? "", out var ko);
            title = ko.Key; description = ko.Value; return found;
        }

        // ---------------- loading ----------------
        static string Unesc(string s) => s.Replace("\\t", "\t").Replace("\\n", "\n").Replace("\\\\", "\\");

        public void Load(string path) => LoadLines(File.ReadAllLines(path, Encoding.UTF8));

        public void LoadLines(IEnumerable<string> lines)
        {
            Domain curDomain = null; Template curT = null;
            foreach (var raw in lines)
            {
                if (raw.Length == 0 || raw[0] == '#') continue;
                var f = raw.Split('\t').Select(Unesc).ToArray();
                switch (f[0])
                {
                    case "X": exact[f[1]] = f[2]; break;
                    case "SX": savedExact[f[1]] = f[2]; break;
                    case "SXP":
                        if (!savedAt.TryGetValue(f[2], out var places)) savedAt[f[2]] = places = new List<KeyValuePair<string, string>>();
                        places.Add(new KeyValuePair<string, string>(f[1], f[3]));
                        break;
                    case "NAME": names[f[1]] = f[2]; break;
                    case "G": globalSlots[f[1]] = new SlotMeta { Kind = f[2], Sep = f[3], Elem = new Pattern(f[4]), ElemKo = f.Length > 5 ? new Pattern(f[5]) : null, SepKo = f.Length > 6 ? f[6] : null }; break;
                    case "TOK": tokenReading[f[1]] = f[2]; if (f.Length > 3) tokenWord[f[1]] = f[3]; break;
                    case "CNT": pieceWords.Add(f[1]); break;
                    case "SHORT": shortNames[f[1]] = f[2]; break;
                    case "ACH": achievements[f[1]] = new KeyValuePair<string, string>(f[2], f[3]); break;
                    case "D": curDomain = new Domain { Name = f[1] }; globals[f[1]] = curDomain; curT = null; break;
                    case "DF": curDomain = new Domain { Name = f[1], Free = true }; globals[f[1]] = curDomain; curT = null; break;
                    case "A": curDomain.Alts.Add(new Alt { En = new Pattern(f[1]), Ko = new Pattern(f[2]) }); break;
                    case "T":
                        {
                            var flags = f.Length > 2 ? f[2].Split(',') : new string[0];   // 'strict', 'multi', 'status'
                            curT = new Template { Id = f[1], StrictOnly = flags.Contains("strict"), ForceMultiLine = flags.Contains("multi"), Status = flags.Contains("status") };
                            templates.Add(curT); curDomain = null; break;
                        }
                    case "E": curT.En = new Pattern(f[1]); curT.MultiLine = curT.ForceMultiLine || f[1].IndexOf('\n') >= 0; break;
                    case "K": curT.Ko = new Pattern(f[1]); break;
                    case "L":
                        if (!curT.Locals.TryGetValue(f[1], out var d)) curT.Locals[f[1]] = d = new Domain { Name = f[1] };
                        d.Alts.Add(new Alt { En = new Pattern(f[2]), Ko = new Pattern(f[3]) });
                        break;
                    case "S": curT.Slots[f[1]] = new SlotMeta { Kind = f[2], Sep = f.Length > 3 ? f[3] : null, Elem = f.Length > 4 ? new Pattern(f[4]) : null }; break;
                }
            }
            // the event panel shows a choice's text without its bullet marks (EventSectionView). A table of its own: a status
            // effect can read the same in English and have a pattern, which goes first when the text stands alone
            foreach (var kv in exact.Where(kv => kv.Key.IndexOf("{Bullet}", StringComparison.Ordinal) >= 0 || kv.Key.IndexOf("{EndBullet}", StringComparison.Ordinal) >= 0))
                noBullets[kv.Key.Replace("{Bullet}", "").Replace("{EndBullet}", "")] = kv.Value.Replace("{Bullet}", "").Replace("{EndBullet}", "");
            foreach (var t in templates.Where(t => t.Rx == null && t.Ko != null))
            {
                if (!t.En.HasSlots) { (t.Status ? statusExact : exact)[t.En.Source] = t.Ko.Source; continue; }
                t.GroupSlots = new List<string>();
                var rx = RegexFor(t.En, t, t.GroupSlots); t.TakesLines = t.MultiLine || rx.IndexOf("\\n", StringComparison.Ordinal) >= 0;
                t.Rx = Limited(rx, RegexOptions.CultureInvariant);   // \z: "$" would also match before a final '\n' and drop it
                var lits = t.En.Parts.Where(p => p.Lit != null).Select(p => p.Lit).ToList();
                t.Anchor = lits.OrderByDescending(l => l.Length).FirstOrDefault() ?? "";
                t.LiteralLength = lits.Sum(l => l.Length);
            }
            templates.RemoveAll(t => t.Rx == null);
            // most specific first: more fixed text means fewer ways to match by accident. Templates with as much fixed
            // text keep the order of the runtime file (a stable sort: List.Sort is not, and its order for ties can
            // differ between .NET and the game's Mono)
            var sorted = templates.Select((t, i) => new { t, i }).OrderByDescending(x => x.t.LiteralLength).ThenBy(x => x.i).Select(x => x.t).ToList();
            templates.Clear(); templates.AddRange(sorted.Where(t => !t.Status)); statusTemplates.AddRange(sorted.Where(t => t.Status));
        }

        // ---------------- regex construction ----------------
        Domain FindDomain(string slot, Template scope)
        {
            if (scope != null && scope.Locals.TryGetValue(slot, out var d)) return d;
            return globals.TryGetValue(slot, out d) ? d : null;
        }

        SlotMeta Meta(string slot, Template scope)
        {
            if (scope != null && scope.Slots.TryGetValue(slot, out var m)) return m;
            if (globalSlots.TryGetValue(slot, out m)) return m;
            if (slot == "N") return new SlotMeta { Kind = "number" };
            if (slot.StartsWith("free:", StringComparison.Ordinal)) return new SlotMeta { Kind = "free" };
            if (slot.StartsWith("known:", StringComparison.Ordinal)) return new SlotMeta { Kind = "known" };
            if (slot.StartsWith("List<", StringComparison.Ordinal)) return new SlotMeta { Kind = "list", Sep = ", ", Elem = new Pattern("⟦" + slot.Substring(5, slot.Length - 6) + "⟧") };
            var fd = FindDomain(slot, scope);
            if (fd != null) return new SlotMeta { Kind = fd.Free ? "free" : "domain" };
            return new SlotMeta { Kind = "free" };
        }

        // A slot in an item of a list: the regexes of what the item has before and after it, of the list's separator, and of
        // what any item can begin with if there are items of several kinds (null: there is one kind)
        sealed class InItem
        {
            public string Before = "", After = "", Sep; public List<string> Begin;
            public string Next => After + Sep + (Begin == null ? Before : "(?:" + string.Join("|", Begin) + ")");   // the end of this item and the beginning of the next one
        }
        const string AnyText = "(?:.+?)", AnyIcon = "(?:[^{}]+?)", ItemHead = "(?:.(?:(?!", ItemTail = ").)*?)";   // free text, also the name of an icon; in an item of a list it is Head + what it must not run over + Tail

        // forceGroup / forceAlt: the group with that number may only take that one alternative of its domain
        // item: the pattern is an item of a list, or part of one
        string RegexFor(Pattern p, Template scope, List<string> groups, int depth = 0, int forceGroup = -1, Alt forceAlt = null, InItem item = null)
        {
            if (depth > 12) return "(?:.*?)";
            var sb = new StringBuilder();
            for (int i = 0; i < p.Parts.Count; i++)
            {
                var part = p.Parts[i];
                if (part.Lit != null) { sb.Append(Regex.Escape(part.Lit)); continue; }
                string inner;
                if (groups != null && groups.Count == forceGroup && rxActive.Add(part.Slot))
                {
                    try { inner = InPlace(part, "(?:" + RegexFor(forceAlt.En, scope, null, depth + 1) + ")"); }
                    finally { rxActive.Remove(part.Slot); }
                }
                else inner = PartRegex(part, scope, depth);
                if (item != null && (inner.IndexOf(AnyText, StringComparison.Ordinal) >= 0 || !part.InBrace && inner.IndexOf(AnyIcon, StringComparison.Ordinal) >= 0))
                    inner = SlotRegex(part.Slot, scope, depth, new InItem
                    {
                        Before = item.Before + string.Concat(p.Parts.Take(i).Select(x => PartRegex(x, scope, depth))),
                        After = string.Concat(p.Parts.Skip(i + 1).Select(x => PartRegex(x, scope, depth))) + item.After, Sep = item.Sep, Begin = item.Begin
                    });
                if (groups != null) { sb.Append("(?<g" + groups.Count + ">" + inner + ")"); groups.Add(part.Slot); }
                else sb.Append(inner);
            }
            return sb.ToString();
        }

        string PartRegex(Part part, Template scope, int depth) => part.Lit != null ? Regex.Escape(part.Lit) : InPlace(part, SlotRegex(part.Slot, scope, depth));

        // a slot inside an icon token names the icon ('Add {⟦PieceTypeGroup.GetPieceTypeString⟧}'): its value
        // can't reach past the token's braces ('Add {Presence} to a land with {Dahan}' is no such icon)
        static string InPlace(Part part, string inner) =>
            part.InBrace ? inner.Replace(AnyText, AnyIcon).Replace("(?:.*?)", "(?:[^{}]*?)").Replace(ItemHead, "(?:[^{}](?:(?!").Replace(ItemTail, ")[^{}])*?)") : inner;

        readonly HashSet<string> rxActive = new HashSet<string>();
        string SlotRegex(string slot, Template scope, int depth, InItem item = null)
        {
            if (!rxActive.Add(slot)) return AnyText;   // a domain that contains itself
            try { return SlotRegexCore(slot, scope, depth, item); }
            finally { rxActive.Remove(slot); }
        }
        string SlotRegexCore(string slot, Template scope, int depth, InItem item)
        {
            var meta = Meta(slot, scope);
            switch (meta.Kind)
            {
                case "number": return "(?:[-+]?\\d+)";
                case "list":
                {
                    var e = "(?:" + ItemRegex(meta, scope, depth + 1) + ")";
                    return "(?:" + e + "(?:" + SepRegex(meta.Sep) + e + ")*)";
                }
                case "domain":
                {
                    var d = FindDomain(slot, scope);
                    if (d.Alts.Count == 0) return "(?!)";
                    var alts = d.Alts.Select(a => new { a.En, Rx = RegexFor(a.En, scope, null, depth + 1) }).GroupBy(x => x.Rx).Select(g => g.First()).OrderByDescending(x => x.Rx.Length).ToList();
                    return "(?:" + string.Join("|", item == null ? alts.Select(x => x.Rx) : Kinds(alts.Select(x => x.En).ToList(), scope, depth + 1, item)) + ")";
                }
                default: return item == null ? AnyText : ItemHead + item.Next + ItemTail;
            }
        }

        // An item with free text ('<b>TITLE</b>') could also hold the separator and the items behind it, so there were 2^n ways to
        // read a list of n of them, and a pattern that does not fit in the end went through them all: with every item the time
        // doubled. The story of a game has a line with sixty titles when a deck of power cards is shuffled again, and the game
        // stood still. So a free text ends where another item like its own can begin. This finds what was found before: whatever
        // can follow after the longer item can also follow after the item that begins there, and that was tried first.
        string ItemRegex(SlotMeta list, Template scope, int depth) => RegexFor(list.Elem, scope, null, depth, item: new InItem { Sep = SepRegex(list.Sep) });

        // Items of several kinds ('1 {Dahan}, <b>SPIRIT's</b> {Presence} and 1 Flame Marker') double the ways as well, so a free text
        // ends where an item of any kind can begin, and what one kind takes for a whole item is not read once more as another kind.
        IEnumerable<string> Kinds(List<Pattern> kinds, Template scope, int depth, InItem item)
        {
            var begin = kinds.Select(k => Beginnings(k.Parts, scope, depth).Select(b => item.Before + b).ToList()).ToList();
            var all = begin.SelectMany(b => b).Concat(item.Begin ?? new List<string>()).Distinct().ToList();
            all.RemoveAll(b => all.Any(o => o.Length < b.Length && b.StartsWith(o, StringComparison.Ordinal)));
            var at = new InItem { Before = item.Before, After = item.After, Sep = item.Sep, Begin = all.Count > 1 ? all : null };
            var ways = kinds.Select(k => RegexFor(k, scope, null, depth, item: at)).ToList();
            for (int i = 0; i < ways.Count; i++)
            {
                if (ways[i].IndexOf(AnyIcon, StringComparison.Ordinal) < 0 && ways[i].IndexOf(ItemHead, StringComparison.Ordinal) < 0) { yield return ways[i]; continue; }
                var same = string.Join("|", Enumerable.Range(0, i).Where(k => begin[k].Any(a => begin[i].Any(b => a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal)))).Select(k => ways[k]));
                yield return (same == "" || same.Length > 1000 ? "" : "(?!(?:" + same + ")" + item.After + item.Sep + "(?:" + string.Join("|", all) + "))") + ways[i];
            }
        }

        // what a text of this pattern can begin with: the regexes of the fixed text in front of its first free text
        List<string> Beginnings(List<Part> parts, Template scope, int depth, string before = "")
        {
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i]; var meta = part.Lit != null ? null : Meta(part.Slot, scope);
                if (meta == null || meta.Kind == "number") { before += PartRegex(part, scope, depth); continue; }
                var into = meta.Kind == "domain" ? FindDomain(part.Slot, scope).Alts.Select(a => a.En).ToList() : meta.Kind == "list" ? new List<Pattern> { meta.Elem } : null;
                if (into == null || into.Count > 16 || depth > 12 || !rxActive.Add(part.Slot)) return new List<string> { before };
                try
                {
                    var l = into.SelectMany(x => Beginnings(x.Parts, scope, depth + 1, before)).ToList();
                    if (into.Any(x => Regex.IsMatch("", "^" + RegexFor(x, scope, null, depth + 1) + "\\z"))) l.AddRange(Beginnings(parts.Skip(i + 1).ToList(), scope, depth, before));
                    return l.Distinct().ToList();
                }
                finally { rxActive.Remove(part.Slot); }
            }
            return before == "" ? new List<string>() : new List<string> { before };   // no text at all is no item
        }

        static string SepRegex(string sep)
        {
            switch (sep)
            {
                case "or": return "(?:,? or |, )";
                case "and": return "(?:,? and |, )";
                case "and/or": return "(?:,? and/or |, )";
                default: return Regex.Escape(sep ?? ", ");
            }
        }

        // No text may stop the game. A pattern can need more time for a text that it almost fits than anybody waits, so a match
        // that takes too long is none. It gets a second try, as the computer may have been busy with something else. After a few
        // such patterns the text in hand is given up: what was not translated by then stays in English.
        static readonly TimeSpan MatchLimit = TimeSpan.FromMilliseconds(250);
        const int SlowLimit = 3;
        readonly List<KeyValuePair<Regex, string>> slow = new List<KeyValuePair<Regex, string>>();   // the text in hand: patterns that took too long, and for what
        bool GivenUp => slow.Count >= SlowLimit;
        public Action<string> OnSlow;   // gets the text, or the part of it, that a pattern took too long for
        static Regex Limited(string whole, RegexOptions options = RegexOptions.None) => new Regex("^" + whole + "\\z", RegexOptions.Singleline | options, MatchLimit);
        Match Fit(Regex rx, string text)
        {
            foreach (var s in slow) if (s.Key == rx && s.Value == text) return Match.Empty;
            for (int tries = 0; tries < 2 && !GivenUp; tries++)
                try { return rx.Match(text); }
                catch (RegexMatchTimeoutException) { }
            if (!GivenUp) { slow.Add(new KeyValuePair<Regex, string>(rx, text)); OnSlow?.Invoke(text); }
            return Match.Empty;
        }

        Regex Anchored(Pattern p, Template scope, List<string> groups)
        {
            var key = (scope?.Id ?? "") + "\u0001" + p.Source;
            if (rxCache.TryGetValue(key, out var r)) { RegexFor(p, scope, groups); return r; }
            r = Limited(RegexFor(p, scope, groups));
            rxCache[key] = r; return r;
        }

        // ---------------- translation ----------------
        // On Windows the game's AppendLine, Environment.NewLine and {BR} write '\r\n'; the runtime file has '\n'.
        static bool HasCrLf(string s) => s != null && s.IndexOf("\r\n", StringComparison.Ordinal) >= 0;
        static string WithCrLf(string text, Func<string, string> translate)
        {
            var plain = text.Replace("\r\n", "\n"); var ko = translate(plain);
            return ko == plain ? text : ko.Replace("\n", "\r\n");
        }

        // Text saved in a scene or prefab label (what the label shows before any code sets it: help pages, button
        // names). Its own table comes first, so a word the code uses with another meaning keeps its own Korean there
        // ('Discard' is a verb on a button but the discard pile on a deck panel); otherwise as any other text.
        // under: tells whether the label sits under the scene object of a given name. A few saved words mean different
        // things on two labels ('Spirits' is a tab of the card gallery and the head of a column of numbers in a help table).
        public string TranslateSaved(string text, Func<string, bool> under = null)
        {
            if (string.IsNullOrEmpty(text)) return text;
            if (HasCrLf(text)) return WithCrLf(text, t => TranslateSaved(t, under));
            if (under != null && savedAt.TryGetValue(text, out var places))
                foreach (var p in places) if (under(p.Key)) return Particles.Resolve(DropMarks(p.Value), tokenReading);
            return SavedLine(text) ?? TranslateShown(text);
        }

        string SavedLine(string text)
        {
            if (savedExact.TryGetValue(text, out var ko) ||
                (text.IndexOf('\r') >= 0 && savedExact.TryGetValue(text.Replace("\r", ""), out ko)))   // see TranslateWhole
                return Particles.Resolve(DropMarks(ko), tokenReading);
            return null;
        }

        // Text on its way to the screen: what the game hands to its icon step or puts into a label. That is English,
        // or Korean that was translated before (a help page whose saved text was replaced when its label was enabled),
        // or a mix. Code often runs the pieces of a label through the icon step one by one and puts plain English next
        // to them: a spirit panel writes '<nobr><b><i>' + RULE TITLE + '</i></b></nobr>' above each rule body that is
        // Korean by then. In a mix only the lines that still hold English words are looked up.
        readonly Dictionary<string, string> shownCache = new Dictionary<string, string>();
        public string TranslateShown(string text)
        {
            if (string.IsNullOrEmpty(text) || !HasWords(text)) return text;
            if (HasCrLf(text)) return WithCrLf(text, TranslateShown);
            if (shownCache.TryGetValue(text, out var hit)) return hit;
            string r; slow.Clear(); inside++;
            try
            {
                if (HasHangul(text)) r = TranslateMixed(text);
                else if (exact.ContainsKey(text)) r = Translate(text);
                else r = SavedLine(text) ?? Translate(text);   // a label's saved text put back by code before the label was enabled
                if (HasWords(r)) r = TranslatePieces(r, 0);
            }
            finally { inside--; }
            Keep(shownCache, text, r); return r;
        }

        // ---------------- labels put together from pieces ----------------
        // Much of a card or panel is pieces that each have a line of their own in the runtime file: '<b>' + TITLE +
        // ':</b> ' + BODY on an adversary card, an event's or a scenario's heading in capitals, a name inside color and
        // size tags, '(' + a card's title + ')'. Such a label is no text of its own, so no line or pattern fits it as a
        // whole. A line is taken apart when all of its pieces are known (before the loose second pass, where a pattern
        // with a free slot could swallow half of it), and once more at the end, piece by piece, if it still holds English.
        string TranslatePieces(string text, int depth)
        {
            var lines = text.Split('\n'); bool any = false;
            for (int i = 0; i < lines.Length; i++)
            {
                var ko = Pieces(lines[i], depth, false);
                if (ko == null || ko == lines[i]) continue;
                lines[i] = ko; any = true;
            }
            return any ? string.Join("\n", lines) : text;
        }

        // markup at the start ('^') or at the end ('$') of a line: a tag, an icon token, space, a bracket; at the end
        // also the small number a button gets when it can be used again ('<sup>2</sup>')
        static readonly Regex HeadMarkup = new Regex("\\G(?:<[^<>]*>|\\{[^{}]*\\}|\\s+|\\()", RegexOptions.CultureInvariant);
        static readonly Regex TailMarkup = new Regex("(?:<sup>\\d+</sup>|<[^<>]*>|\\{[^{}]*\\}|\\s+|\\))\\z", RegexOptions.CultureInvariant);
        // '<b>Title:</b> text'
        static readonly Regex Heading = new Regex("^(?<p>(?:<[^<>]*>|\\s)*)(?<t>[^<>]+?)(?<s>\\s*:\\s*(?:</[^<>]*>)+)(?<r>.*)\\z", RegexOptions.Singleline | RegexOptions.CultureInvariant);

        // Korean for a line made of known pieces. whole: null unless every piece is known; otherwise null if none is
        string Pieces(string line, int depth, bool whole)
        {
            if (depth > 4 || !HasWords(line)) return null;
            // one piece with markup around it; take off as little as possible
            var from = new List<int> { 0 }; var to = new List<int> { line.Length };
            for (var m = HeadMarkup.Match(line, 0); m.Success && from.Count < 12; m = HeadMarkup.Match(line, m.Index + m.Length)) from.Add(m.Index + m.Length);
            for (var m = TailMarkup.Match(line); m.Success && m.Index > from[from.Count - 1] && to.Count < 12; m = TailMarkup.Match(line.Substring(0, m.Index))) to.Add(m.Index);
            for (int off = 0; off <= from.Count + to.Count - 2; off++)
                for (int h = Math.Max(0, off - to.Count + 1); h <= Math.Min(off, from.Count - 1); h++)
                {
                    int a = from[h], b = to[off - h];
                    var ko = b > a ? Known(line.Substring(a, b - a)) : null;
                    if (ko != null) return line.Substring(0, a) + ko + line.Substring(b);
                }
            // a heading and the text after it
            var hm = Heading.Match(line);
            if (hm.Success)
            {
                string title = hm.Groups["t"].Value, rest = hm.Groups["r"].Value;
                string koTitle = Known(title), koRest = Rest(rest, depth, whole);
                if (whole ? koTitle != null && koRest != null : koTitle != null || koRest != null)
                    return hm.Groups["p"].Value + (koTitle ?? title) + hm.Groups["s"].Value + (koRest ?? rest);
            }
            // texts side by side on one button ('Push / {Isolate}')
            if (line.IndexOf(" / ", StringComparison.Ordinal) > 0)
            {
                var parts = line.Split(new[] { " / " }, StringSplitOptions.None); bool any = false, all = true;
                for (int i = 0; i < parts.Length; i++)
                {
                    if (!HasWords(parts[i])) continue;
                    var ko = Pieces(parts[i], depth + 1, whole);
                    if (ko == null) all = false; else { parts[i] = ko; any = true; }
                }
                if (any && (all || !whole)) return string.Join(" / ", parts);
            }
            // text of a pattern with tags or a line break token in front of it ('{BR}' + text) or around it
            if (!HasHangul(line))
                for (int h = 1; h < from.Count; h++)
                {
                    if (line[from[h - 1]] == '(' || (line[from[h - 1]] == '{' && string.CompareOrdinal(line, from[h - 1], "{BR}", 0, 4) != 0)) break;
                    var ko = TranslateWhole(line.Substring(from[h]), false);
                    if (ko != null) return line.Substring(0, from[h]) + ko;
                    for (int t = 1; t < to.Count && line[to[t]] == '<'; t++)
                        if ((ko = TranslateWhole(line.Substring(from[h], to[t] - from[h]), false)) != null) return line.Substring(0, from[h]) + ko + line.Substring(to[t]);
                }
            return null;
        }

        // the text after a heading: as it is (some lines of the data start with a space), then without the space
        // between the two; null: not known (whole) or nothing of it known
        string Rest(string rest, int depth, bool whole)
        {
            if (!HasWords(rest)) return whole ? rest : null;
            int sp = 0; while (sp < rest.Length && char.IsWhiteSpace(rest[sp])) sp++;
            for (int at = 0; ; at = sp)
            {
                var part = rest.Substring(at); string ko = null;
                if (!HasHangul(part)) ko = TranslateWhole(part, false);
                if (ko == null) ko = Pieces(part, depth + 1, whole);
                if (ko == null && !whole && at == sp && !HasHangul(part)) ko = MatchTemplates(part, false);
                if (ko != null) return rest.Substring(0, at) + ko;
                if (at == sp) return null;
            }
        }

        // a heading in front of a text of several lines ('<b>Event:</b> Click a piece to assign damage\n(3 damage remaining).'):
        // its lines are no texts of their own, so what follows the heading is looked up as a whole; null: not known
        string Headed(string text)
        {
            var m = Heading.Match(text);
            if (!m.Success) return null;
            string rest = m.Groups["r"].Value; int sp = 0;
            while (sp < rest.Length && char.IsWhiteSpace(rest[sp])) sp++;
            if (rest.IndexOf('\n', sp) < 0) return null;
            string title = Known(m.Groups["t"].Value), ko = title == null ? null : TranslateWhole(rest.Substring(sp), false);
            return ko == null ? null : m.Groups["p"].Value + title + m.Groups["s"].Value + rest.Substring(0, sp) + ko;
        }

        // Korean of a text that is one line or name of the runtime file, also when the label shows it in capitals
        string Known(string s)
        {
            if (exact.TryGetValue(s, out var ko)) return Particles.Resolve(DropMarks(ko), tokenReading);
            if (names.TryGetValue(s, out ko)) return ko;
            return NoBullets(s) ?? (IsAllCaps(s) ? LowerName(s) : null);
        }

        string NoBullets(string s) => noBullets.TryGetValue(s, out var ko) ? Particles.Resolve(DropMarks(ko), tokenReading) : null;

        string TranslateMixed(string text)
        {
            if (text.IndexOf('\n') < 0) return TranslateMixedLine(text) ?? text;
            var lines = text.Split('\n'); bool any = false;
            for (int i = 0; i < lines.Length; i++)
            {
                if (!HasWords(lines[i])) continue;
                var ko = TranslateMixedLine(lines[i]);
                if (ko == null || ko == lines[i]) continue;
                lines[i] = ko; any = true;
            }
            if (any) return string.Join("\n", lines);
            return MatchTemplates(text, false) ?? text;   // a pattern of several lines around a piece that is Korean by now
        }

        // a line of a mixed text; null: no line of the runtime file fits. The markup the code writes in front of a
        // line ('<line-height=50%>\n</line-height>' + the next line) is no part of the line's own pattern.
        string TranslateMixedLine(string line)
        {
            var r = TranslateLine(line);
            for (int at = 0; r == null && at < line.Length && line[at] == '<';)
            {
                int end = line.IndexOf('>', at);
                if (end < 0 || end + 1 >= line.Length) break;
                at = end + 1;
                r = TranslateWhole(line.Substring(at), true);
                if (r != null) r = line.Substring(0, at) + r;
            }
            return r;
        }

        // a Latin letter outside <tags> and {icon tokens}
        public static bool HasWords(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '<' || c == '{')
                {
                    int end = s.IndexOf(c == '<' ? '>' : '}', i + 1);
                    if (end > 0) { i = end; continue; }
                }
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) return true;
            }
            return false;
        }
        public static bool HasHangul(string s) { foreach (var c in s) if (c >= '\uAC00' && c <= '\uD7A3') return true; return false; }

        int depthNow, inside;   // inside: a text is being translated by something other than Translate, which may ask Translate for parts of it
        public string Translate(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            if (HasCrLf(text)) return WithCrLf(text, Translate);
            if (cache.TryGetValue(text, out var hit)) return hit;
            if (depthNow > 10) return text;
            bool part = depthNow + inside > 0;
            if (!part) slow.Clear();
            depthNow++;
            string result = null;
            try
            {
                bool multi = text.IndexOf('\n') >= 0;
                result = multi ? TranslateWhole(text, false) ?? NoBullets(text) ?? Headed(text) : TranslateLine(text);
                if (result == null && multi)
                {
                    // text built line by line (AppendLine / ToRecursiveString(NewLine)): translate each line.
                    // This comes before the loose whole-text match, where a one-line pattern's free slot could
                    // swallow the line break and the next lines ('1 {Explorer} was pushed from <b>X.\n1 {Town}...').
                    var lines = text.Split('\n');
                    var outLines = new string[lines.Length]; bool any = false, all = true;
                    for (int i = 0; i < lines.Length; i++)
                    {
                        var line = lines[i];
                        // a line of an event choice comes before a status effect's pattern that reads the same
                        var ko = line.Trim().Length == 0 ? line : (exact.ContainsKey(line) ? null : NoBullets(line)) ?? TranslateLine(line);
                        if (ko == null) { all = false; ko = line; } else if (ko != line) any = true;
                        outLines[i] = ko;
                    }
                    if (all && any) result = string.Join("\n", outLines);
                    else
                    {
                        result = MatchTemplates(text, false, several: true);   // a pattern of several lines with a player name etc.
                        // one line that is not known leaves the others as they are. A pattern of one line would take all of them for a name:
                        // '1 {Town} was destroyed in <b>Sands F1</b>.\n1 Idol was destroyed in <b>Wetland F3</b>.'
                        if (result == null && any) result = string.Join("\n", outLines);
                        if (result == null) result = MatchTemplates(text, false);
                        if (result == null || !all) OnMiss?.Invoke(text);
                    }
                }
            }
            finally { depthNow--; }
            if (result == null) OnMiss?.Invoke(text);
            if (!part || !GivenUp) Keep(cache, text, result ?? text);   // not what was left out for lack of time: another text may hold this part, too
            return result ?? text;
        }

        // one line: a match whose slots all hold known text, then (for a text of its own, not a slot's value) a line
        // put together from known pieces, then a match whose free slots may hold anything
        string TranslateLine(string text)
        {
            var r = TranslateWhole(text, false);
            if (r == null && depthNow <= 1) r = Pieces(text, 0, true);
            return r ?? MatchTemplates(text, false);
        }

        string TranslateWhole(string text, bool loose)
        {
            if (exact.TryGetValue(text, out var ex)) return Particles.Resolve(DropMarks(ex), tokenReading);
            // text saved in scenes and prefabs sometimes holds a stray carriage return before a tag or a line break
            // ('</b>\r<color=#000000>\n'); the sheet keeps such text without it (TMP draws nothing for it there)
            if (text.IndexOf('\r') >= 0 && exact.TryGetValue(text.Replace("\r", ""), out ex)) return Particles.Resolve(DropMarks(ex), tokenReading);
            // A free slot (a title, a name) matches any text, so a template can match by swallowing words that
            // belong to another template's fixed text ('Click a board to select X's {Presence}...' read as a
            // piece named 'board to select X'). First look for a match whose free slots all hold a known name
            // or a translatable text; only if there is none, take the first match as before (player names etc.).
            return MatchTemplates(text, true) ?? (loose ? MatchTemplates(text, false) : null);
        }

        bool strictFree;
        readonly Dictionary<string, string> winner = new Dictionary<string, string>();
        // the template that translated a text (for tests); null for exact strings and misses
        public string WinnerOf(string text) => winner.TryGetValue(text, out var id) ? id : null;

        // several: only patterns of several lines. (In the first pass a free slot takes no line break, so there a text of several lines needs such a one)
        string MatchTemplates(string text, bool strict, List<Template> among = null, bool several = false)
        {
            var saved = strictFree; strictFree = strict; several = (several || strict) && text.IndexOf('\n') >= 0;
            var savedSplits = splitsLeft;
            try
            {
                foreach (var t in among ?? templates)
                {
                    if (!strict && t.StrictOnly || several && !t.TakesLines) continue;
                    if (t.Anchor.Length > 0 && text.IndexOf(t.Anchor, StringComparison.Ordinal) < 0) continue;
                    var m = Fit(t.Rx, text);
                    if (!m.Success) continue;
                    splitsLeft = 24;
                    var r = Render(t.Ko, t.En, m, t.GroupSlots, t);
                    if (r == null && strict) r = RenderOtherSplit(t.Ko, t.En, t, text, m, t.GroupSlots);
                    if (r != null) { Keep(winner, text, t.Id); return Particles.Resolve(DropMarks(r), tokenReading); }
                }
                return null;
            }
            finally { strictFree = saved; splitsLeft = savedSplits; }
        }

        // The regex keeps the first way it finds to share a text among a pattern's slots. In the first pass that
        // split fails when a free slot gets words that are no name: the article slot of '⟦$text⟧⟦$piece⟧'
        // ('', 'A ', 'a ') takes the 'A ' of "A Spread of Rampant Green's {Presence}" and leaves the spirit's
        // name without its first word. Then try the pattern again with one domain slot held to each of its other
        // alternatives (one slot at a time; splitsLeft caps the tries for one template of the text).
        int splitsLeft;
        string RenderOtherSplit(Pattern ko, Pattern en, Template scope, string text, Match first, List<string> groupSlots)
        {
            for (int i = 0; i < groupSlots.Count; i++)
            {
                if (Meta(groupSlots[i], scope).Kind != "domain") continue;
                var d = FindDomain(groupSlots[i], scope);
                if (d == null || d.Alts.Count < 2) continue;
                var had = first.Groups["g" + i].Value;
                var seen = new HashSet<string>();
                foreach (var a in d.Alts)
                {
                    var altRx = RegexFor(a.En, scope, null, 1);
                    if (!seen.Add(altRx)) continue;
                    if (Fit(Anchored(a.En, scope, new List<string>()), had).Success) continue;   // the split that failed
                    if (splitsLeft <= 0) return null;
                    splitsLeft--;
                    var key = (scope?.Id ?? "") + "\u0001" + en.Source + "\u0002" + i + "\u0002" + altRx;
                    if (!rxCache.TryGetValue(key, out var rx))
                        rxCache[key] = rx = Limited(RegexFor(en, scope, new List<string>(), 0, i, a), RegexOptions.CultureInvariant);
                    var m = Fit(rx, text);
                    if (!m.Success) continue;
                    var r = Render(ko, en, m, groupSlots, scope);
                    if (r != null) return r;
                }
            }
            return null;
        }

        public bool TryTranslate(string text, out string ko)
        {
            ko = Translate(text);
            return !ReferenceEquals(ko, text) && ko != text;
        }

        // ---------------- the status outside the game ----------------
        // The game tells Discord, and Steam's recording of the game, what the player is doing: 'In Game: England 3 / Blitz',
        // 'Solo, Stage II, Terror I ', 'River Surges in Sunlight (Haven)*, Thunderspeaker' ('*': a Spirit of this player). Such a
        // text is a row of known pieces with separators between them. Its own words are the 'status' lines of the runtime file;
        // nothing else uses those, so they change no text on the screen.
        readonly Dictionary<string, string> statusExact = new Dictionary<string, string>();
        readonly List<Template> statusTemplates = new List<Template>();
        readonly Dictionary<string, string> shortNames = new Dictionary<string, string>();   // a Spirit's title or short title -> its short name in Korean
        static readonly string[] StatusSeparators = { ": ", " - ", " versus ", " / ", ", and ", ", ", " and " }, StatusSeparatorsKo = { ": ", " - ", " vs ", " / ", ", ", ", ", ", " };
        readonly Dictionary<string, string> statusSeen = new Dictionary<string, string>();   // the parts of the text in hand looked at so far: a text with many separators splits in very many ways
        public string TranslateStatus(string text)
        {
            var s = text == null ? "" : text.Trim(); statusSeen.Clear(); slow.Clear(); inside++;
            try { return s.Length == 0 ? text : StatusRow(s, true) ?? StatusRow(s, false) ?? s; }
            finally { inside--; }
        }

        // bytes: the room for the text in UTF-8. If the names of a game's Spirits do not fit, they get shorter (the game does
        // the same with its English); any other text is cut.
        public string TranslateStatus(string text, int bytes)
        {
            var ko = TranslateStatus(text);
            if (string.IsNullOrEmpty(ko) || Bytes(ko) <= bytes) return ko;
            var spirits = text.Trim().Split(new[] { ", " }, StringSplitOptions.None);
            foreach (var aspects in new[] { true, false })
            {
                var row = spirits.Select(s => ShortSpirit(s, aspects)).ToList();
                if (row.Any(name => name == null)) break;
                ko = string.Join(", ", row);
                if (Bytes(ko) <= bytes) return ko;
            }
            int end = ko.Length;
            while (end > 0 && Bytes(ko.Substring(0, end)) + 3 > bytes) end--;
            return ko.Substring(0, end).TrimEnd(' ', ',') + "…";
        }
        static int Bytes(string s) => s.Sum(c => c < 0x80 ? 1 : c < 0x800 ? 2 : 3);

        // 'Lightning's Swift Strike (Wind)*' -> '번개 (바람)*'; null: no Spirit
        string ShortSpirit(string s, bool aspects)
        {
            var mine = s.EndsWith("*", StringComparison.Ordinal) ? "*" : ""; s = s.Substring(0, s.Length - mine.Length);
            int at = s.EndsWith(")", StringComparison.Ordinal) ? s.LastIndexOf('(') : -1;
            var title = at > 1 ? s.Substring(0, at - 1) : s;
            if (!shortNames.TryGetValue(title, out var name)) return null;
            var aspect = at > 1 && aspects ? StatusPiece(s) : null;   // behind the full name
            return name + (aspect == null ? "" : aspect.Substring(aspect.LastIndexOf('(') - 1)) + mine;
        }

        // whole: null unless every piece is known; otherwise what is not known stays as it is, null if nothing is known
        string StatusRow(string s, bool whole)
        {
            var key = (whole ? "+" : "-") + s;
            if (statusSeen.TryGetValue(key, out var ko)) return ko;
            ko = StatusPiece(s);
            for (int i = 0; ko == null && i < StatusSeparators.Length; i++)
            {
                var sep = StatusSeparators[i];
                for (int at = s.IndexOf(sep, StringComparison.Ordinal); ko == null && at > 0; at = s.IndexOf(sep, at + 1, StringComparison.Ordinal))
                {
                    string left = s.Substring(0, at), right = s.Substring(at + sep.Length), koLeft = StatusRow(left, whole);
                    var koRight = koLeft == null && whole ? null : StatusRow(right, whole);
                    if (whole ? koRight != null : koLeft != null || koRight != null) ko = (koLeft ?? left) + StatusSeparatorsKo[i] + (koRight ?? right);
                }
            }
            return statusSeen[key] = ko;
        }

        string StatusPiece(string s)
        {
            if (s.EndsWith("*", StringComparison.Ordinal)) { var spirit = StatusPiece(s.Substring(0, s.Length - 1)); return spirit == null ? null : spirit + "*"; }
            if (statusExact.TryGetValue(s, out var ko) || names.TryGetValue(s, out ko)) return ko;
            return Known(s) ?? MatchTemplates(s, true, statusTemplates);
        }

        // ---------------- icons as words ----------------
        // The story of a game is copied to the clipboard without icons: the game takes the braces off '{Explorer}', which
        // leaves the icon's English name. SpellIcons puts its Korean word there. The number of a piece goes behind the word, and
        // the particle after it follows the number: '1 {Town}을' -> '마을 1개를'. Fear is an amount, like Energy and
        // Damage: '2 {Fear}를' -> '2 공포를'.
        static readonly Regex Icon = new Regex("\\{[^{}/]+\\}", RegexOptions.CultureInvariant);
        Regex counted;
        public string SpellIcons(string ko)
        {
            if (string.IsNullOrEmpty(ko)) return ko;
            if (counted == null)
            {
                var piece = "(?:" + Icon + string.Join("", pieceWords.OrderByDescending(w => w.Length).Select(w => "|" + Regex.Escape(w))) + ")";
                counted = new Regex("(?<![\\w#+~/-])(?<n>\\d+(?:~\\d+)?) (?<w>" + piece + "(?:/" + piece + ")*)(?<t>(?:</[^<>]*>)*)(?<p>으로|이나|이라|이랑|이면|[이을은과](?![가-힣]))?", RegexOptions.CultureInvariant);
            }
            ko = counted.Replace(ko, m =>
            {
                var words = m.Groups["w"].Value;
                foreach (Match i in Icon.Matches(words)) if (i.Value == "{Fear}" || Word(i.Value) == null) return m.Value;
                return words + " " + m.Groups["n"].Value + "개" + m.Groups["t"].Value + AfterCount(m.Groups["p"].Value);
            });
            return Icon.Replace(ko, m => Word(m.Value) ?? m.Value);
        }
        string Word(string icon) => tokenWord.TryGetValue(icon, out var w) || tokenReading.TryGetValue(icon, out w) ? w : null;
        static string AfterCount(string particle)
        {
            switch (particle)
            {
                case "이": return "가";
                case "을": return "를";
                case "은": return "는";
                case "과": return "와";
                default: return particle.Length > 1 ? particle.Substring(1) : "";   // 으로, 이나, 이라, 이랑, 이면
            }
        }

        // Tails. Korean often needs a piece of a slot's text somewhere else in the sentence than the slot itself
        // (English 'Click X to destroy it (3 left)' -> '파괴할 X를 누르세요 (3개 남음)': the verb comes before X and
        // the aside goes last). A Korean text marks such a piece with TailMark k: everything from the mark to the
        // next mark (or the end) is cut out and moved to TailSpot k of the pattern that contains the slot. A spot
        // may hold default text, used when no tail of its kind arrives: SpotStart k + default + SpotEnd.
        // A tail with no spot in its pattern travels up to the next pattern; at the top it stays at the end.
        public const int TailKinds = 2;
        public static char TailMark(int k) => (char)(0xE000 + 2 * (k - 1));   // k = 1..TailKinds
        public static char SpotStart(int k) => (char)(0xE001 + 2 * (k - 1));
        public const char SpotEnd = '\uE00F';
        static int MarkKind(char c) { int d = c - 0xE000; return d >= 0 && d < 2 * TailKinds && d % 2 == 0 ? d / 2 + 1 : 0; }

        // split a rendered value into its inline head and its tails by kind
        static string SplitTails(string v, StringBuilder[] tails)
        {
            int first = -1;
            for (int i = 0; i < v.Length; i++) if (MarkKind(v[i]) > 0) { first = i; break; }
            if (first < 0) return v;
            int kind = 0; var cur = new StringBuilder();
            for (int i = first; i < v.Length; i++)
            {
                int k = MarkKind(v[i]);
                if (k > 0) { if (kind > 0) tails[kind].Append(cur); cur.Clear(); kind = k; continue; }
                cur.Append(v[i]);
            }
            if (kind > 0) tails[kind].Append(cur);
            return v.Substring(0, first);
        }

        // put each kind's tails into that kind's spot (or its default text); tails without a spot go up as marks
        static string PlaceTails(string s, StringBuilder[] tails)
        {
            if (s.IndexOf(SpotEnd) < 0 && tails.All(t => t == null || t.Length == 0)) return s;
            var up = new StringBuilder();
            for (int k = 1; k <= TailKinds; k++)
            {
                int at = s.IndexOf(SpotStart(k));
                string tail = tails[k]?.ToString() ?? "";
                if (at >= 0)
                {
                    int end = s.IndexOf(SpotEnd, at);
                    string dflt = end > at ? s.Substring(at + 1, end - at - 1) : "";
                    s = s.Substring(0, at) + (tail.Length > 0 ? tail : dflt) + (end > at ? s.Substring(end + 1) : s.Substring(at + 1));
                }
                else if (tail.Length > 0) up.Append(TailMark(k)).Append(tail);
            }
            return s + up;
        }

        // top level: no pattern is left to take the tails, so they stay where they are (at the end)
        public static string DropMarks(string s)
        {
            if (s == null) return null;
            bool any = false;
            foreach (var c in s) if (MarkKind(c) > 0 || c == SpotEnd || (c >= 0xE000 && c <= 0xE00F)) { any = true; break; }
            if (!any) return s;
            var sb = new StringBuilder(s.Length);
            foreach (var c in s) if (!(c >= 0xE000 && c <= 0xE00F)) sb.Append(c);
            return sb.ToString();
        }

        string Render(Pattern ko, Pattern en, Match m, List<string> groupSlots, Template scope)
        {
            // A slot name can occur more than once (two numbers are both ⟦N⟧): the k-th occurrence in the
            // Korean takes the k-th value captured for that name (the last one if the Korean uses it more often).
            var values = new Dictionary<string, List<string>>();
            for (int i = 0; i < groupSlots.Count; i++)
            {
                if (!values.TryGetValue(groupSlots[i], out var list)) values[groupSlots[i]] = list = new List<string>();
                list.Add(m.Groups["g" + i].Value);
            }
            var used = new Dictionary<string, int>();
            var rawSlots = new HashSet<string>(en.Parts.Where(p => p.Slot != null && p.Raw).Select(p => p.Slot));
            var sb = new StringBuilder();
            var tails = new StringBuilder[TailKinds + 1];
            for (int k = 1; k <= TailKinds; k++) tails[k] = new StringBuilder();
            foreach (var part in ko.Parts)
            {
                if (part.Lit != null) { sb.Append(part.Lit); continue; }
                if (!values.TryGetValue(part.Slot, out var vs)) return null;
                used.TryGetValue(part.Slot, out var nth); used[part.Slot] = nth + 1;
                var v = vs[Math.Min(nth, vs.Count - 1)];
                if (part.Raw || rawSlots.Contains(part.Slot)) { sb.Append(v); continue; }
                var tv = TranslateSlot(part.Slot, v, scope);
                if (tv == null) return null;
                sb.Append(SplitTails(tv, tails));
            }
            return PlaceTails(sb.ToString(), tails);
        }

        int slotDepth;
        string TranslateSlot(string slot, string value, Template scope)
        {
            if (slotDepth > 16) return null;
            slotDepth++;
            try { return TranslateSlotCore(slot, value, scope); }
            finally { slotDepth--; }
        }
        string TranslateSlotCore(string slot, string value, Template scope)
        {
            var meta = Meta(slot, scope);
            switch (meta.Kind)
            {
                case "number": return value;
                case "list":
                {
                    // items of free text joined with no separator (the element icons of 'Spend ' + string.Join("", ...))
                    // have no boundaries: the item regex would cut the value anywhere, down to single letters
                    // ('{Water}' -> '{', 'W', ...), and translate the pieces ('W' is a compass point). Take the
                    // whole value as one item.
                    if (string.IsNullOrEmpty(meta.Sep) && meta.Elem.Parts.Count == 1 && meta.Elem.Parts[0].Slot != null
                        && Meta(meta.Elem.Parts[0].Slot, scope).Kind == "free")
                        return TranslateSlot(meta.Elem.Parts[0].Slot, value, scope) ?? value;
                    var key = (scope?.Id ?? "") + "\u0003" + slot;
                    if (!rxCache.TryGetValue(key, out var rx))
                    {
                        var elemRx = "(?<it>" + ItemRegex(meta, scope, 0) + ")";
                        rxCache[key] = rx = Limited(elemRx + "(?:(?<sep>" + SepRegex(meta.Sep) + ")" + elemRx + ")*");
                    }
                    var m = Fit(rx, value);
                    if (!m.Success) return null;
                    var items = new List<string>();
                    foreach (Capture c in m.Groups["it"].Captures)
                    {
                        var groups = new List<string>();
                        var er = Anchored(meta.Elem, scope, groups);
                        var em = Fit(er, c.Value);
                        var r = em.Success ? Render(meta.ElemKo ?? meta.Elem, meta.Elem, em, groups, scope) : null;
                        if (r == "" && c.Value.Length > 0) continue;   // an item with an empty translation goes with its separator
                        items.Add(r ?? c.Value);
                    }
                    return JoinKo(items, meta.Sep, meta.SepKo);
                }
                case "domain":
                {
                    var d = FindDomain(slot, scope);
                    // an alternative without slots that is the value itself comes first: a list or a free slot of a
                    // longer alternative could take it too, untranslated ('none selected' as a list of land names)
                    foreach (var a in d.Alts.OrderBy(a => a.En.Source == value && a.En.Parts.All(p => p.Slot == null) ? 0 : 1)
                                            .ThenByDescending(a => a.En.Source.Length))
                    {
                        var groups = new List<string>();
                        var r = Anchored(a.En, scope, groups);
                        var m = Fit(r, value);
                        if (!m.Success) continue;
                        var res = Render(a.Ko, a.En, m, groups, scope);
                        if (res == null && strictFree) res = RenderOtherSplit(a.Ko, a.En, scope, value, m, groups);
                        if (res != null) return res;
                    }
                    return null;
                }
                case "known": return names.TryGetValue(value, out var known) ? known : Known(value);   // a name or a line of its own, no part of one
                default:
                    if (names.TryGetValue(value, out var n)) return n;
                    // first pass: a one-line template whose free slot took a line break swallowed the next line
                    // ('1 {Explorer} was added to <b>A3</b>.\n2 {Town} were added to <b>B1</b>.'): let each line
                    // be translated on its own
                    if (strictFree && scope != null && !scope.MultiLine && value.IndexOf('\n') >= 0) return null;
                    if (value.Trim().Length == 0 || !HasLetters(value)) return value;
                    if (slot == "free:ext:String.Substring" && value[value.Length - 1] != '.')
                    {
                        // the journal cuts the last character (the final '.') off a sentence before it adds the
                        // notes of related entries in brackets: translate the whole sentence, then cut its '.' too
                        var whole = Translate(value + ".");
                        if (whole != value + "." && whole[whole.Length - 1] == '.') return whole.Substring(0, whole.Length - 1);
                    }
                    var t = Translate(value);
                    // a title shown in lower or upper case ('discovering ' + title.ToLower(), a spirit panel's
                    // special rule title.ToUpperInvariant()), also inside a free domain: look it up ignoring case
                    if (t == value && (slot.EndsWith("|ToLower", StringComparison.Ordinal) || slot.EndsWith("|ToUpper", StringComparison.Ordinal) || IsAllCaps(value))) t = LowerName(value) ?? t;
                    if (strictFree && t == value) return null;   // first pass: probably a wrong split
                    return t;
            }
        }

        static bool HasLetters(string s) { foreach (var ch in s) if (char.IsLetter(ch)) return true; return false; }
        // letters, none of them lower case ('DROWNING', "OCEAN'S HUNGRY GRASP")
        static bool IsAllCaps(string s)
        {
            bool upper = false;
            foreach (var ch in s) { if (char.IsLower(ch)) return false; if (char.IsUpper(ch)) upper = true; }
            return upper;
        }

        // Korean for an exact string or name written in other letter case ('discovering ' + title.ToLower())
        Dictionary<string, string> lowerNames;
        string LowerName(string value)
        {
            if (lowerNames == null)
            {
                lowerNames = new Dictionary<string, string>();
                foreach (var kv in names) lowerNames[kv.Key.ToLowerInvariant()] = kv.Value;
                foreach (var kv in exact) lowerNames[kv.Key.ToLowerInvariant()] = Particles.Resolve(DropMarks(kv.Value), tokenReading);
            }
            return lowerNames.TryGetValue(value.ToLowerInvariant(), out var ko) ? ko : null;
        }

        static string JoinKo(List<string> items, string sep, string sepKo)
        {
            if (items.Count <= 1) return string.Join("", items);
            if (sepKo != null) return string.Join(sepKo, items);
            string last;
            switch (sep)
            {
                case "or": last = " 또는 "; break;
                case "and": last = ", "; break;
                case "and/or": last = " 및/또는 "; break;
                case " and ": return string.Join(", ", items);   // ToRecursiveString(" and "): 'A3 and B5 and C2'
                default: return string.Join(sep ?? ", ", items);
            }
            return string.Join(", ", items.Take(items.Count - 1)) + last + items.Last();
        }

        // Generates sample English sentences for a template (for overlap / completeness checks).
        public IEnumerable<string> TemplateIds => templates.Select(t => t.Id);
        public IEnumerable<string> ExactKeys => exact.Keys;
        public IEnumerable<(string id, string sample)> Samples(int perTemplate = 6)
        {
            var rnd = new Random(1);
            foreach (var t in templates)
                for (int i = 0; i < perTemplate; i++)
                    yield return (t.Id, Sample(t.En, t, rnd, 0));
        }
        public string IdOf(string text) => templates.FirstOrDefault(t => t.Rx.IsMatch(text))?.Id;
        public IEnumerable<string> AllMatchingIds(string text) => templates.Where(t => t.Rx.IsMatch(text)).Select(t => t.Id);

        string Sample(Pattern p, Template scope, Random rnd, int depth)
        {
            var sb = new StringBuilder();
            foreach (var part in p.Parts)
            {
                if (part.Lit != null) { sb.Append(part.Lit); continue; }
                var meta = Meta(part.Slot, scope);
                switch (meta.Kind)
                {
                    case "number": sb.Append(rnd.Next(1, 4)); break;
                    case "list":
                        var n = rnd.Next(1, 4); var items = Enumerable.Range(0, n).Select(_ => Sample(meta.Elem, scope, rnd, depth + 1)).ToList();
                        sb.Append(meta.Sep == "or" ? (n == 1 ? items[0] : string.Join(", ", items.Take(n - 1)) + (n > 2 ? ", or " : " or ") + items.Last())
                            : meta.Sep == "and" ? (n == 1 ? items[0] : string.Join(", ", items.Take(n - 1)) + (n > 2 ? ", and " : " and ") + items.Last())
                            : string.Join(meta.Sep, items));
                        break;
                    case "domain":
                        var d = FindDomain(part.Slot, scope);
                        if (d.Alts.Count == 0) { sb.Append("Xyz"); break; }
                        var a = d.Alts[rnd.Next(d.Alts.Count)];
                        sb.Append(depth < 8 ? Sample(a.En, scope, rnd, depth + 1) : "");
                        break;
                    default: sb.Append("Xyz"); break;
                }
            }
            return sb.ToString();
        }
    }

    // Korean particle resolution: markers like {을/를} {이/가} {은/는} {과/와} {으로/로} {이나/나} {이라/라}
    public static class Particles
    {
        static readonly Regex Marker = new Regex("\\{(을/를|이/가|은/는|과/와|으로/로|이나/나|이라/라|이랑/랑|아/야|이면/면)\\}");
        static readonly Regex TrailingTags = new Regex("(?:</?[a-zA-Z][^>]*>|\\{BR\\}|\\s)+$");

        public static string Resolve(string s, Dictionary<string, string> tokenReading)
        {
            return Marker.Replace(s, m =>
            {
                var pair = m.Groups[1].Value.Split('/');
                var before = StripTrailing(s.Substring(0, m.Index));
                var jong = Jongseong(before, tokenReading);
                if (jong == null) return pair[0] == "이면" ? "(이)면" : pair[0] + "(" + (pair[0] == "으로" ? "로" : pair[1]) + ")" ;
                if (pair[0] == "으로") return (jong == 0 || jong == 8) ? "로" : "으로"; // ㄹ(8) takes 로
                return jong != 0 ? pair[0] : pair[1];
            });
        }

        // Skip what a particle does not attach to: tags, spaces, closing quotes, a closing '!' or '?' (a title
        // such as '후퇴하라!' takes the particle of its last syllable: '<b>후퇴하라!</b>를'), and a trailing (...) aside.
        static string StripTrailing(string before)
        {
            while (true)
            {
                var b = TrailingTags.Replace(before, "");
                b = b.TrimEnd('”', '"', '’', '\'', '」', '』', '!', '?');
                if (b.Length > 0 && b[b.Length - 1] == ')')
                {
                    int depth = 0, i = b.Length - 1;
                    for (; i >= 0; i--) { if (b[i] == ')') depth++; else if (b[i] == '(' && --depth == 0) break; }
                    if (i > 0) b = b.Substring(0, i);
                }
                if (b == before) return b;
                before = b;
            }
        }

        // Returns final consonant index (0 = none), or null if unknown.
        static int? Jongseong(string before, Dictionary<string, string> tokenReading)
        {
            if (before.Length == 0) return null;
            if (before[before.Length - 1] == '}')
            {
                var open = before.LastIndexOf('{');
                if (open >= 0 && tokenReading != null && tokenReading.TryGetValue(before.Substring(open), out var reading)) return Jongseong(reading, null);
                return null;
            }
            var c = before[before.Length - 1];
            if (c >= 0xAC00 && c <= 0xD7A3) return (c - 0xAC00) % 28;
            if (char.IsDigit(c))
            {
                // read the trailing number in Sino-Korean
                int i = before.Length - 1; while (i >= 0 && char.IsDigit(before[i])) i--;
                var num = before.Substring(i + 1).TrimStart('0');
                if (num.Length == 0) return 21; // 영 -> ㅇ
                int zeros = 0; while (num.Length > 0 && num[num.Length - 1] == '0') { num = num.Substring(0, num.Length - 1); zeros++; }
                if (zeros == 1) return 17; // 십 -> ㅂ
                if (zeros == 2) return 1;  // 백 -> ㄱ
                if (zeros == 3) return 4;  // 천 -> ㄴ
                if (zeros >= 4) return 4;  // 만 -> ㄴ (approx.)
                switch (num[num.Length - 1]) { case '1': case '7': case '8': return 8; case '3': return 16; case '6': return 1; default: return 0; }
            }
            if (c >= 'A' && c <= 'Z')
            {
                // a name that ends in a word of capitals: a Roman numeral (Terror Level II, Stage III) or a board
                // letter (Ocean A). Other Latin text stays unknown.
                int i = before.Length - 1; while (i >= 0 && before[i] >= 'A' && before[i] <= 'Z') i--;
                if (i >= 0 && char.IsLetterOrDigit(before[i])) return null;
                switch (before.Substring(i + 1))
                {
                    case "I": return 8;      // 일
                    case "II": return 0;     // 이
                    case "III": return 16;   // 삼
                    case "IV": return 0;     // 사
                    case "VI": return 1;     // 육
                    case "L": case "R": return 8;   // 엘, 알
                    case "M": return 16;     // 엠
                    case "N": return 4;      // 엔
                }
                return before.Length - i == 2 ? 0 : (int?)null;   // other single letters: 에이, 비, 씨 ... 브이, 엑스, 제트
            }
            return null;
        }
    }
}
