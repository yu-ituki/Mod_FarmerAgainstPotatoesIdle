using UnityEngine;

namespace FAPI_QoLMod.Core
{
    public enum UiLanguageMode
    {
        Auto,
        Japanese,
        English
    }

    /// <summary>
    /// 軽量な日英ローカライズ切替ヘルパー。
    /// 他の Unity Mod にもそのまま再利用可能。
    /// </summary>
    public static class Loc
    {
        public static UiLanguageMode Mode { get; set; } = UiLanguageMode.Auto;

        public static bool IsJapanese
        {
            get
            {
                return Mode switch
                {
                    UiLanguageMode.Japanese => true,
                    UiLanguageMode.English => false,
                    _ => Application.systemLanguage == SystemLanguage.Japanese
                };
            }
        }

        public static string T(string ja, string en) => IsJapanese ? ja : en;
    }
}
