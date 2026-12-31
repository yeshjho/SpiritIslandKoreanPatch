// What goes along with the player's words, gathered from the game. Each of these things is asked for on its own: what a new version of the game no
// longer tells is missing, and the rest still comes.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using Handelabra;
using Handelabra.SpiritIsland.Engine.Model;
using Handelabra.SpiritIsland.View;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpiritIslandReport
{
    /// <summary>What was there when the player opened the window.</summary>
    internal sealed class Moment
    {
        public string Opened, Under;
        /// <summary>The plugin the player was looking at.</summary>
        public Subject Now;
        public List<Seen> Texts = new List<Seen>();
        public DateTimeOffset Time;
    }

    internal static class Contents
    {
        /// <summary>file: one that goes along, after its Write. null: none.</summary>
        public static Letter Write(Subject subject, string words, Moment moment, bool log, Enclosure file)
        {
            var names = Known();
            var facts = new List<KeyValuePair<string, string>>(); var parts = new List<KeyValuePair<string, string>>();
            void Fact(string name, Func<string> tell) => facts.Add(new KeyValuePair<string, string>(name, Tell(tell, names)));
            void Part(string name, Func<string> tell) => parts.Add(new KeyValuePair<string, string>(name, Tell(tell, names)));

            Fact("플러그인", () => subject.Name + " " + subject.Version);
            Fact("게임", () => BuildInfo.VersionString);
            Fact("화면", () => string.Join(", ", Enumerable.Range(0, SceneManager.sceneCount).Select(i => SceneManager.GetSceneAt(i).name)) + (moment.Now == null ? "" : $", {moment.Now.Name} 중") + " (" + moment.Opened + ")");
            Fact("마우스 밑", () => moment.Under);
            Fact("판", Game);
            if (subject.Facts != null) foreach (var more in Few(subject.Facts)) Fact(more.Key, () => more.Value);
            if (file != null) Fact("파일", () => file.Error != null ? throw file.Error : $"{file.Name}, {file.Size:N0}바이트");
            Fact("창", () => $"{Screen.width}x{Screen.height}" + (Screen.fullScreen ? ", 전체 화면" : ""));
            Fact("컴퓨터", () => $"{SystemInfo.operatingSystem}, {SystemInfo.graphicsDeviceType}, Unity {Application.unityVersion}");
            Fact("때", () => moment.Time.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture) + $", 게임을 켠 지 {Time.realtimeSinceStartup / 60:0}분");
            Fact("바꾼 설정", () => subject.Config == null ? null : string.Join("\n", subject.Config.Where(c => !Equals(c.Value.BoxedValue, c.Value.DefaultValue)).Select(c => $"{c.Key.Section}.{c.Key.Key} = {c.Value.GetSerializedValue()}")));
            Fact("켜진 플러그인", () => string.Join("\n", Chainloader.PluginInfos.Values.Select(p => p.Metadata.Name + " " + p.Metadata.Version)));
            Fact("패처", () => string.Join("\n", Directory.GetFiles(Paths.PatcherPluginPath, "*.dll", SearchOption.AllDirectories).Select(f => AssemblyName.GetAssemblyName(f)).Select(a => a.Name + " " + a.Version.ToString(3))));

            parts.Add(new KeyValuePair<string, string>($"화면의 글 ({moment.Texts.Count}개)", Labels.List(moment.Texts, names)));
            if (subject.More != null) foreach (var more in Few(subject.More)) Part(more.Key, () => more.Value);
            if (log)
            {
                Part("게임의 오류", () => LogRecorder.IsRecording() ? LogRecorder.GetErrorLogText() : null);
                Part("LogOutput.log", Log);
            }
            var files = file?.Letters == null ? new KeyValuePair<string, string>[0] : new[] { new KeyValuePair<string, string>($"파일 {file.Name} ({file.Size}바이트)", file.Letters) };
            return new Letter(subject.Name, words, facts, parts, files);
        }

        /// <summary>What the plugin tells, as far as it gets.</summary>
        private static List<KeyValuePair<string, string>> Few(Func<IEnumerable<KeyValuePair<string, string>>> tell)
        {
            var told = new List<KeyValuePair<string, string>>();
            try { foreach (var one in tell()) told.Add(one); }
            catch (Exception e) { told.Add(new KeyValuePair<string, string>("플러그인이 말하는 것", $"(알 수 없음: {e.GetType().Name}, {e.Message})")); }
            return told;
        }

        private static string Tell(Func<string> tell, Names names)
        {
            try { var told = tell(); return string.IsNullOrEmpty(told) ? null : names.Hide(told); }
            catch (Exception e) { return "(알 수 없음: " + names.Hide(e.GetType().Name + ", " + e.Message) + ")"; }
        }

        /// <summary>In the game's own names, as they stand in its files.</summary>
        private static string Game()
        {
            var view = UnityEngine.Object.FindObjectOfType<GameViewController>(); var controller = view == null ? null : view.GetGameController(); var game = controller?.Game;
            if (game == null) return null;
            var told = new List<string> { MultiplayerManager.IsInRoom ? $"멀티플레이 ({MultiplayerManager.PlayersInCurrentRoom.Count}명)" : "혼자", string.Join(", ", game.Spirits.Select(s => s.TitleWithAspect)) };
            told.AddRange(game.Adversaries.Select(a => a.Title + (a.Level is int level ? $" {level}단계" : "")));
            if (game.Scenario != null) told.Add(game.Scenario.Title);
            if (game.State != null) told.Add($"{game.TurnIndex + 1}턴 {game.State.Title}");
            return string.Join("; ", told);
        }

        /// <summary>The log file: of a very long one the beginning and the end, which is more than a report has room for.</summary>
        private static string Log()
        {
            const int much = 1 << 20;
            foreach (var disk in BepInEx.Logging.Logger.Listeners.OfType<DiskLogListener>()) disk.LogWriter?.Flush();
            using (var file = new FileStream(Path.Combine(Paths.BepInExRootPath, "LogOutput.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                string Read(int bytes) { var buffer = new byte[bytes]; int n = 0, got; while (n < bytes && (got = file.Read(buffer, n, bytes - n)) > 0) n += got; return Encoding.UTF8.GetString(buffer, 0, n); }
                if (file.Length <= 2 * much) return Read((int)file.Length);
                string start = Read(much / 4); file.Position = file.Length - much; string end = Read(much);
                return start.Substring(0, start.LastIndexOf('\n') + 1) + end.Substring(end.IndexOf('\n') + 1);
            }
        }

        private static Names Known()
        {
            var players = new List<string>();
            void Add(Func<IEnumerable<string>> tell) { try { players.AddRange(tell().Where(n => !string.IsNullOrEmpty(n))); } catch (Exception) { } }        // not on Steam, never in a game with others
            Add(() => new[] { Social.localUser.userName });
            Add(() => MultiplayerManager.PlayersEverInCurrentRoom.Values.Select(p => p.NickName));
            Add(() => new[] { MultiplayerManager.LocalPlayer?.NickName });
            foreach (var plugin in Subjects.There) if (plugin.Players != null) Add(plugin.Players);
            return new Names(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.UserName, Environment.MachineName, players);
        }
    }
}
