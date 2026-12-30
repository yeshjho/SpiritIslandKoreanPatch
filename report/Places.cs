// The buttons in the game's menus: below its own 'Help & Feedback' in the menu of a game and on the result screen, and in the free
// corner of the main menu.
using System;
using Handelabra.SpiritIsland.View;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SpiritIslandReport
{
    internal static class Places
    {
        /// <summary>That of every button, whichever plugin it is for.</summary>
        public const string Name = "Report Button";

        /// <summary>A scene has been loaded.</summary>
        public static void Add(Scene scene, LoadSceneMode mode)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                Try(root.GetComponentInChildren<MenuPanel>(true), InGame);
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

        private static RectTransform Button(Transform parent) => Look.MenuButton(parent, Name, Reporter.Subject.Name + " 제보", 18, () => Reporter.Open(false));

        // the buttons of this menu stand one below the other by themselves
        private static void InGame(MenuPanel menu)
        {
            var theirs = menu.GetComponentInChildren<SIFeedbackButton>(true).transform;
            Button(theirs.parent).SetSiblingIndex(theirs.GetSiblingIndex() + 1);
        }

        private static void OnResult(EndGameViewController screen)
        {
            var theirs = (RectTransform)screen.FeedbackButton.transform;
            var ours = Button(theirs.parent);
            ours.anchorMin = theirs.anchorMin; ours.anchorMax = theirs.anchorMax; ours.pivot = theirs.pivot;
            ours.anchoredPosition = theirs.anchoredPosition + new Vector2(0, 70);        // as far as theirs is above the one below it
            ours.SetSiblingIndex(theirs.GetSiblingIndex() + 1);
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
