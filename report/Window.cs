// The window in which the player writes. It is made when it is first opened and only hidden after that, so what was typed is still there
// the next time, until it has been sent.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SpiritIslandReport
{
    internal sealed class Window : MonoBehaviour
    {
        private static Window window;
        private static bool escape;

        private readonly Typing typing = new Typing();
        private InputField field;
        private Toggle log, along;
        private Button send, cancel;
        private TextMeshProUGUI title, hint, says;
        private Picker picker;                                                         // null: there is only one plugin
        private Block block;

        private Subject about;                                                         // the plugin that is chosen
        private Moment moment;
        private KeyValuePair<string, Func<byte[]>>? file;                              // of that plugin, now
        private bool wanted = true;                                                    // the file, whenever there is one
        private bool busy;

        /// <summary>Esc is for the window as long as it is open, and until the key that closed it is up again.</summary>
        public static bool HasEscape => escape || window != null && window.gameObject.activeSelf;
        public static void LetGo() { if (escape && !Input.GetKey(KeyCode.Escape) && !Input.GetKeyUp(KeyCode.Escape)) escape = false; }

        /// <summary>mouse: where it is, if that means something.</summary>
        public static void Open(Subject about, string how, Vector2? mouse)
        {
            if (EventSystem.current == null || window != null && window.gameObject.activeSelf) return;
            var now = new Moment { Opened = how, Now = Subjects.Now, Time = DateTimeOffset.Now };
            try { now.Texts = Labels.OnScreen(mouse); now.Under = mouse == null ? null : Labels.Under(mouse.Value); }        // before the window covers them
            catch (Exception e) { Reporter.Failed("Reading the screen", e); }
            if (window == null) window = Make(); else if (window.Torn) window.Again();
            window.moment = now;
            window.Choose(about);
            window.Show();
        }

        private static Window Make()
        {
            var root = new GameObject("Report Window", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.SetActive(false);
            DontDestroyOnLoad(root);
            var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 500;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1024, 768); scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;        // as the game's own
            var made = root.AddComponent<Window>();
            made.block = root.AddComponent<Block>();
            made.Build();
            return made;
        }

        /// <summary>A picture is gone: the game puts away the files they come from when it does not need them any more itself.</summary>
        private bool Torn => GetComponentsInChildren<Image>(true).Any(i => !(i.sprite is null) && i.sprite == null);
        private void Again()
        {
            bool with = log.isOn;
            foreach (var old in transform.Cast<Transform>().ToList()) { old.gameObject.SetActive(false); Destroy(old.gameObject); }
            Build();
            typing.Restore(field); log.isOn = with;
        }

        private void Build()
        {
            var plugins = Subjects.There; float row = plugins.Count > 1 ? 44 : 0;       // the line with the plugin
            const float width = 740, left = 62, inner = width - 2 * left;
            Look.Paint(Look.New("Shade", transform).Fill(), null, new Color(0, 0, 0, .65f));
            var box = Look.New("Parchment", transform); box.sizeDelta = new Vector2(width, 592 + row);
            Look.Paint(box, "ParchmentTextBox", Color.white);
            title = Look.Label(Look.New("Title", box).At(left, 30, inner, 44), Look.OfTitles, 30, "");
            hint = Look.Label(Look.New("Hint", box).At(left, row + 74, inner, 26), Look.OfTexts, 17, "");

            var paper = Look.New("Field", box).At(left, row + 108, inner, 236);
            paper.gameObject.SetActive(false);                                         // a field wants its parts when it wakes up
            var face = Look.Paint(paper, "ParchmentBoxBrownOutline", Color.white);
            field = paper.gameObject.AddComponent<InputField>();
            field.textComponent = Look.Plain(Look.New("Text", paper).Fill(14, 10), 18, Color.black);
            field.placeholder = Look.Plain(Look.New("Placeholder", paper).Fill(14, 10), 18, new Color(0, 0, 0, .4f));
            field.targetGraphic = face; field.transition = Selectable.Transition.None; field.navigation = new Navigation { mode = Navigation.Mode.None };
            field.lineType = InputField.LineType.MultiLineNewline; field.characterLimit = 4000;
            field.customCaretColor = true; field.caretColor = Color.black; field.caretWidth = 2; field.selectionColor = new Color(.72f, .56f, .32f, .5f);
            paper.gameObject.SetActive(true);

            log = Look.Flower(Look.New("Log", box).At(left + 4, row + 354, 240, 36), Reporter.Say("로그 파일 포함하기", "Include the log file"), 19);
            log.isOn = true;
            along = Look.Flower(Look.New("File", box).At(left + 264, row + 354, 300, 36), "", 19);
            along.onValueChanged.AddListener(on => wanted = on);

            string korean = "문제를 찾는 데 쓰도록 화면에 보이는 글과 게임, 플러그인, 운영 체제의 버전이 함께 전송됩니다.\n사용자 이름과 메일 주소 등은 지우고 보내며, 제보는 비공개로 등록됩니다.",
                english = "The texts on screen and the versions of the game, plugins and system are sent along.\nYour user name, mail address and the like are removed, and reports are not public.";
            if (plugins.Select(p => p.Key).FirstOrDefault(k => k != KeyCode.None) is var key && key != KeyCode.None) { korean += $"\n어느 화면에서든 {key} 키를 누르면 이 창이 열립니다."; english += $"\nPress {key} on any screen to open this window."; }
            Look.Label(Look.New("Note", box).At(left, row + 396, inner, 66), Look.OfTexts, 14, Reporter.Say(korean, english)).color = new Color(.36f, .25f, .15f);
            says = Look.Label(Look.New("Says", box).At(left, row + 462, inner, 26), Look.OfTexts, 17, "");
            cancel = Look.MenuButton(box, "Cancel", Reporter.Say("취소", "Cancel"), 22, Close).GetComponent<Button>(); ((RectTransform)cancel.transform).At(width / 2 - 240, row + 494, 235, 80);
            send = Look.MenuButton(box, "Send", Reporter.Say("보내기", "Send"), 22, Send).GetComponent<Button>(); ((RectTransform)send.transform).At(width / 2 + 5, row + 494, 235, 80);

            if (plugins.Count < 2) return;
            Look.Label(Look.New("Plugin", box).At(206, 78, 80, 34), Look.OfTexts, 18, Reporter.Say("플러그인", "Plugin"), TextAlignmentOptions.Right);
            picker = new Picker(Look.New("Picker", box).At(298, 78, 236, 34), transform, plugins.Select(p => Reporter.Say(p.Name, p.English)), which => { Choose(plugins[which]); field.ActivateInputField(); });
        }

        /// <summary>What the report is about. What has been typed stays.</summary>
        private void Choose(Subject plugin)
        {
            about = plugin; file = null;
            try { file = about.File?.Invoke(); }
            catch (Exception e) { Reporter.Failed("Finding the file for a report", e); }
            title.text = Reporter.Title(about);
            hint.text = Reporter.Say(about.Hint);
            ((Text)field.placeholder).text = Reporter.Say(about.Example);
            picker?.Show(Subjects.There.IndexOf(about));

            along.gameObject.SetActive(about.File != null);
            var words = along.GetComponentInChildren<TextMeshProUGUI>(true); words.text = Reporter.Say(about.Along) ?? ""; words.alpha = file == null ? .45f : 1;
            along.SetIsOnWithoutNotify(file != null && wanted);
        }

        private void Show()
        {
            gameObject.SetActive(true);
            block.Join();
            Say("");
            field.ActivateInputField();
        }

        private void Close()
        {
            if (busy) return;
            picker?.Close();
            typing.Leave(field);
            gameObject.SetActive(false);
        }

        private void Say(string what) { if (says.text != what) says.text = what; }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                escape = true;
                if (picker != null && picker.IsOpen) picker.Close();
                else if (!busy) { Close(); return; }
            }
            typing.Follow(field);
            send.interactable = !busy && typing.Text.Trim() != "";
            cancel.interactable = field.interactable = log.interactable = !busy;
            along.interactable = !busy && file != null;
            if (picker != null) picker.Works = !busy;
        }

        private void Send()
        {
            if (busy) return;
            busy = true;
            Say(Sends);
            StartCoroutine(Through(Sending(), e => { Reporter.Failed("Sending a report", e); busy = false; Say(Reporter.Say("보내지 못했습니다. 게임을 다시 켠 뒤에 해 보세요.", "It could not be sent. Please try again after restarting the game.")); }));
        }

        private static string Sends => Reporter.Say("보내는 중입니다...", "Sending...");

        private IEnumerator Sending()
        {
            yield return null;                                                         // so that the player sees that something is going on
            var with = along.isOn && file is KeyValuePair<string, Func<byte[]>> f ? new Enclosure { Name = f.Key, Bytes = f.Value } : null;
            if (with != null) { var written = Task.Run(with.Write); while (!written.IsCompleted) yield return null; }
            var post = new Post();
            yield return post.Send(Reporter.Sender, Contents.Write(about, typing.Text.Trim(), moment, log.isOn, with), (text, of) => Say($"{Sends} ({text}/{of})"));
            busy = false;
            Say(post.Says);
            if (post.Number == 0) yield break;
            typing.Clear(field);
            yield return new WaitForSecondsRealtime(2);
            if (typing.Text == "") Close();                                            // unless another one has been begun
        }

        /// <summary>A coroutine with all that it waits for. An error ends it, instead of leaving the window in the middle of things.</summary>
        private static IEnumerator Through(IEnumerator all, Action<Exception> failed)
        {
            var open = new Stack<IEnumerator>(); open.Push(all);
            while (open.Count > 0)
            {
                object next;
                try { if (!open.Peek().MoveNext()) { open.Pop(); continue; } next = open.Peek().Current; }
                catch (Exception e) { failed(e); yield break; }
                if (next is IEnumerator inner) open.Push(inner); else yield return next;
            }
        }
    }
}
