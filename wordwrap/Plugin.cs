using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;

namespace YeshjhoKoreanWordWrapPlugin;

[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
public class Plugin : BaseUnityPlugin
{
    internal new static ManualLogSource Logger;

    private void Awake()
    {
        Logger = base.Logger;
        Logger.LogInfo($"Plugin {MyPluginInfo.PLUGIN_GUID} is loaded!");

        Harmony harmony = new("me.yeshjho.wordwrap");
        harmony.PatchAll();
    }
}

[HarmonyPatch(typeof(TMP_Settings))]
[HarmonyPatch("useModernHangulLineBreakingRules")]
[HarmonyPatch(MethodType.Getter)]
public class TmpSettingsPatch
{
    [HarmonyPostfix]
    public static void Postfix(ref bool __result)
    {
        __result = true;
    }
}
