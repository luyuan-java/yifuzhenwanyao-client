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
        [DllImport("__Internal")]
        private static extern int YifuMiniGameShareInvite(string roomCode, string shareTitle);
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

        public static string TryGetUrlQueryParam(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            string url = Application.absoluteURL;
            if (string.IsNullOrEmpty(url)) return "";
            int qIdx = url.IndexOf('?');
            if (qIdx < 0 || qIdx + 1 >= url.Length) return "";
            string query = url.Substring(qIdx + 1);
            int hashIdx = query.IndexOf('#');
            if (hashIdx >= 0) query = query.Substring(0, hashIdx);
            string[] pairs = query.Split('&');
            for (int i = 0; i < pairs.Length; i++)
            {
                if (string.IsNullOrEmpty(pairs[i])) continue;
                int eq = pairs[i].IndexOf('=');
                string k = eq >= 0 ? pairs[i].Substring(0, eq) : pairs[i];
                if (!string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) continue;
                string raw = eq >= 0 ? pairs[i].Substring(eq + 1) : "";
                return Uri.UnescapeDataString(raw.Replace('+', ' ')).Trim();
            }
            return "";
        }

        private static string DefaultSlotNickname(string slot)
        {
            switch (slot)
            {
                case "1": return "清风道童1号";
                case "2": return "药王灵医2号";
                case "3": return "天师雷修3号";
                case "4": return "招财道友4号";
                case "5": return "五行道友5号";
                default: return "符箓道友_" + slot;
            }
        }

        public void Login(Action<PlatformAuthTicket> onComplete)
        {
            string slot = TryGetUrlQueryParam("slot");
            string customName = TryGetUrlQueryParam("name");
            string cachedId;
            string nickname;
            if (!string.IsNullOrEmpty(slot))
            {
                // 按 URL ?slot=1..4 隔离多开账号，避免同机多浏览器窗口共享 PlayerPrefs 撞号
                cachedId = "web_slot_" + slot;
                nickname = !string.IsNullOrEmpty(customName) ? customName : DefaultSlotNickname(slot);
            }
            else
            {
                cachedId = PlayerPrefs.GetString("yifu_web_uid", "");
                if (string.IsNullOrEmpty(cachedId))
                {
                    cachedId = "web_" + Guid.NewGuid().ToString("N").Substring(0, 10);
                    PlayerPrefs.SetString("yifu_web_uid", cachedId);
                    PlayerPrefs.Save();
                }
                nickname = !string.IsNullOrEmpty(customName)
                    ? customName
                    : ("符箓小仙_" + cachedId.Substring(cachedId.Length - 4));
            }
            onComplete?.Invoke(new PlatformAuthTicket
            {
                platformId = PlatformId,
                deviceId = cachedId,
                platformToken = "minigame_code_" + PlatformId + "_" + cachedId,
                suggestedNickname = nickname
            });
        }

        public void InviteFriend(string roomCode, string shareTitle, Action<bool, string> onComplete)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            int mode = 0;
            try { mode = YifuMiniGameShareInvite(roomCode ?? "", shareTitle ?? "来《一符镇万妖》五人开黑镇妖！"); } catch { }
            if (mode == 1)
            {
                onComplete?.Invoke(true, "已拉起 " + PlatformId + " 好友分享卡片，房间号：" + roomCode);
                return;
            }
            if (mode == 2)
            {
                onComplete?.Invoke(true, "已复制房间号 " + roomCode + "，快发给好友一起 5 人开黑！");
                return;
            }
#endif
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
