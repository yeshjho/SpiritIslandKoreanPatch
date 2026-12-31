// The texts on the screen, with the English behind them. This is what a wrong translation is found with: players write 'this card', and here is
// which one, what the game wanted to say, and where on the screen it is.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Handelabra.SpiritIsland.View;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SpiritIslandReport
{
    /// <summary>A text on the screen.</summary>
    internal sealed class Seen
    {
        /// <summary>The objects it sits in, from the outside to the label.</summary>
        public string Path;
        /// <summary>In pixels, from the upper left corner of the window.</summary>
        public Rect Place;
        public float Size;
        /// <summary>English is null if the plugin knows no other language of it: it shows the same as Text.</summary>
        public string Text, English;
        /// <summary>It is longer than its place, or the mouse was on it.</summary>
        public bool Overflows, Pointed;
    }

    internal static class Labels
    {
        /// <summary>All that can be seen: the uppermost canvas first, and in each the order of its objects. mouse: where it is, if that means something.</summary>
        public static List<Seen> OnScreen(Vector2? mouse)
        {
            var found = new List<(Seen Text, float Layer, int[] Order)>(); var known = Known.ToList();
            foreach (var label in UnityEngine.Object.FindObjectsOfType<TMP_Text>()) Take(label, label.text, label.fontSize, label.isTextOverflowing);
            foreach (var label in UnityEngine.Object.FindObjectsOfType<Text>()) Take(label, label.text, label.fontSize, false);
            found.Sort((a, b) => a.Layer != b.Layer ? b.Layer.CompareTo(a.Layer) : Compare(a.Order, b.Order));
            return found.Select(f => f.Text).ToList();

            void Take(Graphic label, string text, float size, bool overflows)
            {
                if (!label.isActiveAndEnabled || !HasWords(text) || Alpha(label) < .05f || OfPlayer(label) || label.transform.parent is Transform p && p.name == Places.Name) return;
                var canvas = label.canvas == null ? null : label.canvas.rootCanvas;
                var place = Area((RectTransform)label.transform, canvas);
                foreach (var mask in label.GetComponentsInParent<Component>().Where(c => c is RectMask2D m && m.enabled || c is Mask n && n.enabled)) place = Common(place, Area((RectTransform)mask.transform, canvas));
                place = Common(place, new Rect(0, 0, Screen.width, Screen.height));
                if (place.width < 2 || place.height < 2) return;
                var both = known.Select(k => k(label)).FirstOrDefault(b => b != null);
                found.Add((new Seen
                {
                    Path = PathOf(label.transform), Place = new Rect(place.x, Screen.height - place.yMax, place.width, place.height), Size = size,
                    Text = both?.Key ?? text, English = both?.Value, Overflows = overflows, Pointed = mouse != null && place.Contains(mouse.Value),
                }, canvas == null ? float.MinValue : canvas.sortingOrder, OrderOf(label.transform)));
            }
        }

        /// <summary>The plugins that know the original of a label.</summary>
        private static IEnumerable<Func<Component, KeyValuePair<string, string>?>> Known => Subjects.There.Select(s => s.Both).Where(b => b != null);

        /// <summary>The object under the mouse, if it is one of the interface.</summary>
        public static string Under(Vector2 mouse)
        {
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = mouse }, hits);
            return hits.Count == 0 ? null : PathOf(hits[0].gameObject.transform);
        }

        private static readonly Regex mark = new Regex(@"<[^<>]*>|\{[^{}]*\}", RegexOptions.CultureInvariant), word = new Regex(@"[^\W\d_A-Za-z]|\b(?![IVXLC]+\b)[A-Za-z]{2}", RegexOptions.CultureInvariant);
        /// <summary>Not only icons, numbers and the like.</summary>
        private static bool HasWords(string text) => !string.IsNullOrEmpty(text) && word.IsMatch(mark.Replace(text, " "));

        /// <summary>What a player has typed, here or in the chat, is nobody else's business.</summary>
        private static bool OfPlayer(Graphic label)
        {
            var field = label.GetComponentInParent<TMP_InputField>(); var old = label.GetComponentInParent<InputField>();
            return field != null && field.textComponent == label || old != null && old.textComponent == label || label.GetComponentInParent<TextChatWindow>() != null;
        }

        private static float Alpha(Graphic label)
        {
            var drawn = label.canvasRenderer;                                          // letters on the map have none
            return label.color.a * (drawn == null ? 1 : drawn.GetAlpha() * drawn.GetInheritedAlpha());
        }

        private static readonly Vector3[] corners = new Vector3[4];
        /// <summary>In pixels, from the lower left corner of the window.</summary>
        private static Rect Area(RectTransform box, Canvas canvas)
        {
            var camera = canvas == null ? Camera.main : canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            box.GetWorldCorners(corners);
            Vector2 low = Vector2.positiveInfinity, high = Vector2.negativeInfinity;
            foreach (var corner in corners) { Vector2 at = RectTransformUtility.WorldToScreenPoint(camera, corner); low = Vector2.Min(low, at); high = Vector2.Max(high, at); }
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }

        private static Rect Common(Rect a, Rect b) => Rect.MinMaxRect(Mathf.Max(a.xMin, b.xMin), Mathf.Max(a.yMin, b.yMin), Mathf.Min(a.xMax, b.xMax), Mathf.Min(a.yMax, b.yMax));

        private static IEnumerable<Transform> Outwards(Transform of) { for (var t = of; t != null; t = t.parent) yield return t; }
        private static string PathOf(Transform of) => string.Join("/", Outwards(of).Select(t => t.name.Replace("(Clone)", "").Trim()).Reverse());
        private static int[] OrderOf(Transform of) => Outwards(of).Select(t => t.GetSiblingIndex()).Reverse().ToArray();
        private static int Compare(int[] a, int[] b)
        {
            for (int i = 0; i < a.Length && i < b.Length; i++) if (a[i] != b[i]) return a[i].CompareTo(b[i]);
            return a.Length.CompareTo(b.Length);
        }

        // ---- on paper

        private static readonly Regex sprite = new Regex("<sprite name=\"?([^\">]*)\"?[^>]*>", RegexOptions.CultureInvariant);
        /// <summary>One line, with the icons as the translation tables write them.</summary>
        public static string Line(string text) => sprite.Replace(text, "{$1}").Replace("\r", "").Replace("\n", "\\n");

        /// <summary>
        /// Two or three lines for each text: '[path] what is special; place and size', '한: ...' and '영: ...'. A text that stands in several places comes
        /// once, with their number.
        /// </summary>
        public static string List(List<Seen> seen, Names names)
        {
            var lines = new List<string>(); bool knows = Known.Any();
            foreach (var same in seen.GroupBy(s => (s.Text, s.English)))
            {
                var s = same.FirstOrDefault(x => x.Pointed) ?? same.First(); var about = new List<string>();
                if (same.Any(x => x.Pointed)) about.Add("마우스가 있던 곳");
                if (same.Any(x => x.Overflows)) about.Add("칸을 넘침");
                if (same.Count() > 1) about.Add($"같은 글 {same.Count()}개");
                about.Add($"{s.Place.x:0},{s.Place.y:0} {s.Place.width:0}x{s.Place.height:0}, 글자 {s.Size:0.#}");
                lines.Add($"[{s.Path}] {string.Join("; ", about)}");
                var (text, english) = names.Hide(Line(s.Text), s.English == null ? null : Line(s.English));
                bool korean = text.Any(c => c >= '가' && c <= '힣');
                lines.Add((korean ? "한: " : "영: ") + text + (korean || english != null || !knows ? "" : "   (번역 없음)"));
                if (english != null) lines.Add("영: " + english);
                lines.Add("");
            }
            return string.Join("\n", lines).TrimEnd();
        }
    }
}
