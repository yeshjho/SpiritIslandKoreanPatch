// The plugins that can be reported about. Each has a copy of these files in its own DLL, so to .NET their types are different ones even where the source
// is the same. They meet in a list that belongs to none of them. The copy with the newest files, or else that of the plugin which comes first, has the
// window, the keys and the buttons for all of them; the others only say what they are.
using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

#pragma warning disable 649                                                            // no plugin has all of it

namespace SpiritIslandReport
{
    /// <summary>
    /// What a plugin says about itself. A copy that is older or newer reads it, too: the fields have types of .NET, Unity and BepInEx only, and none gets
    /// another meaning or type later. A new thing gets a new name, and another number in Subjects.Files.
    /// </summary>
    internal sealed class Subject
    {
        /// <summary>What players call it. The Korean one is the label of the issue.</summary>
        public string Name, English;
        public string Version;
        /// <summary>Its place among the others. The window starts with the first, unless it is opened for another one.</summary>
        public int Order;
        public ManualLogSource Log;
        /// <summary>Its settings. Those that are not as they come are told.</summary>
        public ConfigFile Config;
        /// <summary>
        /// The language of the buttons and the window: takes a text in Korean and in English and gives the one that is shown. A report itself is always
        /// written in Korean, whatever the player sees: it is read by the same people.
        /// </summary>
        public Func<string, string, string> Say = (korean, english) => korean;
        /// <summary>What to write, and in the empty field an example of it.</summary>
        public (string Korean, string English) Hint = ("오류나 바라는 점을 자유롭게 적어 주세요.", Asks), Example = ("예) 무엇을 했을 때 어떤 문제가 생겼는지", "For example: what you did, and what went wrong then");
        internal const string Asks = "Please write down what went wrong, or what you would like to have.";
        /// <summary>Opens the window on any screen.</summary>
        public KeyCode Key;
        /// <summary>Whether the game's menus get a button for it.</summary>
        public bool Buttons;
        /// <summary>Whether it is what the player is looking at right now. Then the key and the button in the menu of a game are for it, whoever else has them.</summary>
        public Func<bool> Now;
        /// <summary>The Korean and the English of a label, whichever of them it shows; null: nothing on it is translated.</summary>
        public Func<Component, KeyValuePair<string, string>?> Both;
        /// <summary>What only this plugin can tell: headings with their texts, and short things for the table. They are asked when a report is sent.</summary>
        public Func<IEnumerable<KeyValuePair<string, string>>> More, Facts;
        /// <summary>Names of players that only this plugin knows. They do not go along.</summary>
        public Func<IEnumerable<string>> Players;
        /// <summary>
        /// A file the player can send along: the words beside its box; its name and what is in it. The name is asked for when the window shows the box, the
        /// other when the report is sent, in another thread. null: there is none now.
        /// </summary>
        public (string Korean, string English) Along;
        public Func<KeyValuePair<string, Func<byte[]>>?> File;

        /// <summary>Of the copy it comes from: the number of its files, and how its window is opened, for a plugin from the list, by the key or not.</summary>
        public int Files;
        public Action<object, bool> Open;
    }

    internal static class Subjects
    {
        /// <summary>
        /// Which files these are. The first ones (1.1.11 of the Korean patch) knew no others (Reporter.TakeOver). 2: 1.1.12 and 1.1.13, and 1.0.0 of the
        /// replays. 3: Korean can be written in the middle of the text (Field).
        /// </summary>
        public const int Files = 3;
        private const string Place = "SpiritIslandReport";

        private static readonly List<object> all = Common();
        private static int seen;                                                       // so many of them have been looked at
        private static List<Subject> there = new List<Subject>();
        private static Subject host;

        private static List<object> Common()
        {
            if (!(AppDomain.CurrentDomain.GetData(Place) is List<object> list)) AppDomain.CurrentDomain.SetData(Place, list = new List<object>());
            return list;
        }

        public static void Add(Subject ours)
        {
            ours.Files = Files;
            all.Add(ours);
        }

        /// <summary>In their order, and behind them the plugins that have none of these files (Others).</summary>
        public static List<Subject> There { get { Look(); return there; } }
        /// <summary>The one whose copy has the window.</summary>
        public static Subject Host { get { Look(); return host; } }
        public static Subject Now => There.FirstOrDefault(IsNow);

        private static bool IsNow(Subject subject)
        {
            try { return subject.Now != null && subject.Now(); }
            catch (Exception e) { Reporter.Failed("Asking " + subject.Name, e); return false; }
        }

        private static void Look()
        {
            if (seen == all.Count) return;
            seen = all.Count;
            var with = all.Select(Read).OrderBy(s => s.Order).ToList();
            host = with.OrderByDescending(s => s.Files).First();
            there = with.Concat(Others.There().Where(o => with.All(s => s.Name != o.Name))).ToList();
        }

        private static readonly Dictionary<object, Subject> read = new Dictionary<object, Subject>();
        /// <summary>One of the list, whichever copy has put it there.</summary>
        public static Subject Read(object theirs)
        {
            if (theirs is Subject ours) return ours;
            if (read.TryGetValue(theirs, out var subject)) return subject;
            subject = new Subject();
            foreach (var field in typeof(Subject).GetFields())
            {
                var same = theirs.GetType().GetField(field.Name);
                if (same != null && field.FieldType.IsAssignableFrom(same.FieldType)) field.SetValue(subject, same.GetValue(theirs));
            }
            return read[theirs] = subject;
        }
    }
}
