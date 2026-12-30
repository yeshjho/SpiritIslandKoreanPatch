// A report about a plugin, written in the game and sent as an issue. The player sees a button in the game's menus and a window with a field;
// what helps to find the cause goes along: the versions, the texts on the screen with their originals, and the log.
// Every plugin compiles these files into itself and starts them with what it says about itself (Subject).
//   Reporter   the start and the key that opens the window
//   Places     the buttons in the game's menus
//   Window     what the player sees. Look: pictures, letters and buttons as the game has them
//              Typing: what is in the field. Block: the game behind the window waits
//   Contents   what goes along, gathered from the game. Labels: the texts on the screen
//   Letter     how all of it is written down. Names: whose names do not go along
//   Post       how it gets to GitHub. Sender: as whom
// The plugins' own objects are gone when the game starts, so everything here hangs on patches, on events of Unity or on objects made later.
using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Logging;
using Handelabra;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpiritIslandReport
{
    /// <summary>The plugin that is reported about.</summary>
    internal sealed class Subject
    {
        /// <summary>What players call it: '한글 패치'. It is on the button and in the window, and the issue gets it as its label.</summary>
        public string Name;
        public string Version;
        public ManualLogSource Log;
        /// <summary>Its settings. Those that are not as they come are told.</summary>
        public ConfigFile Config;
        /// <summary>Opens the window on any screen.</summary>
        public KeyCode Key;
        /// <summary>Whether the game's menus get a button.</summary>
        public bool Buttons;
        /// <summary>The Korean and the English of a label, whichever of them it shows; null: nothing on it is translated.</summary>
        public Func<Component, KeyValuePair<string, string>?> Both;
        /// <summary>What only this plugin can tell: headings with their texts. It is asked when a report is sent.</summary>
        public Func<IEnumerable<KeyValuePair<string, string>>> More;
    }

    internal static class Reporter
    {
        internal static Subject Subject;
        internal static Sender Sender;
        private static int errors;

        /// <summary>Only in a DLL that was built with the key of the app (Sender.Known).</summary>
        public static void Start(Subject subject, Harmony harmony)
        {
            Subject = subject;
            Sender = Sender.Load();
            harmony.Patch(AccessTools.Method(typeof(MenuController), "_ShouldGoBack"), prefix: new HarmonyMethod(typeof(Reporter), nameof(GoesBack)));
            if (subject.Buttons) SceneManager.sceneLoaded += Places.Add;
        }

        /// <summary>Every frame, once it has started.</summary>
        public static void Frame()
        {
            Window.LetGo();
            if (Subject.Key != KeyCode.None && Input.GetKeyDown(Subject.Key)) Open(true);
        }

        /// <summary>byKey: the mouse may still point at what is wrong.</summary>
        public static void Open(bool byKey)
        {
            try { Window.Open(byKey ? Subject.Key + " 키로 엶" : "단추로 엶", byKey ? (Vector2?)Input.mousePosition : null); }
            catch (Exception e) { Failed("The window for a report", e); }
        }

        internal static void Failed(string what, Exception e)
        {
            if (errors++ < 10) Subject.Log.LogError(what + " does not work: " + e);
        }

        // the game goes back when Esc comes up, which is not meant for it while the window is there
        private static bool GoesBack(ref bool __result)
        {
            if (!Window.HasEscape) return true;
            __result = false;
            return false;
        }
    }
}
