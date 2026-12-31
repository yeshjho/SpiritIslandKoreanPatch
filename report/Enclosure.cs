// A file that goes along with a report. The app may write issues and nothing else, and an issue has only text. So the file is written in letters: every
// 14 bits are one of the 16,384 Chinese characters from U+4E00 on. GitHub counts letters, not bytes: a text of them holds more than twice of what it would
// in base64, and they are all of a kind that nobody on the way changes or counts double. tools/issues.py --file makes the file from them again.
using System;
using System.Text;

namespace SpiritIslandReport
{
    internal sealed class Enclosure
    {
        public const char First = '\u4E00';

        public string Name;
        /// <summary>What is in it, as it is to be sent. It is asked for in another thread, when the player sends the report.</summary>
        public Func<byte[]> Bytes;

        /// <summary>What came of that: the file in letters, or why there is none.</summary>
        public int Size { get; private set; }
        public string Letters { get; private set; }
        public Exception Error { get; private set; }

        public void Write()
        {
            Letters = null; Error = null;
            try { var bytes = Bytes(); Size = bytes.Length; Letters = Written(bytes); }
            catch (Exception e) { Error = e; }
        }

        /// <summary>The last letter is filled up with zeros.</summary>
        internal static string Written(byte[] bytes)
        {
            var letters = new StringBuilder((int)(bytes.Length * 8L / 14) + 1); int held = 0, bits = 0;
            foreach (byte b in bytes)
            {
                held = held << 8 | b; bits += 8;
                if (bits < 14) continue;
                bits -= 14; letters.Append((char)(First + (held >> bits))); held &= (1 << bits) - 1;
            }
            if (bits > 0) letters.Append((char)(First + (held << 14 - bits)));
            return letters.ToString();
        }
    }
}
