// A box with one of several things in it. When it is pressed, all of them come up below it, to choose from.
using System;
using System.Collections.Generic;
using Handelabra.SpiritIsland.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SpiritIslandReport
{
    internal sealed class Picker
    {
        private const float High = 34, Rim = 5, Before = 14;                            // Before: the words
        private readonly RectTransform place, list, paper;
        private readonly Button box;
        private readonly TextMeshProUGUI shown;
        private readonly List<Button> lines = new List<Button>();

        /// <summary>place: of the box. window: all that can be pressed. While the choices are there, a click anywhere else puts them away.</summary>
        public Picker(RectTransform place, Transform window, IEnumerable<string> names, Action<int> choose)
        {
            this.place = place;
            box = Pressed(place, "ParchmentBoxBrownOutline", Color.white, new Color(1, .95f, .86f), Open);
            shown = Name(place, "", Before);
            var arrow = Look.New("Arrow", place); arrow.anchorMin = arrow.anchorMax = new Vector2(1, .5f); arrow.sizeDelta = new Vector2(12, 8); arrow.anchoredPosition = new Vector2(-18, 0);
            var down = arrow.gameObject.AddComponent<Down>(); down.color = Look.Ink; down.raycastTarget = false;

            list = Look.New("Choices", window).Fill();
            list.gameObject.SetActive(false);
            Look.Paint(list, null, Color.clear);
            var away = list.gameObject.AddComponent<Button>(); away.transition = Selectable.Transition.None; away.navigation = None; away.onClick.AddListener(Close);
            paper = Look.New("Paper", list);
            Look.Paint(paper, "ParchmentBoxBrownOutline", Color.white);
            foreach (var name in names)
            {
                int which = lines.Count;
                var line = Look.New("Choice", paper).At(Rim, Rim + which * High, place.sizeDelta.x - 2 * Rim, High);
                lines.Add(Pressed(line, null, Color.clear, Brown(.45f), () => { Close(); choose(which); }));
                Name(line, name, Before - Rim);
            }
            paper.At(0, 0, place.sizeDelta.x, 2 * Rim + lines.Count * High);
        }

        public bool IsOpen => list.gameObject.activeSelf;
        public bool Works { set => box.interactable = value; }

        public void Show(int which)
        {
            shown.text = lines[which].GetComponentInChildren<TextMeshProUGUI>(true).text;
            for (int i = 0; i < lines.Count; i++) { var colors = lines[i].colors; colors.normalColor = colors.selectedColor = i == which ? Brown(.25f) : Color.clear; lines[i].colors = colors; }
        }

        private static Color Brown(float strong) => new Color(.72f, .56f, .32f, strong);

        private void Open()
        {
            list.gameObject.SetActive(true);
            list.SetAsLastSibling();
            paper.position = place.TransformPoint(new Vector3(place.rect.xMin, place.rect.yMin + 2));
        }

        public void Close() => list.gameObject.SetActive(false);

        private static readonly Navigation None = new Navigation { mode = Navigation.Mode.None };        // the arrow keys belong to the game

        /// <summary>under: its colour while the mouse is on it.</summary>
        private static Button Pressed(RectTransform box, string picture, Color color, Color under, Action click)
        {
            var button = box.gameObject.AddComponent<Button>();
            button.targetGraphic = Look.Paint(box, picture, Color.white);
            button.colors = new ColorBlock
            {
                normalColor = color, selectedColor = color, highlightedColor = under, pressedColor = under * new Color(.85f, .85f, .85f, 1), disabledColor = new Color(1, 1, 1, .5f), colorMultiplier = 1, fadeDuration = .05f,
            };
            button.navigation = None;
            button.onClick.AddListener(() => click());
            box.gameObject.AddComponent<PointerSFX>();
            return button;
        }

        private static TextMeshProUGUI Name(RectTransform box, string text, float before)
        {
            var label = Look.Label(Look.New("Text", box).Fill(), Look.OfTexts, 18, text, TextAlignmentOptions.Left);
            label.enableWordWrapping = false; ((RectTransform)label.transform).offsetMin = new Vector2(before, 0);
            return label;
        }
    }

    /// <summary>A triangle that points down.</summary>
    internal sealed class Down : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper to)
        {
            var r = rectTransform.rect;
            to.Clear();
            to.AddVert(new Vector3(r.xMin, r.yMax), color, default); to.AddVert(new Vector3(r.xMax, r.yMax), color, default); to.AddVert(new Vector3(r.center.x, r.yMin), color, default);
            to.AddTriangle(0, 1, 2);
        }
    }
}
