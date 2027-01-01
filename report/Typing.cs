// What the player has typed. Unity's field would lose some of it: Esc puts back the text from when the field got the keyboard, and a syllable that is
// still being put together (Korean is written that way) is not in the text yet and is gone when something else is pressed.
using System;

namespace SpiritIslandReport
{
    internal sealed class Typing
    {
        private string text = "", half = "";
        private int from, to;                                                          // where that syllable goes: in place of what is chosen
        private bool had;

        /// <summary>With the syllable that is not finished yet.</summary>
        public string Text => half == "" ? text : text.Remove(from, to - from).Insert(from, half);

        /// <summary>Every frame.</summary>
        public void Follow(Field field)
        {
            bool has = field.isFocused, same = field.text == text;
            if (!has && had && (field.wasCanceled || same)) Restore(field);
            had = has; text = field.text; from = field.From; to = field.To; half = has ? field.Half : "";
            if (!same && text.Substring(0, from).EndsWith(half, StringComparison.Ordinal)) half = "";         // it has just come into the text, and is still to be seen beside it
            if (text.Length - (to - from) + half.Length > field.characterLimit) half = "";
        }

        /// <summary>The field has what was there in the last frame.</summary>
        public void Restore(Field field) { if (field.text != Text) field.text = Text; }

        /// <summary>The window closes. All of it is in the field, and the next time the keyboard comes to it anew.</summary>
        public void Leave(Field field) { Restore(field); text = field.text; half = ""; had = false; }

        public void Clear(Field field) { text = half = ""; field.text = ""; }
    }
}
