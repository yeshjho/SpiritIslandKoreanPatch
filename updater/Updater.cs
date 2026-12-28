// BepInEx 5 preloader patcher (its place is BepInEx\patchers): once at every start of the game it looks for newer versions of the Korean
// patch and of the other plugins of the same author, and for plugins that have come out since, and puts in place what the player picks.
// BepInEx calls Initialize() before it opens anything in BepInEx\plugins, so the new files are in use right away. Nothing of the game or
// of Unity is used here: the updater has to go on working when an update of the game breaks a plugin. Whatever goes wrong, the game
// starts with what is installed. The updater is a DLL of its own: deleting it turns the updates off and leaves the plugins as they are.
// Its name still speaks of the Korean patch: up to 1.3.0 it was only for that, and such an updater hands over to a file of this name.
//
// The Korean patch has two files with fixed names in the latest release of its own repository (tools/release.sh makes them):
//   version.txt         'version: 1.2.0', 'sha256: ...' (of the zip), what earlier versions have changed, line by line ('1.1.9: - ...'),
//                       an empty line, then what this one has changed, in Korean.
//   SpiritIslandKo.zip  what players download by hand.
// All other plugins are in plugins.txt of the repository SpiritIslandPlugins (tools/plugins.py makes it), see Release.ParseList.
// Of a zip the updater takes the folder that holds the DLL of the plugin, the folders of other plugins in it (font and word wrap come with
// the patch) as far as the player still has them, and itself if there is a new SpiritIslandKoUpdater.dll; the rest is left out. A plugin
// that is there is updated wherever the player has put it.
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
        const string PatchAddress = "https://github.com/yeshjho/SpiritIslandKoreanPatch/releases/latest/download/";
        const string ListAddress = "https://raw.githubusercontent.com/yeshjho/SpiritIslandPlugins/main/";
        const string Title = "정령섬 플러그인";

        // BepInEx takes a class for a patcher only if it has these two. No DLL of the game is changed.
        public static IEnumerable<string> TargetDLLs => new string[0];
        public static void Patch(AssemblyDefinition assembly) { }

        public static void Initialize()
        {
            var log = Logger.CreateLogSource("Spirit Island Korean Updater");
            try
            {
                string file = Path.Combine(Paths.ConfigPath, "yeshjho.spiritisland.ko.updater.cfg");
                bool older = File.Exists(file) && !Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains("Offered");   // the settings of an updater up to 1.3.0
                var settings = new ConfigFile(file, true);
                var ask = settings.Bind("Update", "Ask", true, "true: 새 버전이 나오면 업데이트할지 물어본다. false: 묻지 않고 바로 업데이트한다. 새로 나온 플러그인을 설치할지는 그래도 물어본다.\n업데이트를 아예 끄려면 BepInEx\\patchers 폴더에서 SpiritIslandKoUpdater.dll을 지운다.");
                var skip = settings.Bind("Update", "Skip", "", "업데이트하지도 권하지도 않을 플러그인의 id. 여러 개면 쉼표로 나눈다. id는 LogOutput.log에 나온다.");
                var address = settings.Bind("Update", "Address", "", "새 버전을 찾을 주소나 폴더. 비워 두거나 그 폴더가 없으면 원래 주소를 쓴다. 시험할 때만 적는다.");
                var offered = settings.Bind("Update", "Offered", "", "이미 한 번 권한 플러그인. 업데이터가 적는다. 비우면 다시 권한다.");
                if (older) offered.Value = Updater.BeforeList;   // kept, in case the list cannot be read today
                string from = address.Value.Trim();
                new Updater
                {
                    Plugins = Paths.PluginPath,
                    Patchers = Paths.PatcherPluginPath,
                    Look = name => Get(from, (name == Updater.ListFile ? ListAddress : PatchAddress) + name, 256 << 10, 3000, 5000),
                    Fetch = link => Get(from, link, 100 << 20, 15000, 300000),
                    Silent = !ask.Value,
                    Skip = Ids(skip.Value),
                    Offered = Ids(offered.Value),
                    Remember = ids => offered.Value = string.Join(", ", ids.ToArray()),
                    Choose = (choices, changes) => Choose(choices, changes, log),
                    Tell = text => Tell(text),
                    Log = text => log.LogInfo(text),
                    Warn = (text, e) => { log.LogWarning(text + ": " + e.Message); log.LogDebug(e); },
                }.Run();
            }
            catch (Exception e)
            {
                log.LogWarning("no update: " + e.Message);
                log.LogDebug(e);
            }
        }

        static List<string> Ids(string text) => text.Split(',').Select(id => id.Trim()).Where(id => id != "").ToList();

        // from: the setting Address. A folder (also one in BepInEx) or an https address: every file comes from there, whatever its link says.
        // A folder that is not there counts as no setting, so whoever has tried something with one only has to delete it.
        static byte[] Get(string from, string link, int maxSize, int wait, int most)
        {
            if (from != "")
            {
                string name = link.Substring(link.LastIndexOf('/') + 1);
                string folder = Path.Combine(Path.GetDirectoryName(Paths.PluginPath), from);
                if (Directory.Exists(folder)) return File.ReadAllBytes(Path.Combine(folder, name));
                if (from.Contains("://")) link = from + (from.EndsWith("/", StringComparison.Ordinal) ? "" : "/") + name;
            }
            return Mac.Here ? Mac.Download(link, maxSize, wait, most) : Windows.Download(link, maxSize, wait, most);
        }

        // what differs between Windows (also that of Proton) and a Mac
        static bool Choose(List<Choice> choices, List<string> changes, ManualLogSource log)
        {
            if (Mac.Here) return Mac.Choose(Title, choices, Release.Fit(changes));
            try { return ChoiceWindow.Show(Title, choices, string.Join("\n", changes.ToArray())); }
            catch (Exception e) { log.LogWarning("no window, so one question after the other: " + e.Message); log.LogDebug(e); }
            foreach (var c in choices)
                c.Checked = Windows.Ask(Title, c.IsNew
                    ? $"새로 나온 플러그인이 있습니다.\n\n{c.Name}\n{c.Detail}\n\n지금 설치할까요?"
                    : $"새 버전이 나왔습니다.\n\n{c.Name}   {c.Detail}\n\n지금 업데이트할까요?");
            return choices.Any(c => c.Checked);
        }

        static void Tell(string text) { if (Mac.Here) Mac.Tell(Title, text); else Windows.Tell(Title, text); }
    }

    // the newest version of a plugin
    sealed class Release
    {
        const int Room = 25, Row = 45;   // a box that cannot scroll: the rows there are for the changes, and the letters that surely fit in one

        public string Id = "", File = "", Name = "", About = "", Zip = "", Sha256 = "";
        public Version Version;
        public bool Offer, WasInPatch;   // to those who do not have it; it came with the Korean patch before it got its own place in the list
        readonly List<KeyValuePair<Version, string>> changes = new List<KeyValuePair<Version, string>>();   // line by line, with the version that has made it

        static string[] Lines(byte[] file) => Encoding.UTF8.GetString(file).TrimStart('\uFEFF').Replace("\r", "").Split('\n');

        // version.txt of the Korean patch
        public static Release Parse(byte[] file)
        {
            var release = new Release { Id = Updater.PatchId, File = Updater.PatchFile, Name = "한글 패치", Zip = "https://github.com/yeshjho/SpiritIslandKoreanPatch/releases/latest/download/SpiritIslandKo.zip" };
            var lines = Lines(file);
            int i = 0;
            for (; i < lines.Length && lines[i].Trim() != ""; i++) release.Read(lines[i]);
            if (!release.Complete) throw new InvalidDataException("version.txt of the release is not complete");
            string notes = string.Join("\n", lines.Skip(i).ToArray()).Trim();
            if (notes != "") release.changes.AddRange(notes.Split('\n').Select(line => new KeyValuePair<Version, string>(release.Version, line)));
            return release;
        }

        // plugins.txt: one part for each plugin. A name this updater does not know is passed over, and so is a part that is not complete.
        //   [yeshjho.example]                the id in its [BepInPlugin]
        //   file: Example.dll                its DLL
        //   name: 보기                        what the player reads
        //   about: 보기를 보여 줍니다.          the same, only for those who do not have it
        //   offer: yes                       ask those who do not have it, once
        //   was-in-patch: yes                see WasInPatch
        //   version: 1.0.1
        //   zip: https://github.com/yeshjho/...
        //   sha256: ...
        //   1.0.1: - 고친 점                   line by line, as in version.txt
        public static List<Release> ParseList(byte[] file, Action<string> log)
        {
            var all = new List<Release>();
            foreach (string line in Lines(file).Select(l => l.Trim()))
                if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal)) all.Add(new Release { Id = line.Substring(1, line.Length - 2).Trim() });
                else if (all.Count > 0) all[all.Count - 1].Read(line);
            if (all.Count == 0) throw new InvalidDataException(Updater.ListFile + " has no plugins");
            var good = all.Where(r => r.Complete && r.Id != "" && r.Id != Updater.PatchId && r.Name != "" && IsPlain(r.File) && r.Zip.StartsWith("https://github.com/yeshjho/", StringComparison.Ordinal)).ToList();
            foreach (var r in all.Where(r => !good.Contains(r))) log($"passed over in {Updater.ListFile}: {r.Id}");
            return good;
        }

        bool Complete => Version != null && Sha256.Length == 64;
        static bool IsPlain(string file) => file.EndsWith(".dll", StringComparison.Ordinal) && file.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && file.IndexOfAny(new[] { '/', '\\', ':', '*', '?', '~' }) < 0;

        void Read(string line)
        {
            int colon = line.IndexOf(':');
            if (colon < 0) return;
            string name = line.Substring(0, colon).Trim(), value = line.Substring(colon + 1).Trim();
            if (name == "version") Version = IsNumber(value) ? new Version(value) : null;
            else if (name == "sha256") Sha256 = value.ToLowerInvariant();
            else if (name == "file") File = value;
            else if (name == "name") Name = value;
            else if (name == "about") About = value;
            else if (name == "zip") Zip = value;
            else if (name == "offer") Offer = value == "yes";
            else if (name == "was-in-patch") WasInPatch = value == "yes";
            else if (IsNumber(name)) changes.Add(new KeyValuePair<Version, string>(new Version(name), value));
        }

        static bool IsNumber(string name)   // 1.2.0
        {
            var parts = name.Split('.');
            return parts.Length == 3 && parts.All(p => p != "" && p.Length < 9 && p.All(c => c >= '0' && c <= '9'));
        }

        // What the player gets with this release: the changes of every version after the installed one, the newest version first, each
        // under the name and its number.
        public List<string> ChangesSince(Version installed)
        {
            var news = changes.Where(c => c.Key > installed && c.Key <= Version).OrderByDescending(c => c.Key).ToList();   // the lines of one version keep their order
            var lines = new List<string>();
            for (int i = 0; i < news.Count; i++)
            {
                if (i == 0 || news[i].Key != news[i - 1].Key)
                {
                    if (i > 0) lines.Add("");
                    lines.Add($"[{Name} {news[i].Key}]");
                }
                lines.Add(news[i].Value);
            }
            return lines;
        }

        // As much of it as a box shows that cannot scroll.
        public static string Fit(List<string> lines)
        {
            int shown = 0;
            for (int room = Room; shown < lines.Count && (room -= 1 + lines[shown].Length / Row) >= 0;) shown++;
            return string.Join("\n", lines.Take(shown).ToArray()) + (shown < lines.Count ? "\n…" : "");
        }
    }

    sealed class Updater
    {
        public const string PatchId = "yeshjho.spiritisland.ko", PatchFile = "SpiritIslandKo.dll", ListFile = "plugins.txt", BeforeList = "before-2.0.0";
        const string UpdaterFile = "SpiritIslandKoUpdater.dll", PluginFolder = "BepInEx/plugins/";
        const string New = ".korean-new", Old = ".korean-old";   // endings no other mod uses

        public string Plugins, Patchers;                         // BepInEx\plugins, BepInEx\patchers
        public Func<string, byte[]> Look, Fetch;                 // version.txt or plugins.txt, quickly; a zip by its link, patiently
        public bool Silent;                                      // update without a question
        public List<string> Skip, Offered;                       // ids; among Offered BeforeList if the player has used an updater up to 1.3.0
        public Action<List<string>> Remember;                    // keeps Offered
        public Func<List<Choice>, List<string>, bool> Choose;    // false: nothing now. Otherwise what is still checked
        public Action<string> Tell, Log;
        public Action<string, Exception> Warn;

        public void Run()
        {
            TidyUp(Plugins, PatchFile);
            TidyUp(Patchers, UpdaterFile);

            // Both at once, and no longer than 5 seconds: a bad connection must not keep the game from starting. One can do without the other.
            Func<Release[]> patch = InBackground(() => new[] { Release.Parse(Look("version.txt")) }), list = InBackground(() => Release.ParseList(Look(ListFile), Log).ToArray());
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var releases = new List<Release>();
            foreach (var look in new[] { patch, list })
                try { while (look() == null) { if (clock.ElapsedMilliseconds > 5000) throw new IOException("no answer in time"); Thread.Sleep(10); } releases.AddRange(look()); }
                catch (Exception e) { Warn(look == patch ? "no news of the Korean patch" : "no news of the other plugins", e); }

            var jobs = new List<Job>(); bool any = false;
            foreach (var r in releases)
            {
                Version installed; string dll = Find(r.File, r.Id, out installed);
                any |= dll != null;
                if (Skip.Contains(r.Id)) { Log($"{r.Id} is to be left alone"); continue; }
                if (dll == null) { if (r.Offer) jobs.Add(new Job { Release = r }); else Log($"{r.Id} is not installed"); }
                else if (r.Version <= installed) Log($"{r.Id}: {installed} is the newest version");
                else jobs.Add(new Job { Release = r, Dll = dll, Installed = installed });
            }
            if (!any) { Log("none of the plugins is installed"); return; }

            // Who had the patch when this plugin was still part of it and does not have the plugin now has deleted it.
            var known = Offered.Concat(Offered.Contains(BeforeList) ? releases.Where(r => r.WasInPatch).Select(r => r.Id).Where(id => !Offered.Contains(id)) : new string[0]).ToList();
            var updates = jobs.Where(j => j.Dll != null).ToList(); var others = jobs.Where(j => j.Dll == null).ToList();
            foreach (var j in jobs) j.Choice = new Choice { IsNew = j.Dll == null, Name = j.Release.Name, Detail = j.Dll == null ? j.Release.About : j.Installed + " → " + j.Release.Version, Checked = j.Dll != null || !known.Contains(j.Release.Id) };
            var asked = Silent ? others : updates.Concat(others).ToList();
            bool agreed = false;
            if (asked.Any(j => j.Choice.Checked))   // a plugin that was offered before is shown again, but is no reason to ask
            {
                var changes = new List<string>();
                foreach (var j in asked.Where(j => j.Dll != null))
                {
                    var some = j.Release.ChangesSince(j.Installed);
                    if (some.Count > 0 && changes.Count > 0) changes.Add("");
                    changes.AddRange(some);
                }
                agreed = Choose(asked.Select(j => j.Choice).ToList(), changes);
                if (!agreed) { Log("the player wants none of it now"); foreach (var j in asked) j.Choice.Checked = false; }
            }
            foreach (var j in others.Where(j => !j.Choice.Checked && !known.Contains(j.Release.Id))) known.Add(j.Release.Id);

            var failed = new List<string>();
            foreach (var j in jobs.Where(j => j.Choice.Checked && (agreed || Silent && j.Dll != null)))
                try
                {
                    Install(j);
                    if (j.Dll == null && !known.Contains(j.Release.Id)) known.Add(j.Release.Id);   // deleted later, it stays away
                }
                catch (Exception e)
                {
                    Warn($"{j.Release.Id} stays as it is", e);
                    if (!Silent || j.Dll == null) failed.Add($"{j.Release.Name} ({e.Message})");
                }
            if (!known.SequenceEqual(Offered)) Remember(known);
            if (failed.Count > 0) Tell("설치하지 못한 것이 있습니다. 그것만 빼고 게임을 시작합니다.\n\n" + string.Join("\n", failed.ToArray()) + "\n\n까닭은 BepInEx 폴더의 LogOutput.log에 적어 두었습니다.");
        }

        sealed class Job { public Release Release; public string Dll; public Version Installed; public Choice Choice; }   // Dll: null if it is not installed

        // Where the plugin lies. Of two copies BepInEx loads the newer one.
        string Find(string file, string id, out Version version)
        {
            string found = null; version = null;
            foreach (string dll in Files(Plugins, file))
            {
                var p = PluginInfo.Read(File.ReadAllBytes(dll));
                if (p != null && p.Id == id && (version == null || p.Version > version)) { found = dll; version = p.Version; }
            }
            return found;
        }

        // The function returned gives null until the work is done, then its result or its error.
        static Func<Release[]> InBackground(Func<Release[]> work)
        {
            Release[] result = null; Exception error = null; var done = new ManualResetEvent(false);
            new Thread(() => { try { result = work(); } catch (Exception e) { error = e; } done.Set(); }) { IsBackground = true }.Start();
            return () => { if (!done.WaitOne(0)) return null; if (error != null) throw new IOException(error.Message, error); return result; };
        }

        void Install(Job job)
        {
            var release = job.Release;
            byte[] zip = Fetch(release.Zip);
            string hash = string.Concat(new SHA256Managed().ComputeHash(zip).Select(b => b.ToString("x2")).ToArray());
            if (hash != release.Sha256) throw new InvalidDataException("the download is damaged");
            byte[] updater;
            var files = Place(Zip.Read(zip), release.File, job.Dll == null ? null : Path.GetDirectoryName(job.Dll), out updater);
            var fetched = PluginInfo.Read(files[files.Count - 1].Value);
            if (fetched == null || fetched.Id != release.Id || fetched.Version != release.Version) throw new InvalidDataException("the version and the zip do not belong together");
            Exchange(files, Mark(release.File));
            Log(job.Dll == null ? $"{release.Id}: installed {release.Version}" : $"{release.Id}: updated from {job.Installed} to {release.Version}");

            // Windows lets a DLL in use be renamed, so the updater can make room for its successor, which runs from the next start on.
            string self = Files(Patchers, UpdaterFile).FirstOrDefault();
            if (updater == null || self == null || Same(self, updater)) return;
            try
            {
                if (NumberOf(File.ReadAllBytes(self)) >= NumberOf(updater)) { Log("the updater here is as new as the one that came along"); return; }
                Exchange(new List<KeyValuePair<string, byte[]>> { new KeyValuePair<string, byte[]>(self, updater) }, "");
                Log("the updater has a new version, too");
            }
            catch (Exception e) { Warn("the updater itself stays as it is", e); }
        }

        static Version NumberOf(byte[] dll) { using (var assembly = AssemblyDefinition.ReadAssembly(new MemoryStream(dll))) return assembly.Name.Version; }

        // Where the files of the zip go: the plugin to the folder its DLL lies in now, or for a new one (folder: null) to the one it has in
        // the zip; and so do the plugins that come with it. One that the player has deleted stays away, and one that is newer here stays as
        // it is. Files that are the same already are left out; the plugin's own DLL is always there and comes last.
        List<KeyValuePair<string, byte[]>> Place(List<KeyValuePair<string, byte[]>> zip, string file, string folder, out byte[] updater)
        {
            var plugin = zip.Where(f => NameOf(f.Key) == file).ToList();
            if (plugin.Count != 1) throw new InvalidDataException("the zip needs one " + file);
            string root = FolderOf(plugin[0].Key);
            if (folder == null)
            {
                if (!root.StartsWith(PluginFolder, StringComparison.Ordinal) || root == PluginFolder) throw new InvalidDataException("the plugin has no folder of its own in the zip");
                folder = Below(Plugins, root.Substring(PluginFolder.Length).TrimEnd('/'));
            }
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
                if (place.Value == null || NameOf(f.Key) == file) continue;
                string path = Below(place.Value, f.Key.Substring(place.Key.Length));
                if (!Same(path, f.Value)) files.Add(new KeyValuePair<string, byte[]>(path, f.Value));
            }
            files.Add(new KeyValuePair<string, byte[]>(Path.Combine(folder, file), plugin[0].Value));
            return files;
        }

        static string Below(string folder, string entry)
        {
            var parts = entry.Split('/');
            if (parts.Any(p => p.Trim(' ', '.') == "" || p.IndexOf(':') >= 0 || p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)) throw new InvalidDataException("odd file name in the zip: " + entry);
            return parts.Aggregate(folder, Path.Combine);
        }

        // Each plugin is exchanged by itself. The files set aside for it carry its mark, '~Example.dll', so that TidyUp knows which belong
        // together; those of the Korean patch and of the updater have none, as before 2.0.0.
        static string Mark(string file) => file == PatchFile ? "" : "~" + file;

        // All files or none. The new files are written under another name first; then one after the other the old file steps aside and
        // the new one takes its place. TidyUp relies on the order: the last file has been exchanged only if all have.
        static void Exchange(List<KeyValuePair<string, byte[]>> files, string mark)
        {
            string fresh = mark + New, former = mark + Old;
            var undo = new List<Action>();
            try
            {
                foreach (var f in files) { Directory.CreateDirectory(Path.GetDirectoryName(f.Key)); Write(f.Key + fresh, f.Value); }
                foreach (var f in files)
                {
                    string path = f.Key;
                    if (File.Exists(path))
                    {
                        Delete(path + former);
                        Move(path, path + former);
                        undo.Insert(0, () => Move(path + former, path));
                    }
                    Move(path + fresh, path);
                    undo.Insert(0, () => File.Delete(path));
                }
            }
            catch
            {
                foreach (var step in undo) try { step(); } catch { }
                foreach (var f in files) Delete(f.Key + fresh);
                throw;
            }
            foreach (var f in files) Delete(f.Key + former);
        }

        // What earlier updates have left behind. If one was cut off (last: the file that is exchanged last), its old files go back.
        static void TidyUp(string folder, string last)
        {
            foreach (string path in Files(folder, "*" + New)) Delete(path);
            foreach (var group in Files(folder, "*" + Old).Select(p => p.Substring(0, p.Length - Old.Length)).GroupBy(p => { string name = Path.GetFileName(p); int at = name.LastIndexOf('~'); return at > 0 ? name.Substring(at) : ""; }).ToList())
            {
                string end = group.Key == "" ? last : group.Key.Substring(1), former = group.Key + Old;
                var old = group.Select(p => p.Substring(0, p.Length - group.Key.Length)).OrderBy(p => Path.GetFileName(p) == end).ToList();
                bool complete = old.Any(p => Path.GetFileName(p) == end && File.Exists(p) && !Same(p, File.ReadAllBytes(p + former)));
                foreach (string path in old)
                    if (complete) Delete(path + former);
                    else { Delete(path); Move(path + former, path); }
            }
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
