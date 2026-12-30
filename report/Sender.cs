// As whom a report is sent: an app on GitHub that may write issues into one repository and nothing else. Its key is not among these sources. It is put
// into the DLL when a release is built (-p:ReportKey=file, made by tools/report_key.py); a DLL without it has no button for reports.
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace SpiritIslandReport
{
    internal sealed class Sender
    {
        private const string Resource = "report";
        /// <summary>The number of its installation, and the repository as 'owner/name'.</summary>
        public readonly string Installation, Repository;
        private readonly string app; private readonly RSAParameters key;

        private Sender(string[] lines) { app = lines[0]; Installation = lines[1]; Repository = lines[2]; key = new Reader(Convert.FromBase64String(lines[3])).Key(); }

        /// <summary>Whether there is a key in this DLL.</summary>
        public static bool Known => typeof(Sender).Assembly.GetManifestResourceInfo(Resource) != null;

        public static Sender Load()
        {
            using (var stream = typeof(Sender).Assembly.GetManifestResourceStream(Resource))
            {
                var bytes = new MemoryStream(); stream.CopyTo(bytes);
                return new Sender(Encoding.UTF8.GetString(Mix(bytes.ToArray())).Split('\n'));
            }
        }

        /// <summary>Makes the text unreadable, and readable again. It keeps no secret; programs that search files for keys shall not stumble over it.</summary>
        private static byte[] Mix(byte[] text)
        {
            using (var sha = SHA256.Create())
                for (int i = 0; i < text.Length; i += 32)
                {
                    var with = sha.ComputeHash(Encoding.UTF8.GetBytes(Resource + i / 32));
                    for (int j = i; j < text.Length && j < i + 32; j++) text[j] ^= with[j - i];
                }
            return text;
        }

        /// <summary>What the app shows to get in, good for a few minutes. behind: by how many seconds the clock of this computer is.</summary>
        public string Pass(double behind)
        {
            long now = (long)((DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds + behind);
            string text = Url(Encoding.UTF8.GetBytes("{\"alg\":\"RS256\",\"typ\":\"JWT\"}")) + "." + Url(Encoding.UTF8.GetBytes($"{{\"iat\":{now - 60},\"exp\":{now + 480},\"iss\":\"{app}\"}}"));
            using (var rsa = new RSACryptoServiceProvider())
            {
                rsa.PersistKeyInCsp = false; rsa.ImportParameters(key);
                return text + "." + Url(rsa.SignData(Encoding.ASCII.GetBytes(text), "SHA256"));
            }
        }

        private static string Url(byte[] x) => Convert.ToBase64String(x).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        /// <summary>Reads a key as GitHub hands it out (PKCS#1): a list of numbers. This .NET cannot do that by itself.</summary>
        private sealed class Reader
        {
            private readonly byte[] from; private int at;
            public Reader(byte[] from) { this.from = from; }

            public RSAParameters Key()
            {
                Expect(0x30); Length(); Number(0);
                var n = Number(0); int whole = n.Length, half = (whole + 1) / 2;
                return new RSAParameters { Modulus = n, Exponent = Number(0), D = Number(whole), P = Number(half), Q = Number(half), DP = Number(half), DQ = Number(half), InverseQ = Number(half) };
            }

            private void Expect(byte kind) { if (from[at++] != kind) throw new InvalidDataException("not a key"); }
            private int Length() { int n = from[at++]; if (n < 128) return n; int bytes = n & 127; n = 0; while (bytes-- > 0) n = n << 8 | from[at++]; return n; }
            /// <summary>In so many bytes at least.</summary>
            private byte[] Number(int size)
            {
                Expect(2); int length = Length(); var number = from.Skip(at).Take(length).SkipWhile(b => b == 0).ToArray(); at += length;
                return new byte[Math.Max(0, size - number.Length)].Concat(number).ToArray();
            }
        }
    }
}
