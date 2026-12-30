// How a report gets to GitHub: the app gets in with its key, writes the issue, and puts what did not fit into comments below it.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine.Networking;

namespace SpiritIslandReport
{
    /// <summary>What GitHub says. Status 0: it was not reached, and Text tells why.</summary>
    internal sealed class Answer
    {
        public long Status;
        public string Text = "", Date;
        public bool Good => Status >= 200 && Status < 300;
        public string Find(string what) => Regex.Match(Text ?? "", what) is var m && m.Success ? m.Groups[1].Value : null;
    }

    internal sealed class Post
    {
        /// <summary>The number of the issue; 0: there is none.</summary>
        public int Number { get; private set; }
        /// <summary>What came of it, for the player.</summary>
        public string Says { get; private set; }

        /// <summary>Asks a server: address, pass, what to send, and where the answer goes. Tests put another one here.</summary>
        internal static Func<string, string, string, Answer, IEnumerator> Ask = Really;

        public IEnumerator Send(Sender sender, Letter letter)
        {
            Number = 0;
            // the pass is good for a few minutes, by the clock of GitHub. A computer whose clock is wrong is told what time it is, and gets a second try
            Answer answer = null; double behind = 0;
            for (int i = 0; i < 2; i++)
            {
                answer = new Answer(); string pass = null;
                try { pass = sender.Pass(behind); } catch (Exception e) { Fail("the key", new Answer { Text = e.ToString() }); yield break; }
                yield return Ask($"https://api.github.com/app/installations/{sender.Installation}/access_tokens", pass, "{\"repositories\":[" + Json(sender.Repository.Split('/')[1]) + "],\"permissions\":{\"issues\":\"write\"}}", answer);
                if (answer.Status != 401 || !DateTime.TryParse(answer.Date, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var there)) break;
                behind = (there - DateTime.UtcNow).TotalSeconds; if (Math.Abs(behind) < 30) break;
            }
            string token = answer.Good ? answer.Find("\"token\"\\s*:\\s*\"([^\"]+)\"") : null;
            if (token == null) { Fail("1", answer); yield break; }

            string issues = $"https://api.github.com/repos/{sender.Repository}/issues"; answer = new Answer();
            yield return Ask(issues, token, "{\"title\":" + Json(letter.Title) + ",\"body\":" + Json(letter.Texts[0]) + ",\"labels\":[" + Json(letter.Label) + "]}", answer);
            if (!answer.Good || !int.TryParse(answer.Find("\"number\"\\s*:\\s*(\\d+)"), out int number)) { Fail("2", answer); yield break; }

            // from here on the report is there. A comment that gets lost is not worth a second report
            Number = number; Says = $"보냈습니다 (#{number}). 고맙습니다!";
            foreach (var text in letter.Texts.Skip(1))
            {
                answer = new Answer(); yield return Ask($"{issues}/{number}/comments", token, "{\"body\":" + Json(text) + "}", answer);
                if (!answer.Good) { Tell("3", answer); break; }
            }
        }

        private void Fail(string step, Answer answer)
        {
            Tell(step, answer); long s = answer.Status;
            bool later = s == 429 || s >= 500 || s == 403 && answer.Text != null && answer.Text.IndexOf("rate limit", StringComparison.OrdinalIgnoreCase) >= 0;
            Says = s == 0 && step != "the key" ? "보내지 못했습니다. 인터넷 연결을 확인하고 다시 보내 주세요." :
                   later ? $"지금은 GitHub이 받지 못합니다. 잠시 뒤에 다시 보내 주세요. ({step}-{s})" :
                   $"보내지 못했습니다. {Reporter.Subject.Name}가 최신 버전인지 확인해 주세요. ({step}-{s})";
        }

        private static void Tell(string step, Answer answer) => Reporter.Subject.Log.LogWarning($"The report was not sent (step {step}, {answer.Status}): {(answer.Text.Length > 600 ? answer.Text.Substring(0, 600) : answer.Text)}");

        private static IEnumerator Really(string address, string pass, string text, Answer answer)
        {
            using (var request = new UnityWebRequest(address, "POST") { uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(text)), downloadHandler = new DownloadHandlerBuffer(), timeout = 30 })
            {
                request.SetRequestHeader("Authorization", "Bearer " + pass);
                request.SetRequestHeader("Accept", "application/vnd.github+json");
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("X-GitHub-Api-Version", "2022-11-28");
                yield return request.SendWebRequest();                                 // Unity says itself what it is (User-Agent), which GitHub wants to know
                bool there = request.result == UnityWebRequest.Result.Success || request.result == UnityWebRequest.Result.ProtocolError;
                answer.Status = there ? request.responseCode : 0; answer.Date = request.GetResponseHeader("Date");
                answer.Text = (there ? request.downloadHandler.text : request.error) ?? "";
            }
        }

        /// <summary>A text as JSON has it.</summary>
        private static string Json(string text)
        {
            var json = new StringBuilder("\"");
            foreach (char c in text)
                if (c == '"' || c == '\\') json.Append('\\').Append(c);
                else if (c == '\n') json.Append("\\n");
                else if (c < ' ' || c == '\u2028' || c == '\u2029' || char.IsSurrogate(c)) json.Append("\\u").Append(((int)c).ToString("x4"));
                else json.Append(c);
            return json.Append('"').ToString();
        }
    }
}
