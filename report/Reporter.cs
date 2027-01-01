// A report about a plugin, written in the game and sent as an issue. The player sees a button in the game's menus and a window with a field;
// what helps to find the cause goes along: the versions, the texts on the screen with their originals, and the log.
// Every plugin compiles these files into itself and starts them with what it says about itself (Subject).
//   Reporter   the start and the key that opens the window. Subject: the plugins, if several have these files. Others: those without them
//   Places     the buttons in the game's menus
//   Window     what the player sees. Look: pictures, letters and buttons as the game has them. Picker: the list of the plugins
//              Field: Unity's field, fit for Korean. Typing: what is in it. Block: the game behind the window waits
//   Contents   what goes along, gathered from the game. Labels: the texts on the screen. Enclosure: a file
//   Letter     how all of it is written down. Names: whose names do not go along
//   Post       how it gets to GitHub. Sender: as whom
// The plugins' own objects are gone when the game starts, so everything here hangs on patches, on events of Unity or on objects made later.
using System;
using Handelabra;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace SpiritIslandReport
{
    internal static class Reporter
    {
        /// <summary>The plugin this copy of the files is in.</summary>
        internal static Subject Own;
        internal static Sender Sender;
        private static int errors;

        /// <summary>Only in a DLL that was built with the key of the app (Sender.Known). Nothing else has to be called.</summary>
        public static void Start(Subject subject, Harmony harmony)
        {
            HarmonyMethod Mine(string name) => new HarmonyMethod(typeof(Reporter), name);
            Own = subject; subject.Open = (about, byKey) => Show(Subjects.Read(about), byKey);
            Sender = Sender.Load();
            harmony.Patch(AccessTools.Method(typeof(MenuController), "_ShouldGoBack"), prefix: Mine(nameof(GoesBack)));
            harmony.Patch(AccessTools.Method(typeof(EventSystem), "Update"), postfix: Mine(nameof(Frame)));
            SceneManager.sceneLoaded += Places.Add;
            try { TakeOver(harmony, Mine(nameof(Instead))); } catch (Exception e) { Failed("The way to an older window", e); }
            Subjects.Add(subject);
        }

        /// <summary>For the plugin's own buttons: the window for a report about it, wherever that is.</summary>
        public static void Open(bool byKey) => Subjects.Host.Open(Own, byKey);

        /// <summary>byKey: the mouse may still point at what is wrong. key: which, if it is not that of the plugin.</summary>
        internal static void Show(Subject about, bool byKey, KeyCode key = KeyCode.None)
        {
            try { Window.Open(about, byKey ? (key == KeyCode.None ? about.Key : key) + " 키로 엶" : "단추로 엶", byKey ? (Vector2?)Input.mousePosition : null); }
            catch (Exception e) { Failed("The window for a report", e); }
        }

        private static void Frame()
        {
            if (broken || Subjects.Host != Own) return;
            try
            {
                Window.LetGo();
                var pressed = Subjects.There.Find(s => s.Key != KeyCode.None && Input.GetKeyDown(s.Key));
                if (pressed == null) return;
                var now = Subjects.Now;
                if (now != null || !older) Show(now ?? pressed, true, pressed.Key);
            }
            catch (Exception e) { broken = true; Failed("The key for reports", e); }
        }
        private static bool broken, older;                                             // older: another plugin has the first files, and with them the key

        internal static string Say(string korean, string english) => Own.Say(korean, english);
        internal static string Say((string Korean, string English) text) => Own.Say(text.Korean, text.English);
        /// <summary>What stands on its buttons and above the window.</summary>
        internal static string Title(Subject about) => Say(about.Name + " 제보", about.English + " Feedback");

        internal static void Failed(string what, Exception e)
        {
            if (errors++ < 10) Own.Log.LogError(what + " does not work: " + e);
        }

        // the game goes back when Esc comes up, which is not meant for it while the window is there
        private static bool GoesBack(ref bool __result)
        {
            Window.LetGo();
            if (!Window.HasEscape) return true;
            __result = false;
            return false;
        }

        // ---- the first files (1.1.11 of the Korean patch) do not look for others: their window opens for themselves only. In its place comes ours, as long as one of ours is the one to report about

        private static void TakeOver(Harmony harmony, HarmonyMethod instead)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                if (assembly.GetType(typeof(Reporter).FullName) is Type theirs && theirs != typeof(Reporter) && assembly.GetType(typeof(Subjects).FullName) == null)
                {
                    harmony.Patch(AccessTools.Method(theirs, nameof(Open)), prefix: instead);
                    older = true;
                }
        }

        private static bool Instead(bool byKey)
        {
            var now = Subjects.Now;
            if (now != null) Show(now, byKey);
            return now == null;
        }
    }
}
