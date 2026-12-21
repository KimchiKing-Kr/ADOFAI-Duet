using UnityEngine;

namespace Duet
{
    public sealed partial class Plugin
    {
        // Follow the game's current language, including changes made while the mod is loaded.
        private static string T(string ko, string en, string zh)
        {
            switch (RDString.language)
            {
                case SystemLanguage.Korean: return ko;
                case SystemLanguage.Chinese:
                case SystemLanguage.ChineseSimplified:
                case SystemLanguage.ChineseTraditional: return zh;
                default: return en;
            }
        }

        private static string Me => T("나", "Me", "我");
        private static string Other => T("상대", "Partner", "搭档");
        private static string ReadyName => T("준비", "Ready", "准备");
        private static string NoFailName => T("실패 방지", "No-fail", "无失败");
    }
}
