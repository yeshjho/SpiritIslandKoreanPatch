// 원래 프로젝트에서는 BepInEx.PluginInfoProps 패키지가 .csproj에 적힌 값으로 만들어 준다. 여기서는 그 패키지를 쓰지 않아서 손으로 적었다.
namespace YeshjhoKoreanWordWrapPlugin
{
    public static class MyPluginInfo
    {
        public const string PLUGIN_GUID = "YeshjhoKoreanWordWrapPlugin";

        public const string PLUGIN_NAME = "yeshjho - Korean Patcher - Word Wrap Plugin";

        public const string PLUGIN_VERSION = "1.0.0";
    }
}
