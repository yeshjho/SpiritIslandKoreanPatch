// BepInEx 5 plugin: translates game text when it is shown. Engine data is never modified; only the string
// handed to the UI changes.
//  - TextHelper.ReplaceTemplates (prefix): text the game runs through its icon step is translated before the
//    {Icon} tokens become sprites.
//  - TextHelper.GetElementText (postfix): the cost line of an innate power level is joined after the icon step.
//  - SocialHelper.GetAchievementDescription (postfix): the achievement tooltip on a card shows a title and a
//    description that come from Steam, so they are looked up by the achievement's id, not by their English.
//  - TMP_Text.text and UnityEngine.UI.Text.text setters (prefix): labels the game fills straight from code
//    (TitleLabel.text = growthOption.Title, menu labels) never pass ReplaceTemplates, so they are translated
//    here. Text that went through ReplaceTemplates is Korean by now, but the code may have put plain English next
//    to it (rule titles on a spirit panel, 'label.text += "..."'): Translator.TranslateShown and Appended look up
//    only what is still English. What the player types into an input field is never changed (its placeholder is
//    translated).
//  - OnEnable of TextMeshProUGUI, TextMeshPro and UnityEngine.UI.Text (prefix): text saved in a scene or prefab is
//    deserialized straight into the label and never passes the setter, so it is put back through the setter when the
//    label is enabled. Labels already alive when the plugin loads are swept once in the first frame. Saved text has a table
//    of its own in the runtime file (SX lines: help pages, button names), looked up before the ordinary one. A saved
//    word that means different things on two labels has a line for one of them by the object it sits under (SXP).
//  - IslandBoard.ShortTitle (postfix): the East board of the thematic map and board E of the balanced map are both
//    called 'E', which only the game can tell apart, so East gets a short name of its own. The game uses this name in
//    shown text and in its statistics; SIAnalyticsHelper.GetGameParameters (postfix) puts 'E' back in those.
//  - While a key is held (left Alt unless the settings say otherwise) every label shows the game's English. For that the
//    patches above also note the English of each text (Originals) and of each label (Label), and Frame turns the labels
//    when the key goes down or up. LandView3D.Configure (postfix): see LandPostfix.
//  - Text the game copies to the clipboard: the story on the end screen (EndGameViewController.ExportJournalText,
//    Journal.GetDisplayText, SharingHelper.ShareText), the line that goes with a screenshot of the end screen
//    (SharingHelper.ShareScreenshotWithText) and the invitation to a multiplayer game (MultiplayerInfoPanel.InviteClicked).
//    See TranslateShared.
//  - What the game tells Discord (DiscordManager.UpdatePresence: 'In Game: England 2', 'Turn 3 Spirit Phase') and the timeline
//    of Steam's game recording (TimelineHelper.SetDescription, AddEvent). See TranslateStatus.
//  - Lists of spirits and cards (the card library, the new-game screen, piles opened during a game, the statistics) are in the
//    order of the Korean titles instead of the English ones. See SortLists.
//  - EventSystem.Update (postfix): what has to run in every frame. The plugin's own Start and Update cannot be relied on:
//    a game may remove the object that BepInEx puts its plugins on before the first frame, and only the patches go on.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace SpiritIslandKo
{
    [BepInPlugin("yeshjho.spiritisland.ko", "Spirit Island Korean", "1.1.14")]
    public class KoPlugin : BaseUnityPlugin
    {
        internal static Translator T;
        static ManualLogSource Log;
        static StreamWriter missLog;
        static readonly HashSet<string> logged = new HashSet<string>();
        static readonly List<Type> inputFieldTypes = new List<Type>();
        static readonly Dictionary<Type, System.Reflection.PropertyInfo> textProps = new Dictionary<Type, System.Reflection.PropertyInfo>();
        static readonly List<Type> savedLabelTypes = new List<Type>();
        static System.Reflection.ConstructorInfo newAchievementText;   // SteamSocialAchievementDescription(id, title, description, hidden)
        static System.Reflection.MethodInfo boardIdentifier;           // IslandBoard.Identifier: 'E' and 'East'
        static System.Reflection.MethodInfo iconStep;                  // TextHelper.ReplaceTemplates
        static System.Reflection.FieldInfo landNumber;                 // LandView.LandNumberLabel
        static int labelErrors, slowTexts;
        static bool begun, keepWordsWhole;

        void Awake()
        {
            Log = Logger;
            var dir = Path.GetDirectoryName(Info.Location);
            var runtime = Path.Combine(dir, "runtime_ko.txt");
            if (!File.Exists(runtime))
            {
                Logger.LogError($"runtime_ko.txt not found: put it in the same folder as SpiritIslandKo.dll ({dir}). The game stays in English.");
                return;
            }
            T = new Translator();
            T.OnSlow = s => { if (slowTexts++ < 20) Logger.LogWarning("Took too long to translate, so it may stay in English: " + s.Replace("\n", "\\n")); };
            T.Load(runtime);
            Logger.LogInfo($"Loaded {T.TemplateCount} templates, {T.ExactCount} exact entries, {T.SavedCount} saved-label entries");

            ConfigEntry<bool> logMisses = Config.Bind("Debug", "LogUntranslated", false,
                "Write sentences that matched no template to untranslated.txt (optional safety net; no playthrough required).");
            ConfigEntry<bool> direct = Config.Bind("General", "TranslateDirectLabels", true,
                "Also translate text the game puts straight into a label without its icon step (growth option titles, menu labels). Turn off if a label misbehaves.");
            keepWordsWhole = Config.Bind("General", "KeepWordsWhole", true,
                "Break lines of Korean text at spaces only, never in the middle of a word.").Value;
            var key = Config.Bind("General", "ShowOriginalKey", KeyCode.LeftAlt,
                "While this key is held down, everything on the screen shows the game's original English. None turns this off. (Needs TranslateDirectLabels.)");
            if (logMisses.Value)
            {
                missLog = new StreamWriter(Path.Combine(dir, "untranslated.txt"), true) { AutoFlush = true };
                T.OnMiss = s => { if (logged.Add(s)) missLog.WriteLine(s.Replace("\n", "\\n")); };
            }

            var harmony = new Harmony("yeshjho.spiritisland.ko");
            var textHelper = Find("Handelabra.SpiritIsland.View.TextHelper", "MainAssembly");
            var target = textHelper == null ? null : AccessTools.Method(textHelper, "ReplaceTemplates");
            if (target == null) Logger.LogError("TextHelper.ReplaceTemplates not found: the game's sentences stay in English");
            else
            {
                iconStep = target;
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(KoPlugin), nameof(Prefix)), postfix: new HarmonyMethod(typeof(KoPlugin), nameof(Postfix)));
            }
            var elementText = textHelper == null ? null : AccessTools.Method(textHelper, "GetElementText");
            if (elementText == null) Logger.LogWarning("TextHelper.GetElementText not found: 'OR' and 'Cost' in innate power costs stay in English");
            else harmony.Patch(elementText, postfix: new HarmonyMethod(typeof(KoPlugin), nameof(ElementTextPostfix)));
            var social = Find("Handelabra.SocialHelper", "MainAssembly");
            var description = social == null ? null : AccessTools.Method(social, "GetAchievementDescription");
            var descriptionType = Find("Handelabra.SteamSocialAchievementDescription", "MainAssembly");
            newAchievementText = descriptionType == null ? null : AccessTools.Constructor(descriptionType, new[] { typeof(string), typeof(string), typeof(string), typeof(bool) });
            if (description == null || newAchievementText == null) Logger.LogWarning("SocialHelper.GetAchievementDescription not found: achievement tooltips stay in English");
            else harmony.Patch(description, postfix: new HarmonyMethod(typeof(KoPlugin), nameof(AchievementPostfix)));

            var eventSystem = FindUI("UnityEngine.EventSystems.EventSystem");
            var everyFrame = eventSystem == null ? null : AccessTools.DeclaredMethod(eventSystem, "Update");
            if (everyFrame == null) Logger.LogWarning("EventSystem.Update not found: the key for the original text may not work");
            else harmony.Patch(everyFrame, postfix: new HarmonyMethod(typeof(KoPlugin), nameof(Frame)));

            TranslateShared(harmony);
            TranslateStatus(harmony);
            if (SpiritIslandReport.Sender.Known)
                try { TakeReports(harmony); }
                catch (Exception e) { Logger.LogWarning("Reports cannot be sent from this version of the game: " + e); }

            if (!direct.Value) return;
            foreach (var name in new[] { "TMPro.TMP_InputField", "UnityEngine.UI.InputField" })
            {
                var t = FindUI(name);
                if (t != null) inputFieldTypes.Add(t);
            }
            foreach (var name in new[] { "TMPro.TMP_Text", "UnityEngine.UI.Text" })
            {
                var type = FindUI(name);
                var setter = type == null ? null : AccessTools.PropertySetter(type, "text");
                if (setter == null) { Logger.LogWarning($"{name}.text not found: labels of that kind stay as they are"); continue; }
                harmony.Patch(setter, prefix: new HarmonyMethod(typeof(KoPlugin), nameof(LabelPrefix)));
                Logger.LogInfo($"Translating labels set through {name}.text");
            }
            foreach (var name in new[] { "TMPro.TextMeshProUGUI", "TMPro.TextMeshPro", "UnityEngine.UI.Text" })
            {
                var type = FindUI(name);
                var onEnable = type == null ? null : AccessTools.DeclaredMethod(type, "OnEnable");
                if (onEnable == null) { Logger.LogWarning($"{name}.OnEnable not found: text saved in scenes and prefabs stays as it is for that kind"); continue; }
                harmony.Patch(onEnable, prefix: new HarmonyMethod(typeof(KoPlugin), nameof(EnablePrefix)));
                savedLabelTypes.Add(type);
            }
            NameEastBoard(harmony);   // needs the label patches: the new-game screen shows the name on a label
            BreakBoardNames(harmony);
            SortLists(harmony);
            originalKey = key;        // from here on Frame looks at the key
            if (key.Value != KeyCode.None) Logger.LogInfo($"Hold {key.Value} to see the original English");
        }

        // Types are looked up by name, so the plugin builds without the game's own DLLs. The assembly name lets the
        // runtime load the assembly if nothing has used it yet when plugins start.
        static Type Find(string name, string assembly) => Type.GetType(name + ", " + assembly, false) ?? AccessTools.TypeByName(name);
        static Type FindUI(string name) => Find(name, name.StartsWith("TMPro.", StringComparison.Ordinal) ? "Unity.TextMeshPro" : "UnityEngine.UI");

        // Every frame, by way of the EventSystem that each screen with buttons has, and of the plugin's own object if it is
        // still there (twice in a frame does no harm).
        void Update() => Frame();
        static void Frame()
        {
            if (!begun) { begun = true; Begin(); }
            story = false;   // left on if the game's own code failed
            CheckKey();
        }

        // the first frame: the first scene is loaded
        static void Begin()
        {
            if (T == null) return;
            if (keepWordsWhole) KeepWordsWhole();
            AddSpareFont();
            // labels enabled before the OnEnable patch existed, if the plugin came after the first scene
            int n = 0;
            foreach (var type in savedLabelTypes)
                foreach (var o in Resources.FindObjectsOfTypeAll(type))
                    if (o is Behaviour b && b.isActiveAndEnabled && b.gameObject.scene.IsValid()) { EnablePrefix(b); n++; }
            Log.LogInfo($"Checked {n} labels already in the scene");
        }

        // TextMesh Pro breaks a Korean line after any syllable unless its settings ask for the modern rules
        static void KeepWordsWhole()
        {
            try
            {
                var settings = FindUI("TMPro.TMP_Settings");
                var rule = settings == null ? null : AccessTools.PropertySetter(settings, "useModernHangulLineBreakingRules");
                if (rule == null) Log.LogWarning("TMP_Settings.useModernHangulLineBreakingRules not found: Korean lines may break in the middle of a word");
                else rule.Invoke(null, new object[] { true });
            }
            catch (Exception e) { Log.LogWarning("line breaking: " + e); }
        }

        // The Korean fonts that stand in for the game's own have no • – — −, so those signs would show as empty boxes, on Korean help
        // pages as well as in the original English. TextMesh Pro goes through this list for what a label's font lacks, and the game
        // has one more font, which has them all.
        static void AddSpareFont()
        {
            try
            {
                var settings = FindUI("TMPro.TMP_Settings"); var font = FindUI("TMPro.TMP_FontAsset");
                var fonts = settings == null ? null : AccessTools.PropertyGetter(settings, "fallbackFontAssets")?.Invoke(null, null) as System.Collections.IList;
                var spare = font == null ? null : Resources.Load("Fonts & Materials/LiberationSans SDF", font);
                if (fonts == null || spare == null) Log.LogWarning("spare font not found: bullets and dashes may show as empty boxes");
                else if (!fonts.Contains(spare)) fonts.Add(spare);
            }
            catch (Exception e) { Log.LogWarning("spare font: " + e); }
        }

        // Translate the saved text and put it on the label. Saved text may hold sprites written into the scene
        // ('Escalation <sprite name="Escalation">').
        static void EnablePrefix(Component __instance)
        {
            try
            {
                var was = Noted(__instance);
                if (was != null && was.Typed) return;
                string now = CurrentText(__instance), s = now, en = null;
                if (string.IsNullOrEmpty(s)) return;
                if (was != null && was.English && s == was.En) s = was.Ko;
                bool korean = Translator.HasHangul(s);
                if (!korean && !Worth(s)) return;   // numbers, icons
                if (was != null && s == was.Ko) en = was.En;
                var ko = s;
                // A copy made while the key was held. Once the key is up, saved text looks the same, except for icons written
                // the way the icon step does, with a colour. (The few saved texts that have those get the same Korean here.)
                if (was == null && (held || s.IndexOf("\" color=#", StringComparison.Ordinal) >= 0) && copied.TryGetValue(CopyKey(__instance, s), out var copy)) ko = copy;
                else if (Worth(s))
                {
                    ko = Quiet(s, name => Under(__instance, name));
                    if (ko != s && Worth(ko)) ko = Quiet(ko);
                    if (Translator.HasWords(ko) || ko.IndexOf('{') >= 0) ko = Shown(s, ko);
                }
                if (ko != s && was == null && Typed(__instance)) return;
                var show = ko;
                try
                {
                    en = en ?? English(s, out _, copy: true);
                    if (ko != en || was != null) show = ko == s && was == null && Typed(__instance) ? now : Side(__instance, ko, en);
                }
                finally { if (show != now) Put(__instance, show); }
            }
            catch (Exception e)
            {
                if (labelErrors++ < 5) Log?.LogWarning("saved label: " + e);
            }
        }

        // __state: the English of the text, if the game gets anything else
        static void Prefix(ref string text, out string __state)
        {
            __state = null;
            if (inEnglish || string.IsNullOrEmpty(text)) return;
            try
            {
                string given = text, en = null;
                if (held && readBack.TryGetValue(text, out var ko)) { en = text; text = ko; }
                text = T.TranslateShown(text);
                if (Translator.HasWords(text)) text = Shown(given, text);
                en = en ?? English(given, out _);
                if (text != en) __state = en;
            }
            catch (Exception e)
            {
                if (labelErrors++ < 5) Log?.LogWarning("text: " + e);
            }
        }

        // the English takes the same step, icons and all, so that it is what the game would show
        static bool inEnglish;
        static void Postfix(string __state, object[] __args, ref string __result)
        {
            if (__state == null) return;
            try
            {
                inEnglish = true;
                __args[0] = __state;
                __result = originals.Hand(__result, iconStep.Invoke(null, __args) as string, true);
            }
            catch (Exception e)
            {
                if (labelErrors++ < 5) Log?.LogWarning("English text: " + e);
            }
            finally { inEnglish = false; }
        }

        // The game joins the icons of a level's cost with ' OR ' and writes 'Cost' under an Energy icon after each
        // piece went through ReplaceTemplates. ('mmmm' is an invisible spacer.)
        const string Or = "<size=70%> OR </size>";
        static readonly Regex EnergyCost = new Regex("<voffset=[^<>]*><sprite name=\"EnergyCost\\d+\"></voffset>.*?mmmm</color>", RegexOptions.CultureInvariant);
        static void ElementTextPostfix(ref string __result)
        {
            if (string.IsNullOrEmpty(__result)) return;
            try
            {
                var given = __result;
                __result = EnergyCost.Replace(__result.Replace(Or, T.Translate(Or)), m => T.Translate(m.Value));
                __result = originals.Hand(__result, English(given, out _), true);
            }
            catch (Exception e)
            {
                if (labelErrors++ < 5) Log?.LogWarning("element text: " + e);
            }
        }

        // Only the tooltip asks for this, and it reads nothing but the title and the description. No result means that
        // Steam has not answered: the tooltip says so in a line of its own.
        static void AchievementPostfix(string id, ref object __result)
        {
            if (__result == null) return;
            try
            {
                if (!T.TryAchievement(id, out var title, out var text)) return;
                var steam = __result;
                __result = newAchievementText.Invoke(new object[] { id, title, text, false });
                originals.Hand(title, AccessTools.Property(steam.GetType(), "title")?.GetValue(steam, null) as string, true);
                originals.Hand(text, AccessTools.Property(steam.GetType(), "unachievedDescription")?.GetValue(steam, null) as string, true);
            }
            catch (Exception e)
            {
                if (labelErrors++ < 5) Log?.LogWarning("achievement: " + e);
            }
        }

        // ---------------- reports ----------------
        // A button in the menus and a key open a window in which the player can write what is wrong (report/). With it go the texts on the screen
        // and the last sentences of the game, in both languages. That part uses the game's own types. If a new version of the game lacks one of
        // them, only the reports are gone, so nothing of it may be named in another method.
        [MethodImpl(MethodImplOptions.NoInlining)]
        void TakeReports(Harmony harmony)
        {
            var key = Config.Bind("Report", "Key", KeyCode.F9, "Opens the window for reports about the Korean patch, on every screen. None turns the key off.");
            var buttons = Config.Bind("Report", "Buttons", true, "Show the button for reports about the Korean patch in the menus.");
            SpiritIslandReport.Reporter.Start(new SpiritIslandReport.Subject
            {
                Name = "한글 패치", English = "Korean Patch", Version = Info.Metadata.Version.ToString(), Log = Log, Config = Config, Key = key.Value, Buttons = buttons.Value,
                Hint = ("잘못된 번역이나 오류, 바라는 점을 자유롭게 적어 주세요.", SpiritIslandReport.Subject.Asks),
                Example = ("예) 어떤 카드에서 어떤 글이 이상한지, 무엇을 했을 때 문제가 생겼는지", "For example: which text is wrong on which card, or what you did when it went wrong"),
                Both = Both, More = LastSentences,
            }, harmony);
        }

        static KeyValuePair<string, string>? Both(Component label)
        {
            var l = Noted(label);
            return l == null || l.Typed || l.En == null ? (KeyValuePair<string, string>?)null : new KeyValuePair<string, string>(l.Ko, l.En);
        }

        static IEnumerable<KeyValuePair<string, string>> LastSentences()
        {
            string Line(string text) => SpiritIslandReport.Labels.Line(text);
            yield return new KeyValuePair<string, string>("마지막으로 나온 문장들 (새것이 아래)", string.Join("\n\n", originals.Last().Select(p => "한: " + Line(p.Key) + "\n영: " + Line(p.Value))));
        }

        // ---------------- text for the clipboard ----------------
        // The end screen copies the story of the game as Markdown. For that the game takes the lines that its story panel shows,
        // cuts the braces off their icons ('{Explorer}') and writes '**' for <b>. So each line is translated on its way there, with
        // words for the icons. The head of a turn is the game's own; it is translated when the whole text is handed over. While
        // the key for the original text is held, the game copies its English. What it copies about achievements is for the
        // developer's support and stays as it is.
        static bool story;   // the story is being copied, in Korean
        static Type journalEntry;
        static System.Reflection.PropertyInfo clipboard;   // GUIUtility.systemCopyBuffer
        void TranslateShared(Harmony harmony)
        {
            const string view = "Handelabra.SpiritIsland.View.", stays = "the story of a game is copied in English";
            const string model = "Handelabra.SpiritIsland.Engine.Model.";
            journalEntry = Find(model + "JournalEntry", "SpiritIslandEngine");
            if (Patch(harmony, model + "Journal", "SpiritIslandEngine", "GetDisplayText", stays, post: nameof(JournalPostfix))
                && Patch(harmony, view + "SharingHelper", "MainAssembly", "ShareText", stays, pre: nameof(ShareTextPrefix)))
                Patch(harmony, view + "EndGameViewController", "MainAssembly", "ExportJournalText", stays, nameof(StoryPrefix), nameof(StoryPostfix));
            Patch(harmony, view + "SharingHelper", "MainAssembly", "ShareScreenshotWithText", "the text for a screenshot of the end screen stays in English", pre: nameof(ScreenshotPrefix));
            var gui = Find("UnityEngine.GUIUtility", "UnityEngine.IMGUIModule");
            clipboard = gui == null ? null : AccessTools.Property(gui, "systemCopyBuffer");
            if (clipboard is null) Logger.LogWarning("GUIUtility.systemCopyBuffer not found: the invitation to a multiplayer game stays in English");
            else Patch(harmony, view + "MultiplayerInfoPanel", "MainAssembly", "InviteClicked", "the invitation to a multiplayer game stays in English", post: nameof(InvitePostfix));
        }

        bool Patch(Harmony harmony, string typeName, string assembly, string method, string otherwise, string pre = null, string post = null)
        {
            try
            {
                var type = Find(typeName, assembly); var target = type == null ? null : AccessTools.Method(type, method);
                if (target == null) Logger.LogWarning($"{typeName}.{method} not found: {otherwise}");
                else
                {
                    harmony.Patch(target, prefix: pre == null ? null : new HarmonyMethod(typeof(KoPlugin), pre), postfix: post == null ? null : new HarmonyMethod(typeof(KoPlugin), post));
                    return true;
                }
            }
            catch (Exception e) { Logger.LogWarning($"{method}: {otherwise}: " + e); }
            return false;
        }

        static void StoryPrefix() => story = !held;
        static void StoryPostfix() => story = false;

        // The game goes through the lines, which are Tuple<JournalEntry, string>, once. It gets a list of its own kind with the Korean ones.
        static void JournalPostfix(ref object __result)
        {
            if (!story) return;
            try
            {
                var korean = (System.Collections.IList)AccessTools.Constructor(__result.GetType()).Invoke(new object[0]);
                foreach (var line in (System.Collections.IEnumerable)__result)
                {
                    var type = line.GetType();
                    var en = AccessTools.Property(type, "Item2").GetValue(line, null) as string; var ko = Quiet(en);
                    korean.Add(ko == en ? line : AccessTools.Constructor(type, new[] { journalEntry, typeof(string) })
                        .Invoke(new[] { AccessTools.Property(type, "Item1").GetValue(line, null), T.SpellIcons(ko) }));
                }
                __result = korean;
            }
            catch (Exception e)
            {
                if (labelErrors++ < 5) Log?.LogWarning("story: " + e);
            }
        }

        static readonly Regex TurnHead = new Regex("^# Turn \\d+", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        static void ShareTextPrefix(ref string text)
        {
            if (!story || text == null) return;
            try { text = TurnHead.Replace(text, m => Quiet(m.Value)); }
            catch (Exception e)
            {
                if (labelErrors++ < 5) Log?.LogWarning("story: " + e);
            }
        }

        static void ScreenshotPrefix(ref string text)
        {
            if (held) return;
            try { text = Quiet(text); }
            catch (Exception e)
            {
                if (labelErrors++ < 5) Log?.LogWarning("screenshot text: " + e);
            }
        }

        static void InvitePostfix()
        {
            if (held) return;
            try { clipboard.SetValue(null, Quiet(clipboard.GetValue(null, null) as string), null); }
            catch (Exception e)
            {
                if (labelErrors++ < 5) Log?.LogWarning("invitation: " + e);
            }
        }

        // ---------------- the status outside the game ----------------
        // The game tells Discord what the player is doing (DiscordHelper). It writes the same on the timeline of Steam's game recording, and marks
        // what happens in a game there (TimelineHelper). That stays to be seen, so the key for the original text does not count here.
        const int DiscordRoom = 127;   // bytes of UTF-8: Discord's library keeps each text in 128, with a zero at the end
        void TranslateStatus(Harmony harmony)
        {
            const string timeline = "Handelabra.TimelineHelper", english = "the timeline of Steam's game recording stays in English";
            Patch(harmony, "DiscordManager", "MainAssembly", "UpdatePresence", "the status on Discord stays in English", pre: nameof(DiscordPrefix));
            Patch(harmony, timeline, "MainAssembly", "SetDescription", english, pre: nameof(TimelinePrefix));
            Patch(harmony, timeline, "MainAssembly", "AddEvent", english, pre: nameof(TimelineEventPrefix));
        }

        // the two lines, and what the pictures say when the mouse is on them
        static void DiscordPrefix(ref string details, ref string state, ref string largeImageText, ref string smallImageText)
        {
            details = Status(details, DiscordRoom); state = Status(state, DiscordRoom);
            largeImageText = Status(largeImageText, DiscordRoom); smallImageText = Status(smallImageText, DiscordRoom);
        }
        static void TimelinePrefix(ref string description) => description = Status(description, int.MaxValue);
        static void TimelineEventPrefix(ref string title, ref string description) { title = Status(title, int.MaxValue); description = Status(description, int.MaxValue); }

        static string Status(string text, int bytes)
        {
            var onMiss = T.OnMiss; T.OnMiss = null;
            try { return T.TranslateStatus(text, bytes); }
            catch (Exception e)
            {
                if (labelErrors++ < 5) Log?.LogWarning("status: " + e);
                return text;
            }
            finally { T.OnMiss = onMiss; }
        }

        // The East board of the thematic map gets a short name of its own. The runtime file has a line for it ('동').
        const string EastBoard = "E (East)";
        void NameEastBoard(Harmony harmony)
        {
            try
            {
                var board = Find("Handelabra.SpiritIsland.Engine.IslandBoard", "SpiritIslandEngine");
                var shortTitle = board == null ? null : AccessTools.PropertyGetter(board, "ShortTitle");
                boardIdentifier = board == null ? null : AccessTools.PropertyGetter(board, "Identifier");
                var analytics = Find("Handelabra.SpiritIsland.View.SIAnalyticsHelper", "MainAssembly");
                var parameters = analytics == null ? null : AccessTools.Method(analytics, "GetGameParameters");
                if (shortTitle == null || boardIdentifier == null || parameters == null)
                {
                    Logger.LogWarning("IslandBoard.ShortTitle or SIAnalyticsHelper.GetGameParameters not found: the East board of the thematic map is called E");
                    return;
                }
                harmony.Patch(parameters, postfix: new HarmonyMethod(typeof(KoPlugin), nameof(StatisticsPostfix)));
                harmony.Patch(shortTitle, postfix: new HarmonyMethod(typeof(KoPlugin), nameof(BoardPostfix)));
            }
            catch (Exception e) { Logger.LogWarning("East board: " + e); }
        }

        static void BoardPostfix(object __instance, ref string __result)
        {
            if (__result != "E") return;
            try { if (boardIdentifier.Invoke(__instance, null) as string == "East") __result = EastBoard; }
            catch (Exception e)
            {
                if (labelErrors++ < 5) Log?.LogWarning("board name: " + e);
            }
        }

        // 'p': the Spirits and the short names of their boards
        static void StatisticsPostfix(Dictionary<string, object> __result)
        {
            if (__result != null && __result.TryGetValue("p", out var p) && p is string s) __result["p"] = s.Replace(EastBoard, "E");
        }

        static void LabelPrefix(Component __instance, ref string value)
        {
            if (turning) return;
            try
            {
                var was = Noted(__instance);
                if (was != null && was.Typed) return;
                string given = value, now = CurrentText(__instance), ko, en;
                bool korean = given != null && Translator.HasHangul(given);
                if (!korean && !Worth(given))   // numbers, icons
                {
                    if (was != null) was.Ko = null;
                    return;
                }
                if (was != null && now != (was.English ? was.En : was.Ko)) was = null;   // the label shows something else by now
                if (korean) ko = Mixed(was != null ? was.Ko : now, given);
                else if (!held || !readBack.TryGetValue(given, out ko))
                {
                    ko = Quiet(given);
                    if (was != null && was.English) ko = Changed(was, given, ko);
                    else if (ko == given) ko = Appended(now, given) ?? given;
                    if (Translator.HasWords(ko)) ko = Shown(given, ko);
                }
                if (ko != given)
                {
                    if (was == null && Typed(__instance)) return;   // what the player types stays as typed
                    value = ko;
                }
                en = korean ? EnglishFor(was, now, given) : English(given, out _);
                if (ko == given && ko != en && was == null && Typed(__instance)) return;
                value = Side(__instance, ko, en);
            }
            catch (Exception e)
            {
                if (labelErrors++ < 5) Log?.LogWarning("label: " + e);
            }
        }

        // Korean with English in it
        static string Mixed(string now, string value) => !Worth(value) ? value : Appended(now, value) ?? Quiet(value);

        // label.text += "..."; the label already shows the first part (translated), so only what was added is looked
        // up. Null: the label holds other text, or what was added has no line of its own.
        static string Appended(string now, string value)
        {
            if (!Adds(now, value)) return null;
            var added = value.Substring(now.Length);
            var ko = Quiet(added);
            return ko == added ? null : now + ko;
        }

        static bool Adds(string now, string value) =>
            !string.IsNullOrEmpty(now) && now.Length < value.Length && value.StartsWith(now, StringComparison.Ordinal)
            && !(char.IsLetterOrDigit(now[now.Length - 1]) && char.IsLetterOrDigit(value[now.Length]));   // '1' -> '10 cards' is new text

        static System.Reflection.PropertyInfo TextProperty(object label)
        {
            var type = label.GetType();
            if (!textProps.TryGetValue(type, out var prop)) textProps[type] = prop = AccessTools.Property(type, "text");
            return prop;
        }
        static string CurrentText(object label) => TextProperty(label)?.GetValue(label, null) as string;

        // Most label text has no line of its own (names, numbers, text already translated): keep it out of
        // untranslated.txt, which lists what reached ReplaceTemplates untranslated.
        // under: for a label's saved text, tells whether the label sits under the object of a given name
        static string Quiet(string text, Func<string, bool> under = null)
        {
            var onMiss = T.OnMiss; T.OnMiss = null;
            try { return under != null ? T.TranslateSaved(text, under) : T.TranslateShown(text); }
            finally { T.OnMiss = onMiss; }
        }

        static bool Under(Component label, string name)
        {
            for (var t = label.transform; t != null; t = t.parent) if (t.name == name) return true;
            return false;
        }

        // worth a lookup: holds a word in Latin letters outside its markup. The size limit keeps the credits out
        // (one label with the whole list of names); a mixed text is looked up line by line, so its size is no matter.
        static bool Worth(string s) =>
            !string.IsNullOrEmpty(s) && Translator.HasWords(s) && (s.Length <= 4000 || Translator.HasHangul(s));

        // the label that shows what the player typed (the placeholder next to it is ordinary text)
        static bool InInputField(Component c)
        {
            if (c == null) return false;
            foreach (var t in inputFieldTypes)
            {
                var field = c.GetComponentInParent(t);
                if (field == null) continue;
                var shown = AccessTools.Property(t, "textComponent")?.GetValue(field, null);
                if (shown == null || ReferenceEquals(shown, c)) return true;
            }
            return false;
        }

        static bool Typed(Component c)
        {
            if (!InInputField(c)) return false;
            labels[c.GetInstanceID()] = new Label { Of = new WeakReference(c), Typed = true };
            return true;
        }

        // ---------------- the key that shows the English ----------------
        // A label with a translation. Ko is what it shows without the key, En what it would show without the plugin.
        // Of: the label. Holding on to it would keep a destroyed one, with all its letters and meshes, in memory.
        sealed class Label
        {
            public WeakReference Of;
            public string Ko, En;                  // null: nothing translated on it now
            public bool English /* it shows En now */, Typed /* an input field's: never touched */;
            public Behaviour Alive { get { var b = Of.Target as Behaviour; return b == null ? null : b; } }   // destroyed ones equal null
        }

        static ConfigEntry<KeyCode> originalKey;   // null: nothing to turn
        static bool held, turning, keyIgnored, keyUsed;
        static readonly Originals originals = new Originals();
        static readonly Dictionary<int, Label> labels = new Dictionary<int, Label>();   // by instance id
        static int labelLimit = 4000;
        // While labels show English, the game may read one (the help screen puts the text of each of its labels through the
        // icon step) or make a copy of one. The Korean behind it is found by that very string, and for a copy, which gets a
        // string of its own, by the label's name and text or by the text alone.
        static readonly Dictionary<object, string> readBack = new Dictionary<object, string>(new SameObject());
        static readonly Dictionary<string, string> copied = new Dictionary<string, string>();

        static void CheckKey()
        {
            if (originalKey == null) return;
            try
            {
                // Windows takes Alt+Tab away in the middle: after that the key counts again once it has been up
                bool down = originalKey.Value != KeyCode.None && KeyDown(originalKey.Value), focus = Application.isFocused;
                keyIgnored = down && (keyIgnored || !focus);
                if (held != (down && !keyIgnored)) Turn(!held);
            }
            catch (Exception e)
            {
                Log.LogWarning("The key for the original text does not work: " + e);
                originalKey = null;
                if (held) Turn(false);
            }
        }

        static bool KeyDown(KeyCode key) => Input.GetKey(key);

        static void Turn(bool english)
        {
            held = english;
            int turned = 0;
            readBack.Clear();
            if (copied.Count > 20000) copied.Clear();
            foreach (var l in new List<Label>(labels.Values))
            {
                if (l.Typed || l.Ko == null || l.English == english) continue;
                var label = l.Alive;
                if (label == null || english && !label.isActiveAndEnabled) continue;   // turned when it is enabled
                try
                {
                    if (CurrentText(label) == (english ? l.Ko : l.En)) { Put(label, Side(label, l.Ko, l.En)); turned++; }
                    else l.Ko = null;
                }
                catch (Exception e)
                {
                    if (labelErrors++ < 5) Log?.LogWarning("turning a label: " + e);
                }
            }
            if (keyUsed) return;
            keyUsed = true;
            Log.LogInfo($"{originalKey.Value} is down: {turned} labels show the original English");
        }

        static Label Noted(Component label) => labels.TryGetValue(label.GetInstanceID(), out var l) && (l.Typed || l.Ko != null) ? l : null;

        static void Put(object label, string text)
        {
            turning = true;
            try { TextProperty(label).SetValue(label, text, null); }
            finally { turning = false; }
        }

        // notes both texts of a label and gives the one it has to show now
        static string Side(Component label, string ko, string en)
        {
            var id = label.GetInstanceID();
            labels.TryGetValue(id, out var l);
            if (ko == en)
            {
                if (l != null) l.Ko = null;
                return ko;
            }
            if (l == null)
            {
                if (labels.Count >= labelLimit) DropDestroyed();
                labels[id] = l = new Label { Of = new WeakReference(label) };
            }
            l.Ko = ko = originals.Hand(ko, en, false); l.En = en; l.English = held;
            if (!held) return ko;
            readBack[en] = ko;
            copied[CopyKey(label, en)] = copied[en] = ko;
            return en;
        }

        // A text that is not (or not well) translated may be one that a label showed while the key was held: after the icon
        // step no line of the runtime file fits it any more.
        static string Shown(string text, string ko) => copied.TryGetValue(text, out var shown) ? shown : ko;

        static string CopyKey(Component label, string text) => label.name.Replace("(Clone)", "") + "\n" + text;

        static void DropDestroyed()
        {
            foreach (var id in new List<int>(labels.Keys)) if (labels[id].Alive == null) labels.Remove(id);
            labelLimit = Math.Max(4000, labels.Count * 2);
        }

        static string English(string text, out bool all, bool copy = false)
        {
            var en = originals.English(text, copy, out all);
            if (!all)
                foreach (var l in labels.Values)
                    if (l.Ko == text) { all = true; en = l.En; break; }   // the text of another label
            return en.Replace(EastBoard, "E");
        }

        // the English of a Korean text for a label. now: what the label shows; was: the two texts it had, if it had two
        static string EnglishFor(Label was, string now, string value)
        {
            if (was != null && ReferenceEquals(value, now)) return was.En;
            if (originals.Handed(value, out var en)) return en;
            var front = was != null ? was.Ko : now;
            var added = Adds(front, value) ? value.Substring(front.Length) : null;   // label.text += "..."
            if (added != null && Translator.HasHangul(added)) added = null;
            if (added != null && was != null) return was.En + added;
            en = English(value, out bool all);
            return all || added == null ? en : English(front, out _, copy: true) + added;
        }

        // The game reads a label while it shows English, changes the text and puts it back: the Korean gets the same change.
        // ko: the Korean of the new text as a whole, for a text that is no such change
        static string Changed(Label was, string value, string ko)
        {
            if (value.Length > was.En.Length && value.Replace(Environment.NewLine, "") == was.En) return was.Ko;   // see LandPostfix
            if (!Adds(was.En, value)) return ko;
            var added = value.Substring(was.En.Length);
            bool other = !Translator.HasWords(ko) && Translator.HasWords(added) && added[0] != '\n';   // 'Fear' and then 'Fear Card'
            return other ? ko : Mixed(was.Ko, was.Ko + added);
        }

        // The ocean of a thematic board shows the board's name. The game writes 'NorthWest' and then breaks the line after
        // 'North' if the label has a 'th' in it, which the Korean does not have (and does not need).
        void BreakBoardNames(Harmony harmony)
        {
            try
            {
                var land = Find("Handelabra.SpiritIsland.View.LandView3D", "MainAssembly");
                var configure = land == null ? null : AccessTools.DeclaredMethod(land, "Configure");
                landNumber = land == null ? null : AccessTools.Field(land, "LandNumberLabel");
                if (configure == null || landNumber == null) Logger.LogWarning("LandView3D.Configure not found: the original names of thematic boards have no line break");
                else harmony.Patch(configure, postfix: new HarmonyMethod(typeof(KoPlugin), nameof(LandPostfix)));
            }
            catch (Exception e) { Logger.LogWarning("board names: " + e); }
        }

        static void LandPostfix(object __instance)
        {
            try
            {
                var label = landNumber.GetValue(__instance) as Component;
                var l = label == null ? null : Noted(label);
                if (l == null || l.Typed || l.English || !l.En.Contains("th")) return;
                l.En = l.En.Insert(5, Environment.NewLine);
                originals.Change(l.Ko, l.En);
            }
            catch (Exception e)
            {
                if (labelErrors++ < 5) Log?.LogWarning("board name: " + e);
            }
        }

        // ---------------- lists in the order of their names ----------------
        // The game puts spirits and cards in the order of their English titles. These lists get the order of the Korean ones before
        // anything is shown, so that a click and the arrows of the full-size view still open what they should:
        //  - The card library, CardBrowserViewController. ShowCards (prefix): all cards of a tab. ShowPage (prefix): the pages, one for
        //    each spirit. ShowSpiritsForIndex (transpiler): the page with all spirits. A click on the third one opens the page of the
        //    third spirit, so they are taken from the pages.
        //  - NewGameSpiritContainer.Sort (prefix, finalizer): the spirits to choose from. Whatever they are sorted by, the game settles
        //    the rest by their order in GameConstants.AvailableSpirits, and that is the Korean one while Sort runs.
        //  - _optionIdentifiers of NewGameAdversarySelector and NewGameScenarioSelector (postfix): the two drop-down lists of the same
        //    screen. The game takes what was chosen by its number from the same list.
        //  - LocationView.SortCards (postfix): a pile that is opened during a game, and the cards to choose from when a Spirit gains one.
        //  - StatisticsPanel.AddStatRows (prefix, finalizer): the table of statistics in the main menu. It has a row for each spirit, aspect,
        //    adversary and scenario in the lists of GameConstants, and those have the Korean order while the table is filled.
        const string View = "Handelabra.SpiritIsland.View.", Engine = "Handelabra.SpiritIsland.Engine.", Definitions = Engine + "Model.Definitions.";
        static System.Reflection.PropertyInfo cardTitle, cardModel, cardIsPower, cardIsMajor;   // of CardController
        static System.Reflection.FieldInfo libraryPages;       // CardBrowserViewController._pages: ("Spirit", null), ("Spirit", identifier), ("PowerCard", null)...
        static System.Reflection.FieldInfo[] newGameLists, tableLists;   // of GameConstants: AvailableSpirits; that, AvailableAspects, AvailableAdversaries, AvailableScenarios
        static System.Reflection.FieldInfo byTitle, asHand, toGain, turnedRound;   // how a LocationView sorts: OrderAlphabetically, HandOrder, OrderForGainCard, ReverseOrder
        static System.Reflection.MethodInfo allSpirits;        // DLCHelper.AllPlayableSpiritIdentifiers
        static System.Reflection.MethodInfo libraryCards, pileCards;   // LibraryCards and PileCards for lists of CardController
        static Func<string, string> spiritTitle, adversaryTitle, scenarioTitle;
        static Func<string, string>[] newGameTitles, tableTitles;   // what these lists are sorted by
        static List<KeyValuePair<string, string>> pages;       // of the library that was opened last
        static bool indexFollows;

        void SortLists(Harmony harmony)
        {
            foreach (var part in new Action<Harmony>[] { SortCards, SortLibrarySpirits, SortNewGame, SortStatistics })
            {
                try { part(harmony); }
                catch (Exception e) { Logger.LogWarning("order of the lists: " + e); }
            }
        }

        void SortCards(Harmony harmony)
        {
            const string stay = "cards stay in the order of their English titles";
            var card = Find(Engine + "Controller.CardController", "SpiritIslandEngine");
            if (card != null)
            {
                cardTitle = AccessTools.Property(card, "Title");
                cardModel = AccessTools.Property(card, "Card");
                cardIsPower = AccessTools.Property(card, "IsPowerCard");
                cardIsMajor = AccessTools.Property(card, "IsMajorPowerCard");
            }
            if (cardTitle is null || cardModel is null || cardIsPower is null || cardIsMajor is null) { Logger.LogWarning("CardController or its properties not found: " + stay); return; }
            libraryCards = AccessTools.Method(typeof(KoPlugin), nameof(LibraryCards)).MakeGenericMethod(card);
            pileCards = AccessTools.Method(typeof(KoPlugin), nameof(PileCards)).MakeGenericMethod(card);
            Patch(harmony, View + "CardBrowserViewController", "MainAssembly", "ShowCards", "in the card library " + stay, pre: nameof(CardsPrefix));
            var pile = Find(View + "LocationView", "MainAssembly");
            if (pile != null)
            {
                byTitle = AccessTools.Field(pile, "OrderAlphabetically");
                asHand = AccessTools.Field(pile, "HandOrder");
                toGain = AccessTools.Field(pile, "OrderForGainCard");
                turnedRound = AccessTools.Field(pile, "ReverseOrder");
            }
            if (byTitle is null || asHand is null || toGain is null || turnedRound is null) Logger.LogWarning("LocationView or its fields not found: in piles " + stay);
            else Patch(harmony, View + "LocationView", "MainAssembly", "SortCards", "in piles " + stay, post: nameof(PilePostfix));
        }

        void SortLibrarySpirits(Harmony harmony)
        {
            const string library = View + "CardBrowserViewController", stay = ": the spirits in the card library stay in the order of their English names";
            var type = Find(library, "MainAssembly"); var dlc = Find(View + "DLCHelper", "MainAssembly");
            libraryPages = type == null ? null : AccessTools.Field(type, "_pages");
            allSpirits = dlc == null ? null : AccessTools.PropertyGetter(dlc, "AllPlayableSpiritIdentifiers");
            var index = type == null ? null : AccessTools.Method(type, "ShowSpiritsForIndex");
            spiritTitle = SpiritTitles();
            if (libraryPages is null || allSpirits is null || index is null || spiritTitle is null) { Logger.LogWarning("the pages of the library or its list of spirits not found" + stay); return; }
            harmony.Patch(AccessTools.EnumeratorMoveNext(index), transpiler: new HarmonyMethod(typeof(KoPlugin), nameof(IndexTranspiler)));
            if (indexFollows) Patch(harmony, library, "MainAssembly", "ShowPage", stay.Substring(2), pre: nameof(PagePrefix));
            else Logger.LogWarning("ShowSpiritsForIndex does not ask for the spirits" + stay);
        }

        void SortNewGame(Harmony harmony)
        {
            const string stay = " stay in the order of their English names on the new-game screen";
            var spirits = Find(View + "NewGameSpiritContainer", "MainAssembly");
            var sort = spirits == null ? null : AccessTools.Method(spirits, "Sort");
            newGameLists = GameLists("AvailableSpirits");
            newGameTitles = new[] { SpiritTitles() };
            if (sort is null || newGameLists.Contains(null) || newGameTitles.Contains(null)) Logger.LogWarning("NewGameSpiritContainer.Sort or GameConstants.AvailableSpirits not found: spirits" + stay);
            else harmony.Patch(sort, prefix: new HarmonyMethod(typeof(KoPlugin), nameof(NewGamePrefix)), finalizer: new HarmonyMethod(typeof(KoPlugin), nameof(ListsFinalizer)));

            adversaryTitle = Titles("AdversaryDefinition", "ShortTitle");
            scenarioTitle = Titles("ScenarioDefinition", "Title");
            foreach (var kind in new[] { "Adversary", "Scenario" })
            {
                var list = Find(View + "NewGame" + kind + "Selector", "MainAssembly");
                var options = list == null ? null : AccessTools.DeclaredPropertyGetter(list, "_optionIdentifiers");
                if (options is null || (kind == "Adversary" ? adversaryTitle : scenarioTitle) is null) Logger.LogWarning($"the {kind} list not found: its lines{stay}");
                else harmony.Patch(options, postfix: new HarmonyMethod(typeof(KoPlugin), kind == "Adversary" ? nameof(AdversariesPostfix) : nameof(ScenariosPostfix)));
            }
        }

        void SortStatistics(Harmony harmony)
        {
            var panel = Find(View + "StatisticsPanel", "MainAssembly");
            var rows = panel == null ? null : AccessTools.Method(panel, "AddStatRows");
            tableLists = GameLists("AvailableSpirits", "AvailableAspects", "AvailableAdversaries", "AvailableScenarios");
            tableTitles = new[] { SpiritTitles(), SpiritTitles(), Titles("AdversaryDefinition", "Title"), Titles("ScenarioDefinition", "Title") };
            if (rows is null || tableLists.Contains(null) || tableTitles.Contains(null)) Logger.LogWarning("StatisticsPanel.AddStatRows or the lists of GameConstants not found: the statistics stay in the order of their English names");
            else harmony.Patch(rows, prefix: new HarmonyMethod(typeof(KoPlugin), nameof(TablePrefix)), finalizer: new HarmonyMethod(typeof(KoPlugin), nameof(ListsFinalizer)));
        }

        static System.Reflection.FieldInfo[] GameLists(params string[] names)
        {
            var constants = Find(View + "GameConstants", "MainAssembly");
            return names.Select(name => constants == null ? null : AccessTools.Field(constants, name)).ToArray();
        }

        // The Korean title for the identifier of an adversary or scenario ('TheKingdomOfSweden'). Null: the game has no such thing any more.
        static Func<string, string> Titles(string kind, string property)
        {
            var type = Find(Definitions + kind, "SpiritIslandEngine"); var find = Definition(type);
            var title = type == null ? null : AccessTools.Property(type, property);
            if (find is null || title is null) return null;
            return identifier => { var found = find(identifier); return found == null ? "" : Korean(title.GetValue(found, null)); };
        }

        // The same for spirits ('LightningsSwiftStrike') and their aspects ('LightningsSwiftStrike_Wind'): with an aspect it is 'spirit (aspect)', as in the game.
        static Func<string, string> SpiritTitles()
        {
            var type = Find(Definitions + "SpiritDefinition", "SpiritIslandEngine"); var aspect = Find(Definitions + "AspectDefinition", "SpiritIslandEngine");
            var find = Definition(type);
            if (find is null || aspect == null) return null;
            var title = AccessTools.Property(type, "Title"); var aspects = AccessTools.Property(type, "AspectDefinitions");
            var name = AccessTools.Property(aspect, "Identifier"); var aspectTitle = AccessTools.Property(aspect, "Title");
            if (title is null || aspects is null || name is null || aspectTitle is null) return null;
            return identifier =>
            {
                var parts = identifier.Split('_'); var found = find(parts[0]);
                if (found == null) return "";
                var text = Korean(title.GetValue(found, null));
                if (parts.Length > 1)
                    foreach (var a in (System.Collections.IEnumerable)aspects.GetValue(found, null))
                        if ((string)name.GetValue(a, null) == parts[1]) text += " (" + Korean(aspectTitle.GetValue(a, null)) + ")";
                return text;
            };
        }

        static Func<string, object> Definition(Type kind)
        {
            var cache = Find(Definitions + "DefinitionCache", "SpiritIslandEngine");
            var find = cache == null || kind == null ? null : AccessTools.Method(cache, "FindDefinitionByIdentifier")?.MakeGenericMethod(kind);
            if (find is null) return null;
            return identifier => find.Invoke(null, new object[] { identifier });
        }

        // Korean syllables have the order of the alphabet by their numbers, and a space comes before them.
        static readonly StringComparer Alphabet = StringComparer.Ordinal;
        static string Korean(object title)
        {
            var text = title as string ?? "";
            try { return text.Length > 0 ? Quiet(text) : ""; }
            catch (Exception e) { Unsorted(e); return text; }
        }
        static string Title(object card) => Korean(cardTitle.GetValue(card, null));
        static bool Is(System.Reflection.PropertyInfo what, object card) => (bool)what.GetValue(card, null);
        static void Unsorted(Exception e)
        {
            if (labelErrors++ < 5) Log?.LogWarning("order of a list: " + e);
        }

        static void CardsPrefix(ref object cards)
        {
            try { cards = libraryCards.Invoke(null, new[] { cards }); }
            catch (Exception e) { Unsorted(e); }
        }

        // T: CardController. Minor before Major Powers, then Blight, Fear, Events: each kind is sorted on its own. Terror Levels and Invader
        // cards are not in the order of their titles.
        static IEnumerable<T> LibraryCards<T>(IEnumerable<T> cards) =>
            cards.GroupBy(c => cardModel.GetValue(c, null).GetType().Name + Is(cardIsMajor, c))
                .SelectMany(kind => kind.Key.StartsWith("TerrorLevel", StringComparison.Ordinal) || kind.Key.StartsWith("Invader", StringComparison.Ordinal) ? kind : (IEnumerable<T>)kind.OrderBy(c => Title(c), Alphabet)).ToList();

        static void PilePostfix(object __instance, ref object __result)
        {
            try
            {
                bool all = (bool)byTitle.GetValue(__instance), gain = !all && !(bool)asHand.GetValue(__instance) && (bool)toGain.GetValue(__instance);
                if (__result != null && (all || gain)) __result = pileCards.Invoke(null, new[] { __result, gain, turnedRound.GetValue(__instance) });
            }
            catch (Exception e) { Unsorted(e); }
        }

        // Like the game's, this list is sorted whenever it is gone through: the cards in it can change after it was made. The cards to gain
        // are Minor before Major Powers; others that are shown in the same place come last, as they lie.
        static IEnumerable<T> PileCards<T>(IEnumerable<T> cards, bool gain, bool reversed)
        {
            if (reversed) cards = cards.Reverse();
            var sorted = cards.OrderBy(c => !gain ? 0 : !Is(cardIsPower, c) ? 2 : Is(cardIsMajor, c) ? 1 : 0).ThenBy(c => gain && !Is(cardIsPower, c) ? "" : Title(c), Alphabet);
            return reversed ? sorted.Reverse() : sorted;
        }

        static bool OfSpirit(KeyValuePair<string, string> page) => page.Key == "Spirit" && page.Value != null;

        static void PagePrefix(object __instance)
        {
            try
            {
                var all = libraryPages.GetValue(__instance) as List<KeyValuePair<string, string>>;
                if (all == null || all == pages) return;
                pages = all;   // before they are sorted: the page with all spirits has to have the order of the pages, whatever that is
                SortPages(all);
            }
            catch (Exception e) { Unsorted(e); }
        }

        // What an expansion brings has aspects as well, of any spirit ('Thunderspeaker_Tactician'). They come after its spirits.
        static void SortPages(List<KeyValuePair<string, string>> all)
        {
            var sorted = all.Where(OfSpirit).OrderBy(p => p.Value.IndexOf('_') >= 0).ThenBy(p => spiritTitle(p.Value), Alphabet).ToList();
            for (int i = 0, n = 0; i < all.Count; i++) if (OfSpirit(all[i])) all[i] = sorted[n++];
        }

        static IEnumerable<CodeInstruction> IndexTranspiler(IEnumerable<CodeInstruction> code)
        {
            var all = new List<CodeInstruction>(code);
            foreach (var c in all)
                if (c.Calls(allSpirits)) { c.operand = AccessTools.Method(typeof(KoPlugin), nameof(SpiritsOnPages)); indexFollows = true; }
            return all;
        }

        static IEnumerable<string> SpiritsOnPages() => pages != null ? pages.Where(OfSpirit).Select(p => p.Value).ToList() : (IEnumerable<string>)allSpirits.Invoke(null, null);

        static void NewGamePrefix(ref Action __state) => __state = Reorder(newGameLists, newGameTitles);
        static void TablePrefix(object game, ref Action __state)
        {
            if (game == null) __state = Reorder(tableLists, tableTitles);   // otherwise it is the table after a game: only those who played
        }
        static void ListsFinalizer(Action __state) => __state?.Invoke();

        // Puts lists of GameConstants in the Korean order; what it returns undoes that. The entries change places, not the lists: one of
        // them is readonly, and the game's compiled code may not look at such a field again.
        static Action Reorder(System.Reflection.FieldInfo[] lists, Func<string, string>[] titles)
        {
            Action undo = null;
            try
            {
                for (int i = 0; i < lists.Length; i++)
                {
                    var list = (string[])lists[i].GetValue(null);
                    var before = (string[])list.Clone();
                    var sorted = InOrder(list, titles[i]);
                    undo += () => before.CopyTo(list, 0);
                    sorted.CopyTo(list);
                }
            }
            catch (Exception e) { Unsorted(e); }
            return undo;
        }

        static void AdversariesPostfix(ref IEnumerable<string> __result) => Options(ref __result, adversaryTitle);
        static void ScenariosPostfix(ref IEnumerable<string> __result) => Options(ref __result, scenarioTitle);
        static void Options(ref IEnumerable<string> identifiers, Func<string, string> title)
        {
            try { if (identifiers != null) identifiers = InOrder(identifiers, title); }
            catch (Exception e) { Unsorted(e); }
        }

        static List<string> InOrder(IEnumerable<string> identifiers, Func<string, string> title) => identifiers.OrderBy(title, Alphabet).ToList();
    }
}
