// The field the player writes in: Unity's, made fit for Korean. The system puts a syllable together outside of the text (Input.compositionString), and
// when the next one is begun it comes into the text as a letter. Unity counts the new one as if it were in the text already: in the middle of a text
// the letters get into another order, and where something is chosen the first one is lost. And when the player clicks somewhere else in the text, the
// syllable that is not finished goes there with the caret.
// Unity's field also chooses everything when it gets the keyboard, so that the next key would replace all of it.
using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SpiritIslandReport
{
    internal sealed class Field : InputField
    {
        private string before = "";                                                    // what the system had in the last frame
        private string put = "";                                                       // the syllable that a click has put into the text
        private bool gone;                                                             // the system has let go of it
        private float until;                                                           // so long it may still write it itself

        /// <summary>What is chosen, or twice where the next letter goes.</summary>
        public int From => Mathf.Min(m_CaretPosition, m_CaretSelectPosition);
        public int To => Mathf.Max(m_CaretPosition, m_CaretSelectPosition);
        /// <summary>The syllable that is not in the text yet.</summary>
        public string Half => isFocused && (put == "" || gone) ? Input.compositionString ?? "" : "";

        protected override void Append(char letter)
        {
            if (put != "" && put[0] == letter) { put = put.Substring(1); return; }
            if (string.IsNullOrEmpty(Input.compositionString)) { base.Append(letter); return; }
            string was = m_Text; int caret = m_CaretPosition, other = m_CaretSelectPosition, at = From;
            m_Text = was.Remove(at, To - at); m_CaretPosition = m_CaretSelectPosition = at;
            int had = m_Text.Length; base.Append(letter);
            if (m_Text.Length > had) m_CaretPosition = m_CaretSelectPosition = at + m_Text.Length - had;
            else { m_Text = was; m_CaretPosition = caret; m_CaretSelectPosition = other; }          // there was no room for it
        }

        /// <summary>What is chosen goes as soon as a syllable is begun in its place. Unity would leave it there until that is finished.</summary>
        public override void OnUpdateSelected(BaseEventData data)
        {
            base.OnUpdateSelected(data);
            string now = isFocused ? Input.compositionString ?? "" : "";
            if (before == "" && now != "" && From != To)
            {
                int at = From; m_Text = m_Text.Remove(at, To - at); m_CaretPosition = m_CaretSelectPosition = at;
                UpdateLabel();
            }
            before = now;
        }

        /// <summary>The unfinished syllable stays where it is, and whatever is typed next begins a new one.</summary>
        public override void OnPointerDown(PointerEventData press)
        {
            string half = Half;
            if (half != "" && press.button == PointerEventData.InputButton.Left && Drop())
            {
                Append(half);
                put = half; gone = false; until = Time.unscaledTime + .3f;
            }
            base.OnPointerDown(press);
        }

        protected override void LateUpdate()
        {
            bool had = isFocused; base.LateUpdate();
            if (isFocused && !had) MoveTextEnd(false);
            if (put == "") return;
            // the system may take its time to forget the syllable, or write it after all. It must not be there twice
            string now = Input.compositionString ?? "";
            if (gone && (now != "" || Time.unscaledTime > until)) put = "";
            gone |= now == "";
            UpdateLabel();
        }

        // ---- Windows, which puts the syllables together

        [DllImport("user32.dll")] private static extern IntPtr GetFocus();
        [DllImport("imm32.dll")] private static extern IntPtr ImmGetContext(IntPtr window);
        [DllImport("imm32.dll")] private static extern bool ImmReleaseContext(IntPtr window, IntPtr context);
        [DllImport("imm32.dll")] private static extern bool ImmNotifyIME(IntPtr context, uint action, uint index, uint value);

        /// <summary>It forgets the syllable that it has. false: it does not, or this is a Mac.</summary>
        private static bool Drop()
        {
            const uint NI_COMPOSITIONSTR = 0x15, CPS_CANCEL = 4;
            try
            {
                var window = GetFocus(); var context = ImmGetContext(window);
                if (context == IntPtr.Zero) return false;
                try { return ImmNotifyIME(context, NI_COMPOSITIONSTR, CPS_CANCEL, 0); } finally { ImmReleaseContext(window, context); }
            }
            catch (Exception) { return false; }
        }
    }
}
