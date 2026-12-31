// The buttons in the game's menus: below its own 'Help & Feedback' in the menu of a game, beside 'Share' on the result screen, and in the
// free corner of the main menu. There is one for all plugins: in the window another one can be chosen.
using System;
using System.Linq;
using Handelabra.SpiritIsland.View;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SpiritIslandReport
{
    internal static class Places
    {
        /// <summary>That of every button, whichever plugin it is for.</summary>
        public const string Name = "Report Button";

        /// <summary>The plugin that the buttons are for.</summary>
        private static Subject Owner => Subjects.There.FirstOrDefault(s => s.Buttons);

        /// <summary>A scene has been loaded.</summary>
        public static void Add(Scene scene, LoadSceneMode mode)
        {
            if (Subjects.Host != Reporter.Own) return;
            foreach (var root in scene.GetRootGameObjects())
            {
                Try(root.GetComponentInChildren<MenuPanel>(true), InGame);
                if (Owner == null) continue;
                Try(root.GetComponentInChildren<EndGameViewController>(true), OnResult);
                Try(root.GetComponentInChildren<MainMenuViewController>(true), InMainMenu);
            }
        }

        private static void Try<T>(T screen, Action<T> add) where T : Component
        {
            if (screen == null) return;
            try { add(screen); }
            catch (Exception e) { Reporter.Failed("The button for reports in " + typeof(T).Name, e); }
        }

        private static RectTransform Button(Transform parent)
        {
            var owner = Owner;
            return Look.MenuButton(parent, Name, Reporter.Title(owner), 18, () => Reporter.Show(owner, false));
        }

        /// <summary>
        /// The buttons of this menu stand one below the other by themselves. Whom ours is for is seen each time the menu comes up: during a replay it is
        /// for the replay, and without the Korean patch it is there only then.
        /// </summary>
        private static void InGame(MenuPanel menu)
        {
            if (Owner == null && Subjects.There.All(s => s.Now == null)) return;
            var theirs = menu.GetComponentInChildren<SIFeedbackButton>(true).transform; Subject about = null;
            var ours = Look.MenuButton(theirs.parent, Name, "", 18, () => Reporter.Show(about, false)); var name = ours.GetComponentInChildren<TextMeshProUGUI>(true);
            ours.SetSiblingIndex(theirs.GetSiblingIndex() + 1);
            var opening = menu.gameObject.AddComponent<Opening>();
            opening.Does = () => Try(menu, _ =>
            {
                var now = Subjects.Now; about = now ?? Owner;
                ours.gameObject.SetActive(about != null);
                if (about != null) name.text = Reporter.Title(about);
                // that of the first files (Reporter.TakeOver)
                foreach (Transform other in theirs.parent) if (other.name == Name && other != ours) other.gameObject.SetActive(now == null);
            });
            opening.Does();
        }

        private static void OnResult(EndGameViewController screen)
        {
            var theirs = screen.FeedbackButton.transform;
            var ours = Button(theirs.parent);
            ours.anchorMin = ours.anchorMax = ours.pivot = Vector2.zero;
            ours.SetSiblingIndex(theirs.GetSiblingIndex() + 1);
            ours.gameObject.AddComponent<FirstFree>().Screen = screen;
        }

        private static void InMainMenu(MainMenuViewController screen)
        {
            var news = screen.NewsPanel.transform;
            var ours = Button(news.parent);
            ours.anchorMin = ours.anchorMax = ours.pivot = Vector2.zero; ours.anchoredPosition = new Vector2(0, 10);
            ours.SetSiblingIndex(news.GetSiblingIndex());
            ours.gameObject.AddComponent<AfterIntro>().Screen = screen;
        }
    }

    /// <summary>Each time its object comes up.</summary>
    internal sealed class Opening : MonoBehaviour
    {
        public Action Does;
        private void OnEnable() => Does?.Invoke();
    }

    /// <summary>
    /// Puts the button of the result screen in the first of its places where nothing stands. What does depends on how many spirits there were and
    /// whether they are shown, on how wide the window is, on the chat and the notices of the game, and on the buttons of other plugins.
    /// </summary>
    internal sealed class FirstFree : MonoBehaviour
    {
        /// <summary>From the left, from below, and how wide.</summary>
        private static readonly Vector3[] places =
        {
            new Vector3(240, 10, 235), new Vector3(290, 10, 235),                      // beside 'Share', and there beside the chat
            new Vector3(240, 10, 165), new Vector3(290, 10, 165),                      // the same where the window is less wide
            new Vector3(240, 80, 235), new Vector3(0, 150, 235),                       // beside 'Help & Feedback', and above it
            new Vector3(155, 150, 235)                                                 // beside the spirit that is there from three on
        };

        public EndGameViewController Screen;
        private int now = -1;

        private void Awake() => Put(0);

        private void LateUpdate()
        {
            try
            {
                int to = 0;
                while (to < places.Length - 1 && Taken(places[to])) to++;
                if (to != now) Put(to);
            }
            catch (Exception e) { Reporter.Failed("The place of the button on the result screen", e); Destroy(this); }
        }

        private void Put(int to)
        {
            now = to;
            var ours = (RectTransform)transform; var place = places[to];
            ours.anchoredPosition = place; ours.sizeDelta = new Vector2(place.z, ours.sizeDelta.y);
        }

        private bool Taken(Vector3 place)
        {
            var home = (RectTransform)transform.parent;
            // what is seen of a button: around it are its shadow and some air
            var ours = new Rect(home.rect.xMin + place.x + 22, home.rect.yMin + place.y + 12, place.z - 32, 46);
            bool Meets(Transform other)
            {
                if (other == transform || !other.gameObject.activeInHierarchy || !(other is RectTransform box)) return false;
                Vector2 from = home.InverseTransformPoint(box.TransformPoint(box.rect.min)), to = home.InverseTransformPoint(box.TransformPoint(box.rect.max));
                return ours.Overlaps(Rect.MinMaxRect(from.x, from.y, to.x, to.y));
            }
            for (int i = 0; i < home.childCount; i++) if (Meets(home.GetChild(i))) return true;
            var details = Screen.HideDetailsButton.transform.parent;
            for (int i = 0; i < details.childCount; i++) if (details.GetChild(i).GetComponent<SpiritView>() != null && Meets(details.GetChild(i))) return true;
            return false;
        }
    }

    /// <summary>Something of the main menu that is not there while the ships come in.</summary>
    internal sealed class AfterIntro : MonoBehaviour
    {
        public MainMenuViewController Screen;
        private static readonly System.Reflection.FieldInfo finished = AccessTools.Field(typeof(MainMenuViewController), "_animationFinished");
        private CanvasGroup group;

        private void Start()
        {
            group = gameObject.AddComponent<CanvasGroup>();
            Show(Over ? 1 : 0);
        }

        private void Update()
        {
            if (Over) Show(group.alpha + Time.unscaledDeltaTime);
            if (group.alpha >= 1) Destroy(this);
        }

        private bool Over => finished == null || Screen == null || (bool)finished.GetValue(Screen);
        private void Show(float alpha) { group.alpha = Mathf.Min(1, alpha); group.blocksRaycasts = alpha > .5f; }
    }
}
