// What a report must not tell: who the player is and with whom they play. Names are replaced by what they stand for.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SpiritIslandReport
{
    internal sealed class Names
    {
        private readonly List<(Regex Look, string Put)> always = new List<(Regex, string)>();
        private readonly List<(string Name, Regex Look, string Put)> people = new List<(string, Regex, string)>();

        /// <summary>home: the folder of the user. players: their names in the game, on Steam and so on.</summary>
        public Names(string home, string user, string computer, IEnumerable<string> players)
        {
            const RegexOptions any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
            // a path may be written with one kind of slash or the other, or with two
            if (!string.IsNullOrEmpty(home)) always.Add((new Regex(@"(?<![\p{L}\p{N}_-])" + string.Join(@"[\\/]+", home.Split('\\', '/').Select(Regex.Escape)) + @"(?![\p{L}\p{N}_-])", any), "<사용자 폴더>"));
            always.Add((new Regex(@"(?<=[\\/](?:Users|home)[\\/]+)(?!<|Public\b|Shared\b)[^\\/\r\n""<>|:*?]+(?=[\\/])", any), "<사용자>"));
            always.Add((new Regex(@"(?<![\w.+-])[\w.+-]+@[\w-]+(\.[\w-]+)+", any), "<메일 주소>"));
            always.Add((new Regex(@"(?<!\d)7656119\d{10}(?!\d)", any), "<스팀 번호>"));
            // the longest first: one name can be a part of another
            var names = new[] { (user, "<사용자>"), (computer, "<컴퓨터>") }.Concat(players.Distinct().Select((name, i) => (name, $"<플레이어 {i + 1}>")));
            foreach (var (name, put) in names.Where(n => Tells(n.Item1)).OrderByDescending(n => n.Item1.Length)) people.Add((name, Word(name), put));
        }

        /// <summary>One letter stands for everybody.</summary>
        private static bool Tells(string name) => name != null && name.Trim().Length > 1;

        /// <summary>Latin names end where the letters end. Behind others may be a Korean particle, which is written without a space.</summary>
        private static Regex Word(string name)
        {
            const string latin = @"[0-9A-Za-z\u00C0-\u024F]"; name = name.Trim();
            string before = Regex.IsMatch(name, "^" + latin) ? "(?<!" + latin + ")" : @"(?<![\p{L}\p{N}])", after = Regex.IsMatch(name, latin + "$") ? "(?!" + latin + ")" : "";
            return new Regex(before + Regex.Escape(name) + after, RegexOptions.CultureInvariant);
        }

        public string Hide(string text)
        {
            foreach (var (look, put) in always) text = look.Replace(text, put);
            foreach (var (_, look, put) in people) text = look.Replace(text, put);
            return text;
        }

        /// <summary>
        /// A text and its original. Somebody may be called 'Fear' or 'River'. Their name is the same in both; the game's word is not.
        /// </summary>
        public (string, string) Hide(string text, string original)
        {
            if (original == null) return (Hide(text), null);
            foreach (var (look, put) in always) { text = look.Replace(text, put); original = look.Replace(original, put); }
            foreach (var (name, look, put) in people) if (text.Contains(name) && look.IsMatch(original)) { text = text.Replace(name, put); original = look.Replace(original, put); }
            return (text, original);
        }
    }
}
