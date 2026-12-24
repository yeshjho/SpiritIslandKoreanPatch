// BepInEx 5 preloader patcher (its place is BepInEx\patchers): once at every start of the game it looks for a newer release of the
// Korean patch on GitHub and, if the player agrees, puts it in place. BepInEx calls Initialize() before it opens anything in
// BepInEx\plugins, so the new files are in use right away. Nothing of the game or of Unity is used here: the updater has to go on
// working when an update of the game breaks the patch. Whatever goes wrong, the game starts with what is installed.
// The updater is a DLL of its own: deleting it turns the updates off and leaves the patch as it is.
//
// A release has two files with fixed names (tools/release.sh makes them):
//   version.txt         'version: 1.2.0', 'sha256: ...' (of the zip), what earlier versions have changed, line by line ('1.1.9: - ...'),
//                       an empty line, then what this one has changed, in Korean. Up to 1.1.0 the updater shows only this last part.
//   SpiritIslandKo.zip  what players download by hand. The updater takes the folder that holds SpiritIslandKo.dll, the folders of the
//                       other plugins in the zip (font, word wrap, menu) as far as the player still has them, wherever the player
//                       has put all these folders, and itself if there is a new SpiritIslandKoUpdater.dll; the rest is left out.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Mono.Cecil;

namespace SpiritIslandKoUpdater
{
    public static class Patcher
    {
        const string Releases = "https://github.com/yeshjho/SpiritIslandKoreanPatch/releases/latest/download/";
        const string Title = "정령섬 한글 패치";

        // BepInEx takes a class for a patcher only if it has these two. No DLL of the game is changed.
        public static IEnumerable<string> TargetDLLs => new string[0];
        public static void Patch(AssemblyDefinition assembly) { }

        public static void Initialize()
        {
            var log = Logger.CreateLogSource("Spirit Island Korean Updater");
            bool agreed = false;
            try
            {
                var settings = new ConfigFile(Path.Combine(Paths.ConfigPath, "yeshjho.spiritisland.ko.updater.cfg"), true);
                var ask = settings.Bind("Update", "Ask", true, "true: 새 버전이 나오면 업데이트할지 물어본다. false: 묻지 않고 바로 업데이트한다.\n업데이트를 아예 끄려면 BepInEx\\patchers 폴더에서 SpiritIslandKoUpdater.dll을 지운다.");
                var address = settings.Bind("Update", "Address", "", "새 버전을 찾을 주소. 비워 두면 원래 주소를 쓴다. 시험할 때만 적는다.");
                string from = address.Value.Trim();
                if (from == "") from = Releases;
                if (!from.EndsWith("/", StringComparison.Ordinal)) from += "/";
                new Updater
                {
                    Plugins = Paths.PluginPath,
                    Patchers = Paths.PatcherPluginPath,
                    Look = name => InTime(5000, () => Download(from + name, 64 << 10, 3000, 5000)),
                    Fetch = name => Download(from + name, 100 << 20, 15000, 300000),
                    Agree = (now, release) => !ask.Value || (agreed = Ask(Question(now, release))),
                    Log = text => log.LogInfo(text),
                }.Run();
            }
            catch (Exception e)
            {
                log.LogWarning("no update: " + e.Message);
                log.LogDebug(e);
                if (agreed) Tell($"업데이트하지 못했습니다. 지금 버전으로 게임을 시작합니다.\n\n까닭은 BepInEx 폴더의 LogOutput.log에 적어 두었습니다.\n({e.Message})");
            }
        }

        // what differs between Windows (also that of Proton) and a Mac
        static byte[] Download(string address, int maxSize, int wait, int most) => Mac.Here ? Mac.Download(address, maxSize, wait, most) : Windows.Download(address, maxSize, wait, most);
        static bool Ask(string text) => Mac.Here ? Mac.Ask(Title, text) : Windows.Ask(Title, text);
        static void Tell(string text) { if (Mac.Here) Mac.Tell(Title, text); else Windows.Tell(Title, text); }

        static string Question(Version now, Release release)
        {
            string changes = release.ChangesSince(now);
            return $"한글 패치 새 버전이 나왔습니다.\n\n지금 버전: {now}\n새 버전: {release.Version}\n\n"
                + (changes == "" ? "" : $"바뀐 점\n{changes}\n\n")
                + "지금 업데이트할까요?\n'아니요'를 누르면 지금 버전으로 게임을 시작하고, 다음에 켤 때 다시 물어봅니다.";
        }

        // Runs the work on a thread of its own and gives up waiting after a while: a bad connection must not keep the game from starting.
        static byte[] InTime(int milliseconds, Func<byte[]> work)
        {
            byte[] result = null; Exception error = null;
            var thread = new Thread(() => { try { result = work(); } catch (Exception e) { error = e; } }) { IsBackground = true };
            thread.Start();
            if (!thread.Join(milliseconds)) throw new IOException("no answer in time");
            if (error != null) throw new IOException(error.Message, error);
            return result;
        }
    }

    // version.txt of a release
    sealed class Release
    {
        const int Room = 25, Row = 45;   // a message box cannot scroll: the rows there are for the changes, and the letters that surely fit in one

        public Version Version; public string Sha256 = "";
        readonly List<KeyValuePair<Version, string>> changes = new List<KeyValuePair<Version, string>>();   // line by line, with the version that has made it

        public static Release Parse(byte[] file)
        {
            var release = new Release();
            var lines = Encoding.UTF8.GetString(file).TrimStart('\uFEFF').Replace("\r", "").Split('\n');
            int i = 0;
            for (; i < lines.Length && lines[i].Trim() != ""; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon < 0) continue;
                string name = lines[i].Substring(0, colon).Trim(), value = lines[i].Substring(colon + 1).Trim();
                if (name == "version") release.Version = new Version(value);
                else if (name == "sha256") release.Sha256 = value.ToLowerInvariant();
                else if (IsNumber(name)) release.changes.Add(new KeyValuePair<Version, string>(new Version(name), value));
            }
            if (release.Version == null || release.Sha256.Length != 64) throw new InvalidDataException("version.txt of the release is not complete");
            string notes = string.Join("\n", lines.Skip(i).ToArray()).Trim();
            if (notes != "") release.changes.AddRange(notes.Split('\n').Select(line => new KeyValuePair<Version, string>(release.Version, line)));
            return release;
        }

        static bool IsNumber(string name)   // 1.2.0
        {
            var parts = name.Split('.');
            return parts.Length == 3 && parts.All(p => p != "" && p.All(c => c >= '0' && c <= '9'));
        }

        // What the player gets with this release: the changes of every version after the installed one, the newest version first, each
        // under its number if there are several.
        public string ChangesSince(Version installed)
        {
            var news = changes.Where(c => c.Key > installed).OrderByDescending(c => c.Key).ToList();   // the lines of one version keep their order
            bool several = news.Count > 0 && news[0].Key != news[news.Count - 1].Key;
            var lines = new List<string>();
            for (int i = 0; i < news.Count; i++)
            {
                if (several && (i == 0 || news[i].Key != news[i - 1].Key))
                {
                    if (i > 0) lines.Add("");
                    lines.Add($"[{news[i].Key}]");
                }
                lines.Add(news[i].Value);
            }
            int shown = 0;
            for (int room = Room; shown < lines.Count && (room -= 1 + lines[shown].Length / Row) >= 0;) shown++;
            return string.Join("\n", lines.Take(shown).ToArray()) + (shown < lines.Count ? "\n…" : "");
        }
    }

    sealed class Updater
    {
        const string PluginId = "yeshjho.spiritisland.ko", PluginFile = "SpiritIslandKo.dll", UpdaterFile = "SpiritIslandKoUpdater.dll";
        const string New = ".korean-new", Old = ".korean-old";   // endings no other mod uses

        public string Plugins, Patchers;                         // BepInEx\plugins, BepInEx\patchers
        public Func<string, byte[]> Look, Fetch;                 // a file of the newest release by its name: a short one quickly, a long one patiently
        public Func<Version, Release, bool> Agree;               // installed version, new release
        public Action<string> Log;

        public void Run()
        {
            TidyUp(Plugins, PluginFile);
            TidyUp(Patchers, UpdaterFile);
            string plugin = null; Version installed = null;
            foreach (string dll in Files(Plugins, PluginFile))
            {
                var p = PluginInfo.Read(File.ReadAllBytes(dll));
                if (p != null && p.Id == PluginId && (installed == null || p.Version > installed)) { plugin = dll; installed = p.Version; }   // of two copies BepInEx loads the newer one
            }
            if (plugin == null) { Log("the Korean patch is not installed"); return; }

            var release = Release.Parse(Look("version.txt"));
            if (release.Version <= installed) { Log($"{installed} is the newest version"); return; }
            if (!Agree(installed, release)) { Log($"{release.Version} is there, but the player stays with {installed}"); return; }

            byte[] zip = Fetch("SpiritIslandKo.zip");
            string hash = string.Concat(new SHA256Managed().ComputeHash(zip).Select(b => b.ToString("x2")).ToArray());
            if (hash != release.Sha256) throw new InvalidDataException("the download is damaged");
            byte[] updater;
            var files = Place(Zip.Read(zip), Path.GetDirectoryName(plugin), out updater);
            var fetched = PluginInfo.Read(files[files.Count - 1].Value);
            if (fetched == null || fetched.Id != PluginId || fetched.Version != release.Version) throw new InvalidDataException("version.txt and the zip do not belong together");
            Exchange(files);
            Log($"updated from {installed} to {release.Version}");

            // Windows lets a DLL in use be renamed, so the updater can make room for its successor, which runs from the next start on.
            string self = Files(Patchers, UpdaterFile).FirstOrDefault();
            if (updater == null || self == null || Same(self, updater)) return;
            try
            {
                if (NumberOf(File.ReadAllBytes(self)) > NumberOf(updater)) { Log("the updater here is newer than the one that came along"); return; }
                Exchange(new List<KeyValuePair<string, byte[]>> { new KeyValuePair<string, byte[]>(self, updater) });
                Log("the updater has a new version, too");
            }
            catch (Exception e) { Log("the updater itself stays as it is: " + e.Message); }
        }

        static Version NumberOf(byte[] dll) { using (var assembly = AssemblyDefinition.ReadAssembly(new MemoryStream(dll))) return assembly.Name.Version; }

        // Where the files of the zip go: the patch to the folder its DLL lies in now, and so do the plugins that come with it. One that the
        // player has deleted stays away, and one that is newer here stays as it is. Files that are the same already are left out; the
        // patch's own DLL is always there and comes last.
        List<KeyValuePair<string, byte[]>> Place(List<KeyValuePair<string, byte[]>> zip, string folder, out byte[] updater)
        {
            var plugin = zip.Where(f => NameOf(f.Key) == PluginFile).ToList();
            if (plugin.Count != 1) throw new InvalidDataException("the zip needs one " + PluginFile);
            string root = FolderOf(plugin[0].Key);
            var places = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(root, folder) };   // folder in the zip, folder here
            foreach (var f in zip.Where(f => f.Key.EndsWith(".dll", StringComparison.Ordinal) && !f.Key.StartsWith(root, StringComparison.Ordinal) && !root.StartsWith(FolderOf(f.Key), StringComparison.Ordinal)))
            {
                var other = PluginInfo.Read(f.Value);
                if (other == null) continue;
                string here = Files(Plugins, NameOf(f.Key)).FirstOrDefault(dll => { var p = PluginInfo.Read(File.ReadAllBytes(dll)); return p != null && p.Id == other.Id && p.Version <= other.Version; });
                if (here == null) Log($"left out: {NameOf(f.Key)} is not here, or newer");
                else places.Add(new KeyValuePair<string, string>(FolderOf(f.Key), Path.GetDirectoryName(here)));
            }
            var files = new List<KeyValuePair<string, byte[]>>(); updater = null;
            foreach (var f in zip)
            {
                if (NameOf(f.Key) == UpdaterFile) { updater = f.Value; continue; }
                var place = places.FirstOrDefault(p => f.Key.StartsWith(p.Key, StringComparison.Ordinal));
                if (place.Value == null || NameOf(f.Key) == PluginFile) continue;
                var parts = f.Key.Substring(place.Key.Length).Split('/');
                if (parts.Any(p => p.Trim(' ', '.') == "" || p.IndexOf(':') >= 0 || p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)) throw new InvalidDataException("odd file name in the zip: " + f.Key);
                string path = parts.Aggregate(place.Value, Path.Combine);
                if (!Same(path, f.Value)) files.Add(new KeyValuePair<string, byte[]>(path, f.Value));
            }
            files.Add(new KeyValuePair<string, byte[]>(Path.Combine(folder, PluginFile), plugin[0].Value));
            return files;
        }

        // All files or none. The new files are written under another name first; then one after the other the old file steps aside and
        // the new one takes its place. TidyUp relies on the order: the last file has been exchanged only if all have.
        static void Exchange(List<KeyValuePair<string, byte[]>> files)
        {
            var undo = new List<Action>();
            try
            {
                foreach (var f in files) { Directory.CreateDirectory(Path.GetDirectoryName(f.Key)); Write(f.Key + New, f.Value); }
                foreach (var f in files)
                {
                    string path = f.Key;
                    if (File.Exists(path))
                    {
                        Delete(path + Old);
                        Move(path, path + Old);
                        undo.Insert(0, () => Move(path + Old, path));
                    }
                    Move(path + New, path);
                    undo.Insert(0, () => File.Delete(path));
                }
            }
            catch
            {
                foreach (var step in undo) try { step(); } catch { }
                foreach (var f in files) Delete(f.Key + New);
                throw;
            }
            foreach (var f in files) Delete(f.Key + Old);
        }

        // What an earlier update has left behind. If it was cut off (last: the file that is exchanged last), the old files go back.
        static void TidyUp(string folder, string last)
        {
            foreach (string path in Files(folder, "*" + New)) Delete(path);
            var old = Files(folder, "*" + Old).Select(p => p.Substring(0, p.Length - Old.Length)).OrderBy(p => Path.GetFileName(p) == last).ToList();
            bool complete = old.Any(p => Path.GetFileName(p) == last && File.Exists(p) && !Same(p, File.ReadAllBytes(p + Old)));
            foreach (string path in old)
                if (complete) Delete(path + Old);
                else { Delete(path); Move(path + Old, path); }
        }

        static void Write(string path, byte[] content)
        {
            using (var file = new FileStream(path, FileMode.Create)) { file.Write(content, 0, content.Length); file.Flush(true); }
        }

        static void Move(string from, string to)   // a virus scanner may still be looking at a file that has just been written
        {
            for (int i = 0; ; i++)
                try { File.Move(from, to); return; }
                catch (Exception) when (i < 10) { Thread.Sleep(100); }
        }

        static void Delete(string path)   // as far as possible: TidyUp comes by again at the next start
        {
            try { if (File.Exists(path)) { File.SetAttributes(path, FileAttributes.Normal); File.Delete(path); } } catch { }
        }

        static string[] Files(string folder, string pattern) => Directory.Exists(folder) ? Directory.GetFiles(folder, pattern, SearchOption.AllDirectories) : new string[0];
        static string NameOf(string entry) => entry.Substring(entry.LastIndexOf('/') + 1);
        static string FolderOf(string entry) => entry.Substring(0, entry.LastIndexOf('/') + 1);
        static bool Same(string path, byte[] content) => File.Exists(path) && new FileInfo(path).Length == content.Length && File.ReadAllBytes(path).SequenceEqual(content);
    }

    // What BepInEx reads from a plugin: [BepInPlugin(id, name, version)]
    sealed class PluginInfo
    {
        public string Id; public Version Version;

        public static PluginInfo Read(byte[] dll)   // null: not a plugin
        {
            try
            {
                using (var assembly = AssemblyDefinition.ReadAssembly(new MemoryStream(dll)))
                    foreach (var type in assembly.MainModule.Types)
                        foreach (var a in type.CustomAttributes)
                            if (a.AttributeType.FullName == "BepInEx.BepInPlugin")
                                return new PluginInfo { Id = (string)a.ConstructorArguments[0].Value, Version = new Version((string)a.ConstructorArguments[2].Value) };
            }
            catch (Exception) { }   // no .NET DLL at all, or a damaged one
            return null;
        }
    }
}
