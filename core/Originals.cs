// The English behind the Korean, for the key that shows it.
//
// The game gets plain Korean, with no mark in it: some of its code compares the texts of labels, takes them apart line
// by line or writes them into the saved game. So the English is kept here and found again by the Korean text.
// Hand: this Korean text stands for this English one. English: what the game would have had instead of a text.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SpiritIslandKo
{
    // compares strings and labels as objects, not by what they hold
    sealed class SameObject : IEqualityComparer<object>
    {
        bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
        int IEqualityComparer<object>.GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
    }

    public sealed class Originals
    {
        struct Pair { public string Ko, En; }

        // every text by its Korean, in two generations: when the young one is full, the old one goes, and with it what
        // nobody has asked for in the meantime
        const int Generation = 10000;
        Dictionary<string, string> young = new Dictionary<string, string>(), old = new Dictionary<string, string>();

        // The last thousands by the very string that was handed out: two English texts can have the same Korean
        // ('Explorer', 'Explorers'), and the string tells them apart.
        const int Strings = 16384;
        readonly Dictionary<object, string> handed = new Dictionary<object, string>(new SameObject());
        readonly Queue<object> oldest = new Queue<object>();

        // the last ones that may be part of a longer text: labels are often put together from several
        readonly Pair[] latest = new Pair[128]; int next;

        // Notes that ko stands for en and gives the string to hand out. part: for the game, which may put the text on a
        // label as it is or next to others; otherwise it is the whole text of a label.
        public string Hand(string ko, string en, bool part)
        {
            if (string.IsNullOrEmpty(ko) || en == null || ko == en) return ko;
            ko = new string(ko.ToCharArray());
            Add(ko, en);
            handed[ko] = en;
            oldest.Enqueue(ko);
            if (oldest.Count > Strings) handed.Remove(oldest.Dequeue());
            if (part) { latest[next] = new Pair { Ko = ko, En = en }; next = (next + 1) % latest.Length; }
            return ko;
        }

        // these, each once, the newest at the end: Korean and English
        public IEnumerable<KeyValuePair<string, string>> Last() =>
            latest.Skip(next).Concat(latest.Take(next)).Where(p => p.Ko != null).Select(p => new KeyValuePair<string, string>(p.Ko, p.En)).Reverse().Distinct().Reverse();

        public bool Handed(string ko, out string en) => handed.TryGetValue(ko, out en);

        // the English of a string that was handed out is another one by now
        public void Change(string ko, string en)
        {
            Add(ko, en);
            if (handed.ContainsKey(ko)) handed[ko] = en;
        }

        void Add(string ko, string en)
        {
            if (young.Count >= Generation && !young.ContainsKey(ko)) { old = young; young = new Dictionary<string, string>(); }
            young[ko] = en;
        }

        bool Known(string ko, out string en)
        {
            if (young.TryGetValue(ko, out en)) return true;
            if (!old.TryGetValue(ko, out en)) return false;
            Add(ko, en); return true;
        }

        // copy: the text was found on a label that is a copy of another one, so it is a whole text. Any other is looked up
        // as a new one first: put together from the last texts handed out.
        // all: false if some of the Korean is not known (a line from an older saved game, a name typed in Korean); that
        // part stays as it is
        public string English(string text, bool copy, out bool all)
        {
            all = true;
            if (string.IsNullOrEmpty(text)) return text;
            if (Handed(text, out var en)) return en;
            // (one line of the runtime file has no Hangul: '0~N' on a help page)
            bool korean = Translator.HasHangul(text);
            if ((copy || !korean) && Known(text, out en)) return en;
            if (!korean) return text;
            var cuts = new List<Cut>();
            var parts = Latest();
            foreach (var p in parts) Take(text, p, cuts);
            if (!HangulLeft(text, cuts)) return Join(text, cuts);
            foreach (var line in Lines(parts)) Take(text, line, cuts);
            if (!HangulLeft(text, cuts)) return Join(text, cuts);
            if (Known(text, out en)) return en;
            all = false;
            return Join(text, cuts);
        }

        // a part of a text that is known, and its English
        sealed class Cut { public int From, To; public string En; }

        static string Join(string text, List<Cut> cuts)
        {
            if (cuts.Count == 0) return text;
            var sb = new StringBuilder(); int at = 0;
            foreach (var c in cuts.OrderBy(c => c.From)) { sb.Append(text.Substring(at, c.From - at)).Append(c.En); at = c.To; }
            return sb.Append(text.Substring(at)).ToString();
        }

        // long texts first (a short one can be part of a long one), of two with the same Korean the newer one
        List<Pair> Latest()
        {
            var seen = new HashSet<string>(); var list = new List<Pair>();
            for (int i = 1; i <= latest.Length; i++)
            {
                var p = latest[(next - i + latest.Length) % latest.Length];
                if (p.Ko != null && seen.Add(p.Ko)) list.Add(p);
            }
            return list.OrderByDescending(p => p.Ko.Length).ToList();
        }

        // the single lines, for a text that the game has taken apart
        static IEnumerable<Pair> Lines(List<Pair> parts)
        {
            var lines = new List<Pair>();
            foreach (var p in parts)
            {
                var ko = p.Ko.Split('\n'); var en = p.En.Split('\n');
                if (ko.Length < 2 || ko.Length != en.Length) continue;
                for (int i = 0; i < ko.Length; i++) lines.Add(new Pair { Ko = ko[i].TrimEnd('\r'), En = en[i].TrimEnd('\r') });
            }
            return lines.OrderByDescending(l => l.Ko.Length);
        }

        static void Take(string text, Pair part, List<Cut> cuts)
        {
            var ko = part.Ko;
            if (ko.Length > text.Length || !Translator.HasHangul(ko)) return;
            for (int at = text.IndexOf(ko, StringComparison.Ordinal); at >= 0;)
            {
                int end = at + ko.Length;
                // not in the middle of a word and not inside a part that was found before
                bool fits = !(at > 0 && char.IsLetterOrDigit(text[at - 1]) && char.IsLetterOrDigit(ko[0]))
                         && !(end < text.Length && char.IsLetterOrDigit(text[end]) && char.IsLetterOrDigit(ko[ko.Length - 1]))
                         && !cuts.Any(c => c.From < end && at < c.To);
                if (fits) cuts.Add(new Cut { From = at, To = end, En = part.En });
                int next = fits ? end : at + 1;
                at = next >= text.Length ? -1 : text.IndexOf(ko, next, StringComparison.Ordinal);
            }
        }

        static bool HangulLeft(string text, List<Cut> cuts)
        {
            int at = 0;
            foreach (var c in cuts.OrderBy(c => c.From))
            {
                if (Translator.HasHangul(text.Substring(at, c.From - at))) return true;
                at = c.To;
            }
            return Translator.HasHangul(text.Substring(at));
        }
    }
}
