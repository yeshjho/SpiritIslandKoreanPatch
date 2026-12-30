// What the player has typed. Unity's field would lose some of it: Esc puts back the text from when the field got the keyboard, getting the keyboard
// selects everything, so that the next key replaces it, and a syllable that is still being put together (Korean is written that way) is not in the
// text yet and is gone when something else is pressed.
using UnityEngine;
using UnityEngine.UI;

namespace SpiritIslandReport
{
    internal sealed class Typing
    {
        private string text = "", half = "";
        private int at;
        private bool had;

        /// <summary>With the syllable that is not finished yet.</summary>
        public string Text => text.Insert(at, half);

        /// <summary>Every frame.</summary>
        public void Follow(InputField field)
        {
            bool has = field.isFocused;
            if (has && !had) field.MoveTextEnd(false);
            if (!has && had && (field.wasCanceled || field.text == text)) Restore(field);
            had = has; text = field.text; half = has ? Input.compositionString ?? "" : "";
            at = Mathf.Clamp(field.caretPosition - half.Length, 0, text.Length);
        }

        /// <summary>The field has what was there in the last frame.</summary>
        public void Restore(InputField field) { if (field.text != Text) field.text = Text; }

        /// <summary>The window closes. All of it is in the field, and the next time the keyboard comes to it anew.</summary>
        public void Leave(InputField field) { Restore(field); text = field.text; half = ""; had = false; }

        public void Clear(InputField field) { text = half = ""; at = 0; field.text = ""; }
    }
}
