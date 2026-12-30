using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace YeshjhoKoreanFontReplacerPlugin
{
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    public class Plugin : BaseUnityPlugin
    {
        internal static new ManualLogSource Logger;

        private readonly Dictionary<string, TMP_FontAsset> fontsToReplace = new Dictionary<string, TMP_FontAsset>();

        private void Awake()
        {
            Logger = base.Logger;

            var bundle = AssetBundle.LoadFromFile(Path.Combine(Paths.PluginPath, "YeshjhoKoreanFontReplacerPlugin/yeshjho_korean_font_asset_bundle"));
            fontsToReplace["FLINLMRG SDF"] = bundle.LoadAsset<TMP_FontAsset>("경기천년제목_Medium_Modified SDF");
            fontsToReplace["ReemKufi-Regular SDF"] = bundle.LoadAsset<TMP_FontAsset>("Paperlogy-5Medium-Modified SDF");
            bundle.Unload(false);

            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            var allFonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            var replacedFontNames = new List<string>();
            var replacedFonts = new List<TMP_FontAsset>();
            foreach (var pair in fontsToReplace)
            {
                var originalFontName = pair.Key;
                var originalFont = allFonts.FirstOrDefault(font => font.name == originalFontName);
                if (originalFont == null)
                {
                    continue;
                }

                OverwriteFontMemory(originalFont, pair.Value);
                Logger.LogInfo("Successfully overwrote memory for " + originalFontName);
                replacedFontNames.Add(originalFontName);
                replacedFonts.Add(originalFont);
            }

            foreach (var fontName in replacedFontNames)
            {
                fontsToReplace.Remove(fontName);
            }

            if (fontsToReplace.Count == 0)
            {
                SceneManager.sceneLoaded -= OnSceneLoaded;
            }

            if (replacedFonts.Count > 0)
            {
                RefreshLabels(replacedFonts);
            }
        }

        private void OverwriteFontMemory(TMP_FontAsset original, TMP_FontAsset korean)
        {
            // 1.0.2에서 더한 것. 글꼴 묶음에 든 셰이더에는 Direct3D용 프로그램만 있어서, 맥 (Metal)에서는 그 셰이더로 글자를 그릴 수 없다. 그럴 때는
            // 게임이 원래 글꼴을 그리던 셰이더를 쓴다. 윈도우에서는 달라지는 것이 없다.
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11 && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D12)
            {
                korean.material.shader = original.material.shader;
            }

            original.ClearFontAssetData(true);

            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(korean), original);

            original.material = korean.material;

            var atlasTexture = AccessTools.Field(typeof(TMP_FontAsset), "m_AtlasTexture");
            if (atlasTexture != null)
            {
                atlasTexture.SetValue(original, atlasTexture.GetValue(korean));
            }

            var atlasTextures = AccessTools.Field(typeof(TMP_FontAsset), "m_AtlasTextures");
            if (atlasTextures != null)
            {
                atlasTextures.SetValue(original, atlasTextures.GetValue(korean));
            }

            if (original.material != null && korean.material != null)
            {
                var texture = korean.material.mainTexture;
                if (texture != null)
                {
                    original.material.mainTexture = texture;
                    original.material.SetTexture("_MainTex", texture);
                }
            }

            original.ReadFontAssetDefinition();
            TMPro_EventManager.ON_FONT_PROPERTY_CHANGED(true, original);
        }

        /// <summary>
        /// 1.0.1에서 더한 것. sceneLoaded는 씬의 오브젝트가 모두 깨어난 (Awake, OnEnable) 다음에 불린다. 그래서 글꼴이 바뀌는 첫 메인 메뉴에서는 씬에
        /// 처음부터 있던 글자 칸이 이미 옛 글꼴의 머티리얼을 들고 있다. 그 머티리얼의 아틀라스는 위에서 비웠기 때문에 글자가 하나도 안 보인다 (뉴스 칸의
        /// 본문과 버튼). 다른 메뉴에 갔다가 돌아오면 씬이 새로 깨어나면서 새 머티리얼을 집어서 보였다. ON_FONT_PROPERTY_CHANGED를 듣는 곳은 유니티
        /// 에디터에만 있어서, 이미 깨어난 글자 칸에는 새 머티리얼을 직접 넣어 준다.
        /// </summary>
        private static void RefreshLabels(List<TMP_FontAsset> replacedFonts)
        {
            var count = 0;
            foreach (var label in FindObjectsOfType<TMP_Text>(true))
            {
                if (replacedFonts.Contains(label.font) && label.fontSharedMaterial != label.font.material)
                {
                    label.fontSharedMaterial = label.font.material;
                    count++;
                }
            }
            Logger.LogInfo($"Gave the new font's material to {count} labels that were already awake");
        }
    }
}
