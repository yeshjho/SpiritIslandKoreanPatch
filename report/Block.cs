// While the window is open, the game behind it waits, as it does behind its own menu: the map stays where it is, its keys do nothing, and no step of the
// game goes on that would have to be looked at.
using System.Linq;
using Handelabra.SpiritIsland.View;
using HarmonyLib;
using UnityEngine;

namespace SpiritIslandReport
{
    internal sealed class Block : BlockingPanel
    {
        private static readonly System.Reflection.FieldInfo chat = AccessTools.Field(typeof(TextChatButton), "HotkeyBlockingObjects");

        /// <summary>
        /// Every time the window opens: another game may have begun. The game asks all panels in its list, so none of them may ever be destroyed; the window
        /// is only switched off.
        /// </summary>
        public void Join()
        {
            foreach (var game in FindObjectsOfType<GameViewController>()) if (!game.BlockingPanels.Contains(this)) game.BlockingPanels.Add(this);
            foreach (var button in FindObjectsOfType<TextChatButton>())        // T would open the chat
                if (chat?.GetValue(button) is GameObject[] before && !before.Contains(gameObject)) chat.SetValue(button, before.Append(gameObject).ToArray());
        }
    }
}
