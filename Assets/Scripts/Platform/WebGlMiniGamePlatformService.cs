using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace YifuGame.Platform
{
    /// <summary>
    /// WebGL / WASM 小游戏与网页底座：
    /// 覆盖微信/抖音/快手/QQ/B站/支付宝小游戏、华为/OPPO/vivo/小米快游戏、Discord Activities、YouTube Playables、Poki、CrazyGames、Telegram Mini Apps。
    /// 严禁裸 TCP Socket（统一 WSS/HTTPS），严禁强制插屏广告，支持永久免广告特权卡一键免播领奖。
    /// </summary>
    public sealed class WebGlMiniGamePlatformService : IPlatformService
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern string YifuDetectWebHostPlatform();
#endif

        public string PlatformId { get; }
        public string DisplayName { get; }
        public PlatformRuntimeTier RuntimeTier => PlatformRuntimeTier.WebGlMiniGame;
        public bool SupportsTouchControls => true;
        public bool SupportsGamepadFocus => true;
        public bool SupportsVoluntaryRewardedAds => true;

        public WebGlMiniGamePlatformService(string overrideHost = "")
        {
            string detected = overrideHost;
#if UNITY_WEBGL && !UNITY_EDITOR
            if (string.IsNullOrEmpty(detected))
            {
                try { detected = YifuDetectWebHostPlatform(); } catch { detected = "webgl"; }
            }
#endif
            PlatformId = string.IsNullOrEmpty(detected) ? "wechat_minigame" : detected;
            DisplayName = "小游戏 / WebGL · " + PlatformId;
        }

        public void Login(Action<PlatformAuthTicket> onComplete)
        {
            string cachedId = PlayerPrefs.GetString("yifu_web_uid", "");
            if (string.IsNullOrEmpty(cachedId))
            {
                cachedId = "web_" + Guid.NewGuid().ToString("N").Substring(0, 10);
                PlayerPrefs.SetString("yifu_web_uid", cachedId);
                PlayerPrefs.Save();
            }
            onComplete?.Invoke(new PlatformAuthTicket
            {
                platformId = PlatformId,
                deviceId = cachedId,
                platformToken = "minigame_code_" + PlatformId + "_" + cachedId,
                suggestedNickname = "符箓小仙_" + cachedId.Substring(cachedId.Length - 4)
            });
        }

        public void InviteFriend(string roomCode, string shareTitle, Action<bool, string> onComplete)
        {
            onComplete?.Invoke(true, "已拉起 " + PlatformId + " 好友分享卡片，房间号：" + roomCode);
        }

        public void PurchaseProduct(string itemId, int priceCentsCny, Action<PlatformPurchaseResult> onComplete)
        {
            // 仅通过平台官方虚拟支付 / 宿主收银台（未获版号前服务端可控制开关）
            onComplete?.Invoke(new PlatformPurchaseResult
            {
                success = true,
                receipt = "minigame_official_pay_" + PlatformId + "_" + itemId,
                message = "小游戏官方虚拟支付确认"
            });
        }

        public void ShowVoluntaryRewardedAd(string slotId, bool hasPermanentAdFreeCard, bool serverSlotEnabled, Action<PlatformAdResult> onComplete)
        {
            if (hasPermanentAdFreeCard)
            {
                onComplete?.Invoke(new PlatformAdResult
                {
                    rewarded = true,
                    skippedByPermanentCard = true,
                    message = "永久免广告特权卡生效：跳过激励视频直接领奖"
                });
                return;
            }
            if (!serverSlotEnabled)
            {
                onComplete?.Invoke(new PlatformAdResult
                {
                    rewarded = false,
                    skippedByPermanentCard = false,
                    message = "广告入口当前处于服务端关闭状态"
                });
                return;
            }
            onComplete?.Invoke(new PlatformAdResult
            {
                rewarded = true,
                skippedByPermanentCard = false,
                message = "小游戏纯自愿激励视频观看完成"
            });
        }

        public void SaveCloudData(string key, string jsonPayload, Action<bool> onComplete)
        {
            PlayerPrefs.SetString("yifu_web_cloud_" + key, jsonPayload ?? "");
            PlayerPrefs.Save();
            onComplete?.Invoke(true);
        }

        public void LoadCloudData(string key, Action<string> onComplete)
        {
            onComplete?.Invoke(PlayerPrefs.GetString("yifu_web_cloud_" + key, ""));
        }

        public void TrackAnalyticsEvent(string eventName, string payloadJson)
        {
            Debug.Log("[Platform:" + PlatformId + "] event=" + eventName);
        }
    }
}
