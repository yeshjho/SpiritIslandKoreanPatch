// The plugins without these files. They have no window of their own, but where a plugin that has it is there, those that are installed can be chosen in it.
// One that says something about itself (Subject) is not taken from here.
using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using Handelabra.SpiritIsland.View;
using TMPro;

namespace SpiritIslandReport
{
    internal static class Others
    {
        /// <summary>By the names they have in the window for updates (name: in their plugin.txt). Each is also the label of its reports.</summary>
        public static List<Subject> There()
        {
            var known = new[]
            {
                Of("yeshjho.spiritisland.cardsearch", new Subject
                {
                    Name = "카드 도감 검색", English = "Card Search", Facts = Searched,
                    Hint = ("잘못된 검색 결과나 오류, 바라는 점을 자유롭게 적어 주세요.", Subject.Asks),
                    Example = ("예) 무엇을 검색했을 때 어떤 카드가 안 나오거나 잘못 나왔는지", "For example: what you searched for, and which card was missing or wrong"),
                }),
                Of("yeshjho.spiritisland.minipresencetrack", new Subject
                {
                    Name = "현신 트랙 한눈에 보기", English = "Mini Presence Track",
                    Hint = ("잘못된 표시나 오류, 바라는 점을 자유롭게 적어 주세요.", Subject.Asks),
                    Example = ("예) 어떤 정령의 어느 칸이 실제와 다른지, 무엇을 했을 때 문제가 생겼는지", "For example: which space of which spirit was not as it should be, or what you did when it went wrong"),
                }),
                Of("yeshjho.spiritisland.randomizer", new Subject
                {
                    Name = "무작위 선택기", English = "Randomizer",
                    Hint = ("잘못 뽑힌 결과나 오류, 바라는 점을 자유롭게 적어 주세요.", Subject.Asks),
                    Example = ("예) 확률을 어떻게 정하고 굴렸을 때 무엇이 잘못 나왔는지", "For example: how the chances were set when you rolled, and what was wrong with the result"),
                }),
                Of("YeshjhoMainMenuAnimationSkipPlugin", new Subject { Name = "메인 메뉴 스킵", English = "Main Menu Skip" }),
            };
            return known.Where(s => s != null).ToList();
        }

        /// <summary>null: it is not installed.</summary>
        private static Subject Of(string id, Subject subject)
        {
            if (!Chainloader.PluginInfos.TryGetValue(id, out var info)) return null;
            subject.Version = info.Metadata.Version.ToString(); subject.Config = info.Instance?.Config;
            return subject;
        }

        /// <summary>What is in the search bar. The texts of the screen come without what a player has typed, but here it is what the report is about.</summary>
        private static IEnumerable<KeyValuePair<string, string>> Searched()
        {
            var library = UnityEngine.Object.FindObjectOfType<CardBrowserViewController>();
            if (library == null) yield break;
            foreach (var bar in UnityEngine.Object.FindObjectsOfType<TMP_InputField>())
                if (bar.gameObject.scene == library.gameObject.scene && !string.IsNullOrEmpty(bar.text)) yield return new KeyValuePair<string, string>("검색어", bar.text);
        }
    }
}
