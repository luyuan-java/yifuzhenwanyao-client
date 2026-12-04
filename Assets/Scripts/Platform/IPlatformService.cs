using System;

namespace YifuGame.Platform
{
    public enum PlatformRuntimeTier
    {
        PcDesktop = 0,
        MobileNative = 1,
        WebGlMiniGame = 2,
        ConsoleReserved = 3
    }

    [Serializable]
    public sealed class PlatformAuthTicket
    {
        public string platformId;
        public string deviceId;
        public string platformToken;
        public string suggestedNickname;
    }

    [Serializable]
    public sealed class PlatformPurchaseResult
    {
        public bool success;
        public string receipt;
        public string message;
    }

    [Serializable]
    public sealed class PlatformAdResult
    {
        public bool rewarded;
        public bool skippedByPermanentCard;
        public string message;
    }

    /// <summary>
    /// 统一跨平台适配边界（3 大运行时底座 + 主机预留）。
    /// 核心玩法、联机同步与 UI 表现严格依赖本接口，做到零平台 SDK 耦合。
    /// </summary>
    public interface IPlatformService
    {
        string PlatformId { get; }
        string DisplayName { get; }
        PlatformRuntimeTier RuntimeTier { get; }
        bool SupportsTouchControls { get; }
        bool SupportsGamepadFocus { get; }
        bool SupportsVoluntaryRewardedAds { get; }

        void Login(Action<PlatformAuthTicket> onComplete);
        void InviteFriend(string roomCode, string shareTitle, Action<bool, string> onComplete);
        void PurchaseProduct(string itemId, int priceCentsCny, Action<PlatformPurchaseResult> onComplete);
        void ShowVoluntaryRewardedAd(string slotId, bool hasPermanentAdFreeCard, bool serverSlotEnabled, Action<PlatformAdResult> onComplete);
        void SaveCloudData(string key, string jsonPayload, Action<bool> onComplete);
        void LoadCloudData(string key, Action<string> onComplete);
        void TrackAnalyticsEvent(string eventName, string payloadJson);
    }
}
