// Pictures, letters and buttons as the game has them, taken from what it has loaded.
using System;
using System.Collections.Generic;
using System.Linq;
using Handelabra.SpiritIsland.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SpiritIslandReport
{
    internal static class Look
    {
        /// <summary>The letters of the game's buttons, of its titles, and of its longer texts.</summary>
        public const string OfButtons = "ReemKufi-Glow", OfTitles = "ReemKufi-Regular SDF", OfTexts = "FLINLMRG SDF";
        public static readonly Color Ink = new Color(.2f, .12f, .06f), Paper = new Color(.93f, .87f, .72f);

        private static readonly Dictionary<string, UnityEngine.Object> loaded = new Dictionary<string, UnityEngine.Object>();
        /// <summary>One of the things the game has loaded, by its name. It stays loaded from then on.</summary>
        private static T Loaded<T>(string name) where T : UnityEngine.Object
        {
            if (!loaded.TryGetValue(name, out var o) || o == null) loaded[name] = o = Resources.FindObjectsOfTypeAll<T>().FirstOrDefault(x => x.name == name);
            return (T)o;
        }

        private static readonly Dictionary<string, TMP_FontAsset> fonts = new Dictionary<string, TMP_FontAsset>();
        /// <summary>
        /// A font of the game with Korean letters. In a game there can be a second one of the same name, from another file, that has not been given any.
        /// </summary>
        private static TMP_FontAsset Letters(string name)
        {
            if (fonts.TryGetValue(name, out var known) && known != null) return known;
            var all = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().Where(f => f.name == name || f.name == OfTitles).OrderBy(f => f.name == name ? 0 : 1).ToList();
            return fonts[name] = all.FirstOrDefault(HasKorean) ?? all.FirstOrDefault();
        }
        private static bool HasKorean(TMP_FontAsset font) { try { return font.HasCharacter('한', true); } catch (Exception) { return false; } }

        public static RectTransform New(string name, Transform parent)
        {
            var o = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            o.transform.SetParent(parent, false);
            return (RectTransform)o.transform;
        }

        /// <summary>From the upper left corner of its parent.</summary>
        public static RectTransform At(this RectTransform box, float x, float y, float width, float height)
        {
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(0, 1);
            box.anchoredPosition = new Vector2(x, -y); box.sizeDelta = new Vector2(width, height);
            return box;
        }

        /// <summary>As large as its parent, less a margin.</summary>
        public static RectTransform Fill(this RectTransform box, float x = 0, float y = 0)
        {
            box.anchorMin = Vector2.zero; box.anchorMax = Vector2.one;
            box.offsetMin = new Vector2(x, y); box.offsetMax = new Vector2(-x, -y);
            return box;
        }

        /// <summary>without: the colour if the game has no such picture any more.</summary>
        public static Image Paint(RectTransform box, string sprite, Color color, Color? without = null)
        {
            var image = box.gameObject.AddComponent<Image>();
            image.sprite = sprite == null ? null : Loaded<Sprite>(sprite);
            image.type = image.sprite != null && image.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            image.color = sprite != null && image.sprite == null ? without ?? Paper : color;
            return image;
        }

        public static TextMeshProUGUI Label(RectTransform box, string font, float size, string text, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            var label = box.gameObject.AddComponent<TextMeshProUGUI>();
            if (Letters(font) is TMP_FontAsset letters) label.font = letters;
            label.fontSize = size; label.color = Ink; label.alignment = alignment; label.raycastTarget = false;
            label.text = text;
            return label;
        }

        /// <summary>One of the parchment buttons of the game's menus, in their size: 235 x 80 with the shadow.</summary>
        public static RectTransform MenuButton(Transform parent, string name, string text, float size, Action click)
        {
            var box = New(name, parent); box.sizeDelta = new Vector2(235, 80);
            var button = box.gameObject.AddComponent<Button>();
            button.targetGraphic = Paint(box, "MenuButtonRegular", Color.white);
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState { highlightedSprite = Loaded<Sprite>("MenuButtonHighlighted"), pressedSprite = Loaded<Sprite>("MenuButtonPressed"), disabledSprite = Loaded<Sprite>("MenuButtonDisabled") };
            button.navigation = new Navigation { mode = Navigation.Mode.None };        // the arrow keys belong to the game
            button.onClick.AddListener(() => click());
            box.gameObject.AddComponent<PointerSFX>();
            var label = Label(New("Text", box).Fill(), OfButtons, size, text);
            label.color = Color.black; label.fontStyle = FontStyles.Bold; label.enableWordWrapping = false;
            var place = (RectTransform)label.transform; place.anchoredPosition = new Vector2(7.5f, -5); place.sizeDelta = new Vector2(-65, -30);
            return box;
        }

        /// <summary>One of the flowers that the game has for a choice of yes or no.</summary>
        public static Toggle Flower(RectTransform box, string text, float size)
        {
            Paint(box, null, Color.clear);                                             // the words can be pressed as well
            float side = box.sizeDelta.y;
            var off = New("Off", box).At(0, 0, side, side); var on = New("On", off).Fill();
            var toggle = box.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = Paint(off, "FlowerToggleUnchecked", Color.white);
            toggle.graphic = Paint(on, "FlowerToggleChecked", Color.white, Ink);
            toggle.navigation = new Navigation { mode = Navigation.Mode.None };
            var label = Label(New("Text", box).Fill(), OfTexts, size, text, TextAlignmentOptions.Left);
            label.enableWordWrapping = false; ((RectTransform)label.transform).offsetMin = new Vector2(side + 8, 0);
            return toggle;
        }

        private static Font typed;
        /// <summary>
        /// Letters for what the player types. The fonts of the game hold a fixed number of syllables, and what is missing would not be seen;
        /// those of the computer have all.
        /// </summary>
        public static Font Typed => typed != null ? typed : typed = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" }, 18);

        public static Text Plain(RectTransform box, int size, Color color)
        {
            var text = box.gameObject.AddComponent<Text>();
            text.font = Typed; text.fontSize = size; text.color = color; text.alignment = TextAnchor.UpperLeft; text.supportRichText = false; text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }
    }
}
