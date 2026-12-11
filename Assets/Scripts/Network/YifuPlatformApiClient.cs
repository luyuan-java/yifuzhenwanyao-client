using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using YifuGame.Protocol;

namespace YifuGame.Network
{
    /// <summary>
    /// 基于 UnityWebRequest 的全平台 HTTPS/CORS 平台服接口客户端（兼容 PC / 移动 / WebGL / 小游戏 / 主机）。
    /// </summary>
    public sealed class YifuPlatformApiClient
    {
        public string BaseUrl { get; set; }
        public string PlatformId { get; set; }
        public string SessionToken { get; set; }

        public YifuPlatformApiClient(string baseUrl, string platformId)
        {
            BaseUrl = (baseUrl ?? "http://127.0.0.1:18081").TrimEnd('/');
            PlatformId = string.IsNullOrEmpty(platformId) ? "standalone_pc" : platformId;
        }

        public IEnumerator Login(LoginRequestDto req, Action<LoginResponseDto, string> onDone)
        {
            return PostJson("/api/v1/auth/login", req, onDone);
        }

        public IEnumerator GetProfile(string playerId, Action<ProfileResponseDto, string> onDone)
        {
            return GetJson("/api/v1/profile?playerId=" + UnityWebRequest.EscapeURL(playerId ?? ""), onDone);
        }

        public IEnumerator GetShopCatalog(string playerId, Action<ShopCatalogResponseDto, string> onDone)
        {
            string path = "/api/v1/shop/catalog?playerId=" + UnityWebRequest.EscapeURL(playerId ?? "") +
                          "&platformId=" + UnityWebRequest.EscapeURL(PlatformId);
            return GetJson(path, onDone);
        }

        public IEnumerator Purchase(PurchaseRequestDto req, Action<PurchaseResponseDto, string> onDone)
        {
            return PostJson("/api/v1/shop/purchase", req, onDone);
        }

        public IEnumerator EquipItem(EquipRequestDto req, Action<ProfileResponseDto, string> onDone)
        {
            return PostJson("/api/v1/shop/equip", req, onDone);
        }

        public IEnumerator GiftCosmetic(GiftRequestDto req, Action<GiftResponseDto, string> onDone)
        {
            return PostJson("/api/v1/shop/gift", req, onDone);
        }

        public IEnumerator StartCosmeticTrial(StartTrialRequestDto req, Action<StartTrialResponseDto, string> onDone)
        {
            return PostJson("/api/v1/shop/trial", req, onDone);
        }

        public IEnumerator GetTravelPass(string playerId, Action<TravelPassStatusResponseDto, string> onDone, string passId = "")
        {
            string path = "/api/v1/pass/status?playerId=" + UnityWebRequest.EscapeURL(playerId ?? "");
            if (!string.IsNullOrEmpty(passId))
            {
                path += "&passId=" + UnityWebRequest.EscapeURL(passId);
            }
            return GetJson(path, onDone);
        }

        public IEnumerator SelectTravelPass(SelectPassRequestDto req, Action<TravelPassStatusResponseDto, string> onDone)
        {
            return PostJson("/api/v1/pass/select", req, onDone);
        }

        public IEnumerator ClaimTravelPass(ClaimPassRequestDto req, Action<string, string> onDone)
        {
            return PostRaw("/api/v1/pass/claim", JsonUtility.ToJson(req), onDone);
        }

        public IEnumerator ClaimVoluntaryRewardedAd(ClaimRewardedAdRequestDto req, Action<ClaimRewardedAdResponseDto, string> onDone)
        {
            return PostJson("/api/v1/ads/rewarded/claim", req, onDone);
        }

        public IEnumerator SaveLoadoutPreset(SavePresetRequestDto req, Action<PresetResponseDto, string> onDone)
        {
            return PostJson("/api/v1/presets/save", req, onDone);
        }

        public IEnumerator DeleteLoadoutPreset(DeletePresetRequestDto req, Action<PresetResponseDto, string> onDone)
        {
            return PostJson("/api/v1/presets/delete", req, onDone);
        }

        public IEnumerator PinMatchHighlight(PinHighlightRequestDto req, Action<HighlightResponseDto, string> onDone)
        {
            return PostJson("/api/v1/highlights/pin", req, onDone);
        }

        public IEnumerator UnpinMatchHighlight(UnpinHighlightRequestDto req, Action<HighlightResponseDto, string> onDone)
        {
            return PostJson("/api/v1/highlights/unpin", req, onDone);
        }

        public IEnumerator CreateRoom(CreateRoomRequestDto req, Action<RoomResponseDto, string> onDone)
        {
            return PostJson("/api/v1/rooms/create", req, onDone);
        }

        public IEnumerator JoinRoom(JoinRoomRequestDto req, Action<RoomResponseDto, string> onDone)
        {
            return PostJson("/api/v1/rooms/join", req, onDone);
        }

        public IEnumerator ListRooms(Action<RoomListResponseDto, string> onDone)
        {
            return GetJson("/api/v1/rooms/list", onDone);
        }

        public IEnumerator GetRoom(string roomId, Action<RoomResponseDto, string> onDone)
        {
            return GetJson("/api/v1/rooms/" + UnityWebRequest.EscapeURL(roomId ?? ""), onDone);
        }

        public IEnumerator StartRoom(StartRoomRequestDto req, Action<StartRoomResponseDto, string> onDone)
        {
            return PostJson("/api/v1/rooms/start", req, onDone);
        }

        public IEnumerator GetReconnectTicket(ReconnectTicketRequestDto req, Action<ReconnectTicketResponseDto, string> onDone)
        {
            return PostJson("/api/v1/rooms/reconnect-ticket", req, onDone);
        }

        public IEnumerator CastRoomCelebration(RoomCelebrateRequestDto req, Action<RoomCelebrateResponseDto, string> onDone)
        {
            return PostJson("/api/v1/rooms/celebrate", req, onDone);
        }

        public IEnumerator ClaimRoomCelebration(ClaimCelebrationRequestDto req, Action<ClaimCelebrationResponseDto, string> onDone)
        {
            return PostJson("/api/v1/rooms/celebrate/claim", req, onDone);
        }

        public IEnumerator VerifyPayment(VerifyPaymentRequestDto req, Action<VerifyPaymentResponseDto, string> onDone)
        {
            return PostJson("/api/v1/payments/verify", req, onDone);
        }

        public IEnumerator ListOrders(string playerId, Action<OrderListResponseDto, string> onDone)
        {
            return GetJson("/api/v1/orders?playerId=" + UnityWebRequest.EscapeURL(playerId ?? ""), onDone);
        }

        public IEnumerator TrackAnalyticsEvent(AnalyticsEventRequestDto req, Action<string, string> onDone)
        {
            return PostRaw("/api/v1/analytics/event", JsonUtility.ToJson(req), onDone);
        }

        public IEnumerator GetAnalyticsSummary(Action<AnalyticsSummaryResponseDto, string> onDone)
        {
            return GetJson("/api/v1/analytics/summary", onDone);
        }

        public IEnumerator GetCurrentRotation(Action<RotationInfoResponseDto, string> onDone)
        {
            return GetJson("/api/v1/rotation/current", onDone);
        }

        public IEnumerator EnhanceForge(ForgeEnhanceRequestDto req, Action<ForgeEnhanceResponseDto, string> onDone)
        {
            return PostJson("/api/v1/forge/enhance", req, onDone);
        }

        public IEnumerator EnqueueMatchmaking(MatchmakingEnqueueRequestDto req, Action<MatchmakingStatusResponseDto, string> onDone)
        {
            return PostJson("/api/v1/matchmaking/enqueue", req, onDone);
        }

        public IEnumerator CancelMatchmaking(MatchmakingCancelRequestDto req, Action<MatchmakingStatusResponseDto, string> onDone)
        {
            return PostJson("/api/v1/matchmaking/cancel", req, onDone);
        }

        public IEnumerator GetMatchmakingStatus(string playerId, Action<MatchmakingStatusResponseDto, string> onDone)
        {
            return GetJson("/api/v1/matchmaking/status?playerId=" + UnityWebRequest.EscapeURL(playerId ?? ""), onDone);
        }

        private IEnumerator GetJson<TResp>(string path, Action<TResp, string> onDone) where TResp : class
        {
            using (var req = UnityWebRequest.Get(BaseUrl + path))
            {
                ApplyHeaders(req);
                req.timeout = 8;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    onDone?.Invoke(null, req.error + " " + req.downloadHandler?.text);
                    yield break;
                }
                try
                {
                    var parsed = JsonUtility.FromJson<TResp>(req.downloadHandler.text);
                    onDone?.Invoke(parsed, null);
                }
                catch (Exception ex)
                {
                    onDone?.Invoke(null, ex.Message);
                }
            }
        }

        private IEnumerator PostJson<TReq, TResp>(string path, TReq body, Action<TResp, string> onDone) where TResp : class
        {
            string json = JsonUtility.ToJson(body);
            yield return PostRaw(path, json, (text, err) =>
            {
                if (!string.IsNullOrEmpty(err))
                {
                    onDone?.Invoke(null, err);
                    return;
                }
                try
                {
                    var parsed = JsonUtility.FromJson<TResp>(text);
                    onDone?.Invoke(parsed, null);
                }
                catch (Exception ex)
                {
                    onDone?.Invoke(null, ex.Message);
                }
            });
        }

        private IEnumerator PostRaw(string path, string json, Action<string, string> onDone)
        {
            byte[] raw = Encoding.UTF8.GetBytes(json ?? "{}");
            using (var req = new UnityWebRequest(BaseUrl + path, UnityWebRequest.kHttpVerbPOST))
            {
                req.uploadHandler = new UploadHandlerRaw(raw);
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                ApplyHeaders(req);
                req.timeout = 8;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    onDone?.Invoke(null, req.error + " " + req.downloadHandler?.text);
                    yield break;
                }
                onDone?.Invoke(req.downloadHandler.text, null);
            }
        }

        private void ApplyHeaders(UnityWebRequest req)
        {
            req.SetRequestHeader("X-Platform-Id", PlatformId);
            req.SetRequestHeader("X-Client-Version", Application.version);
            if (!string.IsNullOrEmpty(SessionToken))
            {
                req.SetRequestHeader("Authorization", "Bearer " + SessionToken);
            }
        }
    }
}
