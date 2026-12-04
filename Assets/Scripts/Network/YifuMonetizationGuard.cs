using System;
using YifuGame.Protocol;

namespace YifuGame.Network
{
    /// <summary>
    /// 客户端侧“良心商业化 + 反上班 + 零拒审”四重硬红线校验器（纯 C#，同时纳入 Unity 与 dotnet 单测门禁）。
    /// </summary>
    public static class YifuMonetizationGuard
    {
        private static readonly string[] ForbiddenReviewWords =
        {
            "捐赠", "打赏", "收款码", "爱发电", "点广告支持", "支持作者", "Patreon", "Ko-fi", "微信转账", "支付宝转账"
        };

        public static bool ValidateCatalogItem(CatalogItemDto item, out string violation)
        {
            if (item == null)
            {
                violation = "item is null";
                return false;
            }
            if (item.combatBonus != 0 || item.attackBonus != 0 || item.hpBonus != 0 || item.speedBonus != 0)
            {
                violation = "Zero-P2W violation: non-zero combat stat on " + item.itemId;
                return false;
            }
            if (item.isGacha)
            {
                violation = "No-Gacha violation: probability gacha forbidden on " + item.itemId;
                return false;
            }
            string copy = (item.title ?? "") + " " + (item.description ?? "");
            for (int i = 0; i < ForbiddenReviewWords.Length; i++)
            {
                if (copy.IndexOf(ForbiddenReviewWords[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    violation = "Store compliance violation: forbidden word '" + ForbiddenReviewWords[i] + "' on " + item.itemId;
                    return false;
                }
            }
            violation = null;
            return true;
        }

        public static bool ValidateAntiWorkPolicy(AntiWorkPolicyDto policy, out string violation)
        {
            if (policy == null)
            {
                violation = "antiWorkPolicy is null";
                return false;
            }
            if (policy.staminaCap != 0 || policy.dailyMandatoryQuests != 0 ||
                policy.loginStreakPenalty || policy.fixedHourForcedEvents ||
                policy.combatPowerLeaderboard || !policy.zeroPayToWinEnforced)
            {
                violation = "Anti-work red line violated";
                return false;
            }
            violation = null;
            return true;
        }

        /// <summary>
        /// 广告零拒审显隐硬门禁：
        /// - PC/主机端永远隐藏广告按钮；
        /// - 严禁强制插屏（interstitialAdsAllowed 恒为 false）；
        /// - 若玩家已买断永久免广告特权卡，则展示“免广告直接领奖”；
        /// - 否则仅当服务端开关开启且宿主平台支持自愿激励视频时才展示入口（避免 Apple 2.1 空按钮拒审）。
        /// </summary>
        public static bool ShouldShowVoluntaryRewardEntry(
            PlatformMonetizationPolicyDto policy,
            bool hostSupportsVoluntaryAds,
            bool playerHasPermanentAdFree)
        {
            if (policy == null) return false;
            if (policy.interstitialAdsAllowed) return false;
            if (policy.tier == "pc_console") return false;
            if (playerHasPermanentAdFree && policy.permanentAdFreeCardAvailable) return true;
            return hostSupportsVoluntaryAds && policy.rewardedAdsVoluntaryOnly && policy.rewardedAdSlotEnabled;
        }
    }
}
