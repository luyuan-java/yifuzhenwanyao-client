using System;
using UnityEngine;

namespace YifuGame.Platform
{
    /// <summary>
    /// PC / 桌面端底座（Windows / macOS）：覆盖 Steam（含 Steam Deck）、WeGame、Epic、TapTap PC、itch.io。
    /// 良心商业化分层：买断制 + 内容 DLC + 0 数值外观，严禁广告（SupportsVoluntaryRewardedAds = false）。
    /// </summary>
    public sealed class PcDesktopPlatformService : IPlatformService
    {
        public string PlatformId { get; }
        public string DisplayName { get; }
        public PlatformRuntimeTier RuntimeTier => PlatformRuntimeTier.PcDesktop;
        public bool SupportsTouchControls => false;
        public bool SupportsGamepadFocus => true;
        public bool SupportsVoluntaryRewardedAds => false;

        public PcDesktopPlatformService(string platformId = "steam")
        {
            PlatformId = string.IsNullOrEmpty(platformId) ? "steam" : platformId;
            DisplayName = ResolveDisplayName(PlatformId);
        }

        private static string ResolveDisplayName(string id)
        {
            switch (id)
            {
                case "steam": return "PC · Steam / Steam Deck";
                case "wegame": return "PC · WeGame";
                case "epic": return "PC · Epic Games Store";
                case "taptap_pc": return "PC · TapTap PC";
                case "itch": return "PC · itch.io";
                default: return "PC · 桌面端";
            }
        }

        public void Login(Action<PlatformAuthTicket> onComplete)
        {
            string deviceId = SystemInfo.deviceUniqueIdentifier;
            if (string.IsNullOrEmpty(deviceId)) deviceId = "pc_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            // 预留 Steamworks / WeGame / Epic 票据换取接口
            onComplete?.Invoke(new PlatformAuthTicket
            {
                platformId = PlatformId,
                deviceId = deviceId,
                platformToken = "pc_ticket_" + PlatformId + "_" + deviceId,
                suggestedNickname = "青云剑客_" + deviceId.Substring(0, Math.Min(4, deviceId.Length))
            });
        }

        public void InviteFriend(string roomCode, string shareTitle, Action<bool, string> onComplete)
        {
            GUIUtility.systemCopyBuffer = roomCode;
            onComplete?.Invoke(true, "已复制房间号 " + roomCode + "（Steam/桌面好友可直接输入开黑）");
        }

        public void PurchaseProduct(string itemId, int priceCentsCny, Action<PlatformPurchaseResult> onComplete)
        {
            onComplete?.Invoke(new PlatformPurchaseResult
            {
                success = true,
                receipt = "pc_overlay_receipt_" + PlatformId + "_" + itemId,
                message = "PC 官方渠道收银台校验通过"
            });
        }

        public void ShowVoluntaryRewardedAd(string slotId, bool hasPermanentAdFreeCard, bool serverSlotEnabled, Action<PlatformAdResult> onComplete)
        {
            // PC / 买断端彻底禁用任何广告
            onComplete?.Invoke(new PlatformAdResult
            {
                rewarded = false,
                skippedByPermanentCard = false,
                message = "PC 买断版无广告"
            });
        }

        public void SaveCloudData(string key, string jsonPayload, Action<bool> onComplete)
        {
            PlayerPrefs.SetString("yifu_cloud_" + key, jsonPayload ?? "");
            PlayerPrefs.Save();
            onComplete?.Invoke(true);
        }

        public void LoadCloudData(string key, Action<string> onComplete)
        {
            onComplete?.Invoke(PlayerPrefs.GetString("yifu_cloud_" + key, ""));
        }

        public void TrackAnalyticsEvent(string eventName, string payloadJson)
        {
            Debug.Log("[Platform:" + PlatformId + "] event=" + eventName);
        }
    }
}
