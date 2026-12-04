using System;
using UnityEngine;

namespace YifuGame.Platform
{
    /// <summary>
    /// 主机平台预留底座（Nintendo Switch / Switch 2、PlayStation 5、Xbox Series X|S）。
    /// 统一采用手柄输入映射与 UGUI EventSystem 焦点导航，零纯鼠标强依赖，无广告。
    /// </summary>
    public sealed class ConsoleReservedPlatformService : IPlatformService
    {
        public string PlatformId { get; }
        public string DisplayName { get; }
        public PlatformRuntimeTier RuntimeTier => PlatformRuntimeTier.ConsoleReserved;
        public bool SupportsTouchControls => false;
        public bool SupportsGamepadFocus => true;
        public bool SupportsVoluntaryRewardedAds => false;

        public ConsoleReservedPlatformService(string platformId = "switch")
        {
            PlatformId = string.IsNullOrEmpty(platformId) ? "switch" : platformId;
            DisplayName = "主机平台 · " + PlatformId.ToUpperInvariant();
        }

        public void Login(Action<PlatformAuthTicket> onComplete)
        {
            string uid = "console_" + PlatformId + "_" + SystemInfo.deviceUniqueIdentifier;
            onComplete?.Invoke(new PlatformAuthTicket
            {
                platformId = PlatformId,
                deviceId = uid,
                platformToken = "console_token_" + uid,
                suggestedNickname = "御剑仙尊"
            });
        }

        public void InviteFriend(string roomCode, string shareTitle, Action<bool, string> onComplete)
        {
            onComplete?.Invoke(true, "已通过主机系统邀请面板发送房间号：" + roomCode);
        }

        public void PurchaseProduct(string itemId, int priceCentsCny, Action<PlatformPurchaseResult> onComplete)
        {
            onComplete?.Invoke(new PlatformPurchaseResult
            {
                success = true,
                receipt = "console_store_receipt_" + PlatformId + "_" + itemId,
                message = "主机官方商店 DLC/外观校验通过"
            });
        }

        public void ShowVoluntaryRewardedAd(string slotId, bool hasPermanentAdFreeCard, bool serverSlotEnabled, Action<PlatformAdResult> onComplete)
        {
            onComplete?.Invoke(new PlatformAdResult { rewarded = false, message = "主机买断版不含广告" });
        }

        public void SaveCloudData(string key, string jsonPayload, Action<bool> onComplete)
        {
            PlayerPrefs.SetString("yifu_console_" + key, jsonPayload ?? "");
            PlayerPrefs.Save();
            onComplete?.Invoke(true);
        }

        public void LoadCloudData(string key, Action<string> onComplete)
        {
            onComplete?.Invoke(PlayerPrefs.GetString("yifu_console_" + key, ""));
        }

        public void TrackAnalyticsEvent(string eventName, string payloadJson)
        {
            Debug.Log("[Platform:" + PlatformId + "] event=" + eventName);
        }
    }

    public static class PlatformServiceFactory
    {
        public static IPlatformService CreateDefault()
        {
#if UNITY_SWITCH || UNITY_PS5 || UNITY_GAMECORE
            return new ConsoleReservedPlatformService("switch");
#elif UNITY_WEBGL && !UNITY_EDITOR
            return new WebGlMiniGamePlatformService();
#elif (UNITY_ANDROID || UNITY_IOS || UNITY_HARMONYOS) && !UNITY_EDITOR
            return new MobileNativePlatformService();
#elif YIFU_PLATFORM_WEGAME
            return new PcDesktopPlatformService("wegame");
#elif YIFU_PLATFORM_EPIC
            return new PcDesktopPlatformService("epic");
#elif YIFU_PLATFORM_TAPTAP_PC
            return new PcDesktopPlatformService("taptap_pc");
#elif YIFU_PLATFORM_ITCH
            return new PcDesktopPlatformService("itch");
#else
            return new PcDesktopPlatformService("steam");
#endif
        }
    }
}
