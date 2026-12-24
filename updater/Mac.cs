// What Windows.cs does, for the game on a Mac: files over HTTPS and a question. Both are left to programs that are part of every Mac, curl and
// osascript, because Unity's own HTTPS and windows are not there yet when BepInEx starts the updater.
using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace SpiritIslandKoUpdater
{
    static class Mac
    {
        const string Curl = "/usr/bin/curl", Script = "/usr/bin/osascript";

        public static readonly bool Here = Path.DirectorySeparatorChar == '/' && File.Exists(Script);

        // GET over HTTPS, see Windows.Download. -q: the player's own settings for curl stay out of it; -f: an answer such as 404 is an error;
        // -L: redirects are followed (GitHub answers with two), but only to https.
        public static byte[] Download(string address, int maxSize, int wait, int most)
        {
            var url = new Uri(address);
            if (url.Scheme != "https") throw new ArgumentException("not an https address: " + address);
            string silence = Seconds(wait), options = "-q -sSfL --proto =https -A SpiritIslandKoUpdater --connect-timeout " + silence + " --speed-limit 1 --speed-time " + silence + " --max-time " + Seconds(most);
            string error;
            var content = Run(Curl, options + " \"" + url.AbsoluteUri + "\"", "", maxSize, out error);   // a Uri has no quotes and no blanks left
            if (content == null) throw new IOException(error);
            return content;
        }

        // Yes or no; the game waits meanwhile. activate: in front of everything, because the game has no window of its own yet.
        public static bool Ask(string title, string text)
        {
            string error;
            var answer = Dialog(title, text, "buttons: [" + Quoted("아니요") + ", " + Quoted("예") + "], cancelButton: 1, defaultButton: 2, withIcon: \"note\"", out error);
            if (answer != null) return true;
            if (error.Contains("-128")) return false;   // 'User canceled': the first button or the Esc key
            throw new IOException("osascript: " + error);
        }

        public static void Tell(string title, string text) { string error; Dialog(title, text, "buttons: [" + Quoted("확인") + "], defaultButton: 1, withIcon: \"caution\"", out error); }

        static byte[] Dialog(string title, string text, string options, out string error)
        {
            return Run(Script, "-l JavaScript", "var me = Application.currentApplication(); me.includeStandardAdditions = true; me.activate();\n"
                + "me.displayDialog(" + Quoted(text) + ", { withTitle: " + Quoted(title) + ", " + options + " }); \"\"\n", 4 << 10, out error);
        }

        // Only ASCII is left: which encoding osascript expects depends on settings that a game started from Steam does not have.
        static string Quoted(string text)
        {
            var s = new StringBuilder("\"");
            foreach (char c in text) if (c < ' ' || c > '~' || c == '"' || c == '\\') s.Append("\\u").Append(((int)c).ToString("x4")); else s.Append(c);
            return s.Append('"').ToString();
        }

        static string Seconds(int milliseconds) { return ((milliseconds + 999) / 1000).ToString(); }

        // Runs a program with this text as its input. What it writes, or null if it fails; then error says why.
        static byte[] Run(string program, string arguments, string input, int maxSize, out string error)
        {
            var start = new ProcessStartInfo(program, arguments) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
            // This is how BepInEx got into the game. macOS keeps it out of its own programs; with that protection switched off, they would not start.
            start.EnvironmentVariables.Remove("DYLD_INSERT_LIBRARIES");
            using (var process = Process.Start(start))
            {
                var bytes = Encoding.ASCII.GetBytes(input);
                process.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
                process.StandardInput.Close();
                var content = new MemoryStream(); var buffer = new byte[64 << 10];
                for (int got; (got = process.StandardOutput.BaseStream.Read(buffer, 0, buffer.Length)) > 0;)
                {
                    content.Write(buffer, 0, got);
                    if (content.Length > maxSize) { process.Kill(); throw new IOException("the file is too large"); }
                }
                error = process.StandardError.ReadToEnd().Trim();   // a line or two: it cannot fill the pipe while the loop above waits
                process.WaitForExit();
                if (process.ExitCode == 0) return content.ToArray();
                if (error == "") error = program + ": exit code " + process.ExitCode;
                return null;
            }
        }
    }
}
