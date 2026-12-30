// A report as it is written down. It is made for whoever looks for the cause, so everything has its fixed place: what the player wrote, a table with what
// is known about the game, and then the long texts, one below the other, folded. What does not fit into the issue goes into comments below it.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SpiritIslandReport
{
    internal sealed class Letter
    {
        /// <summary>GitHub takes 65,536 characters for one text.</summary>
        public const int Room = 60000;
        /// <summary>Of a longer text the beginning and the end are kept: how the game started and what happened last.</summary>
        private const int Head = 20000, Tail = 100000;

        public readonly string Title, Label;
        /// <summary>The text of the issue and those of the comments.</summary>
        public readonly List<string> Texts = new List<string>();

        public Letter(string label, string words, IEnumerable<KeyValuePair<string, string>> facts, IEnumerable<KeyValuePair<string, string>> parts)
        {
            Label = label;
            string first = Regex.Replace(words.Trim().Split('\n')[0], @"\s+", " ").Trim();
            Title = "[" + label + "] " + (first.Length > 80 ? Cut(first, 79) + "…" : first);

            var text = new StringBuilder();
            foreach (var line in words.Trim().Replace("\r", "").Split('\n')) text.Append("> ").Append(Calm(line).Replace("<", "\\<")).Append('\n');
            text.Append("\n| 무엇 | 값 |\n| --- | --- |\n");
            foreach (var fact in facts) if (!string.IsNullOrEmpty(fact.Value)) text.Append("| ").Append(fact.Key).Append(" | ").Append(Calm(fact.Value).Replace("|", "\\|").Replace("<", "\\<").Replace("\n", "<br>")).Append(" |\n");

            foreach (var part in parts)
            {
                if (string.IsNullOrEmpty(part.Value)) continue;
                var pieces = Pieces(part.Value.Replace("\r", "").Trim('\n'));
                for (int i = 0; i < pieces.Count; i++)
                {
                    string name = part.Key + (pieces.Count > 1 ? $" ({i + 1}/{pieces.Count})" : ""), folded = Folded(name, pieces[i]);
                    if (text.Length + folded.Length > Room && text.Length > 0) { Texts.Add(text.ToString()); text.Clear(); }
                    text.Append(folded);
                }
            }
            Texts.Add(text.ToString());
        }

        private static string Folded(string name, string text)
        {
            int longest = Regex.Matches(text, "`+").Cast<Match>().Select(m => m.Length).DefaultIfEmpty(0).Max();
            string fence = new string('`', Math.Max(3, longest + 1));
            return $"\n<details><summary>{name}</summary>\n\n{fence}text\n{text}\n{fence}\n\n</details>\n";
        }

        /// <summary>Cut at the ends of lines, each piece as large as fits into one text.</summary>
        private static List<string> Pieces(string text)
        {
            if (text.Length > Head + Tail) text = Cut(text, Head) + $"\n\n... ({text.Length - Head - Tail:N0}자 생략) ...\n\n" + text.Substring(Whole(text, text.Length - Tail));
            var pieces = new List<string>(); int room = Room - 1000;
            while (text.Length > room)
            {
                int end = text.LastIndexOf('\n', room); if (end < room / 2) end = Whole(text, room);
                pieces.Add(text.Substring(0, end)); text = text.Substring(end).TrimStart('\n');
            }
            pieces.Add(text);
            return pieces;
        }

        private static string Cut(string text, int length) => text.Substring(0, Whole(text, length));
        /// <summary>Not between the two halves of an emoji.</summary>
        private static int Whole(string text, int at) => at > 0 && at < text.Length && char.IsLowSurrogate(text[at]) ? at - 1 : at;

        /// <summary>Nobody is called by what a player writes.</summary>
        private static string Calm(string text) => text.Replace("@", "@\u200B");
    }
}
