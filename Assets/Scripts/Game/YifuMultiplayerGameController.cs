using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using YifuArt;
using YifuGame.Network;
using YifuGame.Platform;
using YifuGame.Protocol;

namespace YifuGame.Game
{
    /// <summary>
    /// 《一符镇万妖》跨平台多人联机完整主控脚本：
    /// 贯通 3 大运行时底座 + IPlatformService、平台服登录/建房/房码入房/公开房列表/开黑主题共享、
    /// 良心 0 数值商城（直购/装备/好友赠礼）、永不过期游历通行证（解锁/领奖）、永久免广告特权卡，
    /// 以及独立 Go 多人实时战斗服 WSS 20Hz 同步渲染（11身份44帧、奇遇祭坛、倒地复活圈、节日主题共享装饰、断线重连）。
    /// </summary>
    public sealed class YifuMultiplayerGameController : MonoBehaviour
    {
        [Header("服务端配置（支持运行时覆盖，默认本地联调地址）")]
        public string platformHttpBaseUrl = "http://127.0.0.1:18081";
        public string fallbackBattleWsBaseUrl = "ws://127.0.0.1:18082";

        private IPlatformService platform;
        private YifuPlatformApiClient api;
        private YifuWebSocketClient wsClient;
        private UnifiedInputController dragInput;

        private Camera mainCam;
        private Canvas canvas;
        private CanvasScaler scaler;
        private RectTransform safeRoot;
        private RectTransform pageRoot;
        private CanvasGroup pageRootCanvasGroup;
        private RectTransform modalHost;
        private GameObject fullBleedBackdrop;
        private GameObject modalBackdrop;
        private GameObject battleWorld;
        private Mesh groundQuadMesh;
        private Material groundMat;
        private Transform repeatedGround;
        private Transform poolRoot;
        private Font uiFont;
        private YifuAudioManager audioManager;

        // 玩家与平台状态
        private LoginResponseDto loginState;
        private ShopCatalogResponseDto shopState;
        private TravelPassStatusResponseDto passState;
        private RotationInfoResponseDto rotationState;
        private RoomViewDto activeRoom;
        private RoomViewDto[] publicRooms = new RoomViewDto[0];
        private string selectedHeroId = "hero_daotong";
        private readonly List<string> selectedAffixes = new List<string> { "affix_festive_bounty" };
        private static readonly string[] FormationIds = { "formation_tianfu", "formation_dizai", "formation_fengyang", "formation_yunchui", "formation_huyi" };
        private static readonly string[] FormationNames = { "天覆阵(伤+12%)", "地载阵(血+20%)", "风扬阵(速+12%)", "云垂阵(回血互救)", "虎翼阵(冷却-10%)" };
        private int selectedFormationIdx;
        private bool matchmakingQueued;
        private string matchmakingMode = "coop";
        private string matchmakingStatusText = "";
        private float nextMatchPollTime;
        private bool matchPollInFlight;
        private string statusBanner = "连接平台服中…";
        private float statusToastUntil;
        private GameObject lobbyToastObj;
        private string selectedLobbyTab = "coop";
        private string joinRoomCodeInput = "";
        private string giftTargetPlayerId = "";
        private string shopCategoryFilter = "all";
        private int shopPageIndex;

        // 实时多人战斗渲染状态
        private BattleSnapshotDto latestSnapshot;
        private UpgradeOfferViewDto pendingUpgrade;
        private SettlementSummaryDto latestSettlement;
        private string reconnectToken;
        private string currentBattleWsUrl;
        private long inputSeq;
        private float nextInputSendTime;
        private float nextRoomPollTime;
        private bool roomPollInFlight;
        private bool joiningBattleInFlight;
        private bool onLobbyPage;
        private bool inBattle;
        private string activeModalKind = "";
        private readonly Dictionary<string, ArtActor> playerActors = new Dictionary<string, ArtActor>();
        private readonly Dictionary<string, ArtActor> playerPets = new Dictionary<string, ArtActor>();
        private readonly Dictionary<string, string> playerPetIds = new Dictionary<string, string>();
        private readonly Dictionary<string, Vector2> playerPetTargetPos = new Dictionary<string, Vector2>();
        private readonly Dictionary<string, bool> playerPetFacingLeft = new Dictionary<string, bool>();
        private readonly Dictionary<string, SpriteRenderer> reviveRings = new Dictionary<string, SpriteRenderer>();
        private readonly Dictionary<long, ArtActor> monsterActors = new Dictionary<long, ArtActor>();
        private readonly Dictionary<long, string> monsterActorIds = new Dictionary<long, string>();
        private readonly Dictionary<long, int> monsterPrevHp = new Dictionary<long, int>();
        private readonly Dictionary<long, Vector2> monsterLastPos = new Dictionary<long, Vector2>();
        private readonly HashSet<long> trackedBossIds = new HashSet<long>();
        private readonly HashSet<string> trackedEvolvedWeaponIds = new HashSet<string>();
        private readonly Dictionary<long, Transform> monsterHpBars = new Dictionary<long, Transform>();
        private readonly Dictionary<long, SpriteRenderer> projectileViews = new Dictionary<long, SpriteRenderer>();
        private readonly Dictionary<long, SpriteRenderer> pickupViews = new Dictionary<long, SpriteRenderer>();
        private readonly Dictionary<string, SpriteRenderer> shrineViews = new Dictionary<string, SpriteRenderer>();
        private readonly Dictionary<long, SpriteRenderer> zoneViews = new Dictionary<long, SpriteRenderer>();
        private readonly Stack<SpriteRenderer> spritePool = new Stack<SpriteRenderer>();
        private readonly Dictionary<string, Stack<ArtActor>> monsterActorPools = new Dictionary<string, Stack<ArtActor>>();
        private readonly Stack<Transform> hpBarPool = new Stack<Transform>();
        private readonly HashSet<long> reusableSeenLong = new HashSet<long>();
        private readonly HashSet<string> reusableSeenString = new HashSet<string>();
        private readonly List<long> reusableStaleLong = new List<long>();
        private readonly List<string> reusableStaleString = new List<string>();
        private readonly List<PlayerAbilityViewDto> reusableWeapons = new List<PlayerAbilityViewDto>();
        private readonly List<PlayerAbilityViewDto> reusablePassives = new List<PlayerAbilityViewDto>();
        private struct FxBurst
        {
            public SpriteRenderer sr;
            public Vector2 vel;
            public float elapsed;
            public float duration;
            public float startScale;
            public Color color;
        }
        private readonly List<FxBurst> activeFxBursts = new List<FxBurst>();
        private struct DamagePopup
        {
            public Text text;
            public RectTransform rt;
            public Vector3 worldPos;
            public Vector2 drift;
            public float elapsed;
            public float duration;
            public float peakScale;
            public Color baseColor;
        }
        private readonly List<DamagePopup> activeDamagePopups = new List<DamagePopup>();
        private readonly Stack<Text> damagePopupPool = new Stack<Text>();
        private RectTransform damagePopupRoot;
        private Image hurtVignetteImage;
        private float hurtVignetteAlpha;
        private int hitStopId;
        private bool reduceShake;
        private Text hudAudioBtnText;
        private Text hudShakeBtnText;
        private int lastTrackedMyCoins = -1;
        private int lastTrackedTotalKills = -1;
        private int lastTrackedTeamLevel = -1;
        private readonly List<Image> relicIcons = new List<Image>();
        private readonly List<Text> relicSlotLabels = new List<Text>();
        private SpriteRenderer furnaceView;
        private SpriteRenderer myFormationHalo;
        private bool autoIdleBattle;
        private Text autoIdleBtnText;
        private float autoUpgradeAtTime;
        private string lastRelicSignature = "";
        private float bannerOverrideUntil;
        private bool doufaLandmarksBuilt;
        private int myTeam;
        // 相机平滑跟踪与独立 trauma^2 震动偏移（camera-systems / game-feel 规范：绝不把震动写回跟踪基座）
        private Vector3 cameraFollowPos = new Vector3(0f, 0f, -10f);
        private Vector3 cameraTargetPos = new Vector3(0f, 0f, -10f);
        private bool cameraTargetReady;
        private float cameraTrauma;
        private float cameraShakeClock;
        private int lastTrackedMyHp = -1;

        // 战斗 HUD（左上角色血条经验 + 顶部波次信息 + 左下摇杆 + 右下道法技能栏）
        private Text battleWaveText;
        private Text battleHeroNameText;
        private Text battleHpText;
        private Text battleXpText;
        private Image battleHpFill;
        private Image battleXpFill;
        private Image battleHeroPortrait;
        private Text battleThemeBannerText;
        private Text battleSquadStatusText;
        private RectTransform joystickThumb;
        private GameObject springLanternDecorRoot;
        private RectTransform modalLayer;

        private sealed class SkillSlotUi
        {
            public GameObject root;
            public Image icon;
            public Image cdMask;
            public Text levelText;
            public Text nameText;
        }
        private SkillSlotUi ultimateSlot;
        private readonly List<SkillSlotUi> weaponSlots = new List<SkillSlotUi>();
        private readonly List<SkillSlotUi> passiveSlots = new List<SkillSlotUi>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            string sceneName = SceneManager.GetActiveScene().name;
            if (sceneName != "MainGame") return;
            if (UnityEngine.Object.FindAnyObjectByType<YifuMultiplayerGameController>() == null)
            {
                new GameObject("YifuMultiplayerGameController").AddComponent<YifuMultiplayerGameController>();
            }
        }

        private static bool IsValidHeroId(string id)
        {
            return id == "hero_daotong" || id == "hero_lingyi" || id == "hero_leixiu" || id == "hero_huofu" || id == "hero_jianxia";
        }

        private void SendFunnelEvent(string eventName, string itemId = "", int value = 1)
        {
            if (api == null || string.IsNullOrEmpty(eventName)) return;
            string pid = loginState != null && loginState.profile != null ? loginState.profile.playerId : "";
            StartCoroutine(api.TrackAnalyticsEvent(new AnalyticsEventRequestDto
            {
                playerId = pid,
                platformId = platform != null ? platform.PlatformId : "",
                eventName = eventName,
                itemId = itemId ?? "",
                value = value
            }, null));
        }

        private void Awake()
        {
            UnifiedInputController.EnsureEventSystem();
            string urlApi = WebGlMiniGamePlatformService.TryGetUrlQueryParam("api");
            if (!string.IsNullOrEmpty(urlApi)) platformHttpBaseUrl = urlApi.TrimEnd('/');
            string urlWs = WebGlMiniGamePlatformService.TryGetUrlQueryParam("ws");
            if (!string.IsNullOrEmpty(urlWs)) fallbackBattleWsBaseUrl = urlWs.TrimEnd('/');
            string urlHero = WebGlMiniGamePlatformService.TryGetUrlQueryParam("hero");
            if (IsValidHeroId(urlHero))
            {
                selectedHeroId = urlHero;
            }
            reduceShake = PlayerPrefs.GetInt("yifu_reduce_shake", 0) == 1;

            platform = PlatformServiceFactory.CreateDefault();
            api = new YifuPlatformApiClient(platformHttpBaseUrl, platform.PlatformId);

            wsClient = GetComponent<YifuWebSocketClient>();
            if (wsClient == null) wsClient = gameObject.AddComponent<YifuWebSocketClient>();
            wsClient.OnConnected += () => SetBanner("已连入独立多人实时战斗服（WSS/WS）");
            wsClient.OnMessageText += HandleBattleMessage;
            wsClient.OnError += err => SetBanner("战斗连接提示：" + err);
            wsClient.OnDisconnected += () =>
            {
                if (inBattle && latestSettlement == null && battleThemeBannerText != null)
                    battleThemeBannerText.text = "连接已断开：点击右上角【断线重连】即可无缝回到当前波次";
            };

            SetupCameraAndCanvas();
            ShowLobbyPage();
            StartLoginFlow();
        }

        private void SetupCameraAndCanvas()
        {
            mainCam = Camera.main;
            if (mainCam == null)
            {
                mainCam = new GameObject("Main Camera").AddComponent<Camera>();
                mainCam.tag = "MainCamera";
            }
            mainCam.orthographic = true;
            mainCam.orthographicSize = Screen.height > Screen.width ? 7.2f : 5.6f;
            mainCam.clearFlags = CameraClearFlags.SolidColor;
            mainCam.backgroundColor = new Color(0.93f, 0.89f, 0.78f);
            mainCam.transform.position = new Vector3(0, 0, -10);
            if (mainCam.GetComponent<AudioListener>() == null) mainCam.gameObject.AddComponent<AudioListener>();
            audioManager = GetComponent<YifuAudioManager>();
            if (audioManager == null) audioManager = gameObject.AddComponent<YifuAudioManager>();

            uiFont = Resources.Load<Font>("DaoFonts/NotoSansCJKsc-Regular");
            if (uiFont == null) uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            canvas = new GameObject("YifuMainCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = Screen.height > Screen.width ? new Vector2(1080, 1920) : new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            var safeGo = new GameObject("SafeAreaRoot", typeof(RectTransform), typeof(SafeAreaFitter));
            safeRoot = safeGo.GetComponent<RectTransform>();
            safeRoot.SetParent(canvas.transform, false);
            safeRoot.anchorMin = Vector2.zero;
            safeRoot.anchorMax = Vector2.one;
            safeRoot.offsetMin = Vector2.zero;
            safeRoot.offsetMax = Vector2.zero;
        }

        private void StartLoginFlow()
        {
            platform.Login(ticket =>
            {
                StartCoroutine(api.Login(new LoginRequestDto
                {
                    platformId = ticket.platformId,
                    deviceId = ticket.deviceId,
                    platformToken = ticket.platformToken,
                    nickname = ticket.suggestedNickname
                }, (resp, err) =>
                {
                    if (resp == null || !resp.ok)
                    {
                        SetBanner("平台服离线预览模式（请启动 platform-server :18081）：" + err);
                        ShowLobbyPage();
                        return;
                    }
                    if (!YifuMonetizationGuard.ValidateAntiWorkPolicy(resp.antiWorkPolicy, out string violation))
                    {
                        SetBanner("合规门禁阻断：" + violation);
                        return;
                    }
                    loginState = resp;
                    api.SessionToken = resp.sessionToken;
                    string urlHero = WebGlMiniGamePlatformService.TryGetUrlQueryParam("hero");
                    if (IsValidHeroId(urlHero))
                        selectedHeroId = urlHero;
                    else
                        selectedHeroId = IsValidHeroId(resp.profile.selectedHeroId) ? resp.profile.selectedHeroId : "hero_daotong";
                    statusBanner = "";
                    statusToastUntil = 0f;
                    FetchCurrentRotation();
                    ShowLobbyPage();
                }));
            });
        }

        private void FetchCurrentRotation()
        {
            if (api == null) return;
            StartCoroutine(api.GetCurrentRotation((rot, _) =>
            {
                if (rot != null && rot.ok)
                {
                    rotationState = rot;
                    if (onLobbyPage) ShowLobbyPage();
                }
            }));
        }

        private void RefreshProfileAndShowLobby()
        {
            if (loginState == null)
            {
                StartLoginFlow();
                return;
            }
            StartCoroutine(api.GetProfile(loginState.profile.playerId, (resp, _) =>
            {
                if (resp != null && resp.ok && resp.profile != null)
                {
                    loginState.profile = resp.profile;
                }
                ShowLobbyPage();
            }));
        }

        private void Update()
        {
            if (inBattle)
            {
                Vector2 move = dragInput != null ? dragInput.ReadMoveVector() : Vector2.zero;
                if (autoIdleBattle && move.sqrMagnitude < 0.01f && latestSnapshot != null && !IsPvpMode(latestSnapshot.mode))
                {
                    move = ComputeAutoIdleMove(latestSnapshot);
                }
                if (autoIdleBattle && pendingUpgrade != null && modalLayer != null && activeModalKind == "upgrade" && autoUpgradeAtTime > 0f && Time.unscaledTime >= autoUpgradeAtTime)
                {
                    autoUpgradeAtTime = 0f;
                    string pickId = pendingUpgrade.choices[0].upgradeId;
                    pendingUpgrade = null;
                    wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "choose_upgrade", seq = ++inputSeq, upgradeId = pickId }));
                    ClearModal();
                }
                if (joystickThumb != null)
                {
                    joystickThumb.anchoredPosition = move * 36f;
                }
                if (wsClient != null && wsClient.IsConnected)
                {
                    if (Time.unscaledTime >= nextInputSendTime)
                    {
                        nextInputSendTime = Time.unscaledTime + 0.05f;
                        inputSeq++;
                        wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto
                        {
                            type = "input",
                            seq = inputSeq,
                            moveX = move.x,
                            moveY = move.y
                        }));
                    }
                    if (modalLayer == null && (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.J)))
                    {
                        TriggerUltimateSkill();
                    }
                }
            }
            else if (matchmakingQueued && loginState != null && !matchPollInFlight && !joiningBattleInFlight && Time.unscaledTime >= nextMatchPollTime)
            {
                nextMatchPollTime = Time.unscaledTime + 1.0f;
                matchPollInFlight = true;
                StartCoroutine(api.GetMatchmakingStatus(loginState.profile.playerId, (st, _) =>
                {
                    matchPollInFlight = false;
                    if (!matchmakingQueued || inBattle || st == null || !st.ok) return;
                    if (st.status == "matched" && !string.IsNullOrEmpty(st.battleWsUrl))
                    {
                        matchmakingQueued = false;
                        matchmakingStatusText = "";
                        EnterBattleScene(st.battleWsUrl);
                    }
                    else if (st.status == "queued")
                    {
                        matchmakingStatusText = "匹配中 " + st.waitedSec + "s (" + st.queuedPlayers + "/" + st.targetPlayers + ") · 取消";
                        if (onLobbyPage) ShowLobbyPage();
                    }
                    else
                    {
                        matchmakingQueued = false;
                        matchmakingStatusText = "";
                        if (onLobbyPage) ShowLobbyPage();
                    }
                }));
            }

            else if (activeRoom != null && loginState != null && !roomPollInFlight && !joiningBattleInFlight && Time.unscaledTime >= nextRoomPollTime)
            {
                nextRoomPollTime = Time.unscaledTime + 1.2f;
                roomPollInFlight = true;
                string pollRoomId = activeRoom.roomId;
                StartCoroutine(api.GetRoom(pollRoomId, (resp, _) =>
                {
                    roomPollInFlight = false;
                    if (inBattle || activeRoom == null || activeRoom.roomId != pollRoomId) return;
                    if (resp == null || !resp.ok || resp.room == null) return;
                    int prevCount = activeRoom.members != null ? activeRoom.members.Length : 0;
                    int nextCount = resp.room.members != null ? resp.room.members.Length : 0;
                    int prevCel = activeRoom.celebrations != null ? activeRoom.celebrations.Length : 0;
                    int nextCel = resp.room.celebrations != null ? resp.room.celebrations.Length : 0;
                    bool changed = prevCount != nextCount || prevCel != nextCel || activeRoom.status != resp.room.status || activeRoom.sharedRoomThemeId != resp.room.sharedRoomThemeId;
                    activeRoom = resp.room;
                    if (activeRoom.status == "in_battle")
                    {
                        JoinActiveRoomBattle();
                        return;
                    }
                    if (changed && onLobbyPage) ShowLobbyPage();
                }));
            }

            if (onLobbyPage && lobbyToastObj != null && lobbyToastObj.activeSelf && !matchmakingQueued && Time.unscaledTime > statusToastUntil &&
                (string.IsNullOrEmpty(statusBanner) || (!statusBanner.Contains("离线") && !statusBanner.Contains("失败") && !statusBanner.Contains("阻断"))))
            {
                lobbyToastObj.SetActive(false);
            }

            if (Input.GetKeyDown(KeyCode.Escape) && !inBattle)
            {
                if (modalLayer != null) ClearModal();
                else ShowLobbyPage();
            }
        }

        private void LateUpdate()
        {
            if (!inBattle || mainCam == null) return;
            float dt = Time.deltaTime;
            float realDt = Time.unscaledDeltaTime;
            StepActiveFxBursts(dt);
            StepCompanionPets(realDt);
            StepDamagePopups(realDt);
            StepHurtVignette(realDt);
            if (cameraTargetReady)
            {
                // 瞬移/开局距离过大直接切镜防甩尾，常规移动用帧率无关指数平滑 1 - exp(-rate * dt)
                if ((cameraTargetPos - cameraFollowPos).sqrMagnitude > 144f)
                {
                    cameraFollowPos = cameraTargetPos;
                }
                else
                {
                    float t = 1f - Mathf.Exp(-14f * realDt);
                    cameraFollowPos = Vector3.Lerp(cameraFollowPos, cameraTargetPos, t);
                }
            }
            Vector3 shakeOffset = Vector3.zero;
            if (cameraTrauma > 0f)
            {
                cameraTrauma = Mathf.Max(0f, cameraTrauma - 1.8f * realDt);
                float shake = cameraTrauma * cameraTrauma * (reduceShake ? 0.20f : 1.0f);
                cameraShakeClock += realDt * 34f;
                shakeOffset = new Vector3(
                    0.35f * shake * Mathf.Sin(cameraShakeClock * 1.7f),
                    0.26f * shake * Mathf.Sin(cameraShakeClock * 2.3f),
                    0f);
            }
            mainCam.transform.position = cameraFollowPos + shakeOffset;
        }

        private void AddCameraTrauma(float amount)
        {
            cameraTrauma = Mathf.Clamp01(cameraTrauma + amount);
        }

        private void TriggerHitStop(float durationSec)
        {
            if (reduceShake || durationSec <= 0f) return;
            int id = ++hitStopId;
            StartCoroutine(RunHitStopRoutine(id, Mathf.Clamp(durationSec, 0.025f, 0.065f)));
        }

        private IEnumerator RunHitStopRoutine(int id, float durationSec)
        {
            Time.timeScale = 0.08f;
            yield return new WaitForSecondsRealtime(durationSec);
            if (id == hitStopId)
            {
                Time.timeScale = 1f;
            }
        }

        private void CancelHitStop()
        {
            hitStopId++;
            Time.timeScale = 1f;
        }

        private void TriggerHurtVignette()
        {
            hurtVignetteAlpha = reduceShake ? 0.14f : 0.26f;
        }

        private void StepHurtVignette(float realDt)
        {
            if (hurtVignetteImage == null) return;
            if (hurtVignetteAlpha > 0.001f)
            {
                hurtVignetteAlpha = Mathf.Max(0f, hurtVignetteAlpha - realDt * 0.72f);
                hurtVignetteImage.color = new Color(0.86f, 0.12f, 0.10f, hurtVignetteAlpha);
            }
            else if (hurtVignetteImage.color.a > 0f)
            {
                hurtVignetteImage.color = new Color(0.86f, 0.12f, 0.10f, 0f);
            }
        }

        private static string ResolveValidPetId(string petId)
        {
            if (petId == "pet_gold_toad_cub" || petId == "pet_nian_lion_cub" || petId == "pet_jade_rabbit" || petId == "pet_fox_free")
                return petId;
            return "pet_fox_free";
        }

        private static string PetDisplayName(string petId)
        {
            switch (ResolveValidPetId(petId))
            {
                case "pet_gold_toad_cub": return "招财金蟾崽";
                case "pet_nian_lion_cub": return "醒狮年兽崽";
                case "pet_jade_rabbit": return "丹炉小玉兔";
                default: return "青云小灵狐";
            }
        }

        private void StepCompanionPets(float realDt)
        {
            if (playerPets.Count == 0) return;
            float smooth = 1f - Mathf.Exp(-8.5f * realDt);
            foreach (var kv in playerPets)
            {
                var pet = kv.Value;
                if (pet == null) continue;
                if (!playerPetTargetPos.TryGetValue(kv.Key, out var target)) continue;
                Vector3 cur = pet.transform.position;
                Vector3 dst = new Vector3(target.x, target.y, 0f);
                float sqrDist = (dst - cur).sqrMagnitude;
                if (sqrDist > 64f)
                {
                    pet.transform.position = dst;
                }
                else
                {
                    pet.transform.position = Vector3.Lerp(cur, dst, smooth);
                }
                pet.walking = sqrDist > 0.015f;
                var sr = pet.GetComponent<SpriteRenderer>();
                if (sr != null && playerPetFacingLeft.TryGetValue(kv.Key, out bool faceLeft))
                {
                    if (Mathf.Abs(dst.x - cur.x) > 0.18f)
                        sr.flipX = dst.x < cur.x;
                    else
                        sr.flipX = faceLeft;
                }
            }
        }

        private void SpawnDamagePopup(Vector3 worldPos, int damage, bool highlight)
        {
            if (damage <= 0 || damagePopupRoot == null || mainCam == null) return;
            if (activeDamagePopups.Count >= 28)
            {
                var oldest = activeDamagePopups[0];
                ReleaseDamagePopupText(oldest.text);
                activeDamagePopups.RemoveAt(0);
            }
            Text txt = null;
            while (damagePopupPool.Count > 0 && txt == null) txt = damagePopupPool.Pop();
            if (txt == null)
            {
                var go = new GameObject("DmgPopup", typeof(RectTransform), typeof(Text), typeof(Outline));
                go.transform.SetParent(damagePopupRoot, false);
                txt = go.GetComponent<Text>();
                txt.font = uiFont;
                txt.alignment = TextAnchor.MiddleCenter;
                txt.raycastTarget = false;
                txt.horizontalOverflow = HorizontalWrapMode.Overflow;
                txt.verticalOverflow = VerticalWrapMode.Overflow;
                var outline = go.GetComponent<Outline>();
                outline.effectColor = new Color(0.14f, 0.08f, 0.04f, 0.92f);
                outline.effectDistance = new Vector2(1.4f, -1.4f);
            }
            else if (txt.transform.parent != damagePopupRoot)
            {
                txt.transform.SetParent(damagePopupRoot, false);
            }
            bool goldenDmg = IsCosmeticActiveForSelf("damage_font_spring_gold", "damage_style");
            txt.gameObject.SetActive(true);
            txt.fontSize = (highlight ? 26 : 20) + (goldenDmg ? 2 : 0);
            txt.fontStyle = (highlight || goldenDmg) ? FontStyle.Bold : FontStyle.Normal;
            txt.text = highlight ? ("-" + damage + "!") : ("-" + damage);
            Color baseColor = goldenDmg
                ? (highlight ? new Color(1f, 0.48f, 0.14f, 1f) : new Color(1f, 0.86f, 0.34f, 1f))
                : (highlight ? new Color(1f, 0.34f, 0.20f, 1f) : new Color(1f, 0.95f, 0.72f, 1f));
            txt.color = baseColor;
            var rt = txt.rectTransform;
            rt.sizeDelta = new Vector2(140f, 40f);
            activeDamagePopups.Add(new DamagePopup
            {
                text = txt,
                rt = rt,
                worldPos = worldPos,
                drift = new Vector2(UnityEngine.Random.Range(-0.42f, 0.42f), highlight ? 1.25f : 0.92f),
                elapsed = 0f,
                duration = highlight ? 0.72f : 0.56f,
                peakScale = (highlight ? 1.38f : 1.15f) * (goldenDmg ? 1.12f : 1f),
                baseColor = baseColor
            });
        }

        private void StepDamagePopups(float realDt)
        {
            if (activeDamagePopups.Count == 0 || damagePopupRoot == null || mainCam == null) return;
            for (int i = activeDamagePopups.Count - 1; i >= 0; i--)
            {
                var pop = activeDamagePopups[i];
                pop.elapsed += realDt;
                if (pop.text == null || pop.elapsed >= pop.duration)
                {
                    ReleaseDamagePopupText(pop.text);
                    activeDamagePopups.RemoveAt(i);
                    continue;
                }
                float t = pop.elapsed / pop.duration;
                float easeOut = 1f - (1f - t) * (1f - t);
                Vector3 wp = pop.worldPos + new Vector3(pop.drift.x * t, pop.drift.y * easeOut, 0f);
                Vector3 sp = mainCam.WorldToScreenPoint(wp);
                if (sp.z > 0f && RectTransformUtility.ScreenPointToLocalPointInRectangle(damagePopupRoot, sp, null, out var localPt))
                {
                    pop.rt.anchoredPosition = localPt;
                }
                float scale = t < 0.22f
                    ? Mathf.Lerp(0.65f, pop.peakScale, t / 0.22f)
                    : Mathf.Lerp(pop.peakScale, 0.92f, (t - 0.22f) / 0.78f);
                pop.rt.localScale = Vector3.one * scale;
                Color c = pop.baseColor;
                c.a = t < 0.65f ? 1f : Mathf.Clamp01(1f - (t - 0.65f) / 0.35f);
                pop.text.color = c;
                activeDamagePopups[i] = pop;
            }
        }

        private void ReleaseDamagePopupText(Text txt)
        {
            if (txt == null) return;
            txt.gameObject.SetActive(false);
            damagePopupPool.Push(txt);
        }

        private void ResetPage(bool keepBattleWorld)
        {
            onLobbyPage = false;
            ClearModal();
            if (fullBleedBackdrop != null) Destroy(fullBleedBackdrop);
            fullBleedBackdrop = null;
            if (pageRoot != null) Destroy(pageRoot.gameObject);
            if (modalHost != null) Destroy(modalHost.gameObject);
            if (!keepBattleWorld) ClearBattleWorld();
            pageRoot = MakeRect("PageRoot", safeRoot, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            pageRoot.anchorMin = Vector2.zero;
            pageRoot.anchorMax = Vector2.one;
            pageRoot.offsetMin = Vector2.zero;
            pageRoot.offsetMax = Vector2.zero;
            pageRootCanvasGroup = pageRoot.gameObject.AddComponent<CanvasGroup>();
            modalHost = MakeRect("ModalHost", safeRoot, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            modalHost.anchorMin = Vector2.zero;
            modalHost.anchorMax = Vector2.one;
            modalHost.offsetMin = Vector2.zero;
            modalHost.offsetMax = Vector2.zero;
            modalLayer = null;
            activeModalKind = "";
            springLanternDecorRoot = null;
            lobbyToastObj = null;
            joystickThumb = null;
            ultimateSlot = null;
            weaponSlots.Clear();
            passiveSlots.Clear();
            relicIcons.Clear();
            relicSlotLabels.Clear();
            autoIdleBtnText = null;
            hudAudioBtnText = null;
            hudShakeBtnText = null;
            damagePopupRoot = null;
            hurtVignetteImage = null;
            hurtVignetteAlpha = 0f;
            activeDamagePopups.Clear();
            damagePopupPool.Clear();
            CancelHitStop();
        }

        private void ClearBattleWorld()
        {
            CancelHitStop();
            inBattle = false;
            autoIdleBattle = false;
            autoUpgradeAtTime = 0f;
            furnaceView = null;
            myFormationHalo = null;
            latestSnapshot = null;
            pendingUpgrade = null;
            latestSettlement = null;
            playerActors.Clear();
            playerPets.Clear();
            playerPetIds.Clear();
            playerPetTargetPos.Clear();
            playerPetFacingLeft.Clear();
            reviveRings.Clear();
            monsterActors.Clear();
            monsterActorIds.Clear();
            monsterPrevHp.Clear();
            monsterLastPos.Clear();
            trackedBossIds.Clear();
            trackedEvolvedWeaponIds.Clear();
            monsterHpBars.Clear();
            projectileViews.Clear();
            pickupViews.Clear();
            shrineViews.Clear();
            zoneViews.Clear();
            zoneSpriteIds.Clear();
            spritePool.Clear();
            monsterActorPools.Clear();
            hpBarPool.Clear();
            activeFxBursts.Clear();
            activeDamagePopups.Clear();
            damagePopupPool.Clear();
            lastTrackedTotalKills = -1;
            lastTrackedTeamLevel = -1;
            lastTrackedMyCoins = -1;
            lastRelicSignature = "";
            bannerOverrideUntil = 0f;
            doufaLandmarksBuilt = false;
            myTeam = 0;
            if (battleWorld != null) Destroy(battleWorld);
            battleWorld = null;
            poolRoot = null;
            repeatedGround = null;
            if (mainCam != null)
            {
                cameraFollowPos = new Vector3(0, 0, -10);
                cameraTargetPos = cameraFollowPos;
                cameraTargetReady = false;
                cameraTrauma = 0f;
                lastTrackedMyHp = -1;
                mainCam.transform.position = cameraFollowPos;
            }
        }

        private static void GetHeroBrief(string heroId, out string weaponLine, out string ultLine)
        {
            switch (heroId)
            {
                case "hero_lingyi":
                    weaponLine = "主修：青囊灵葫（疗愈伤妖）";
                    ultLine = "大招：回春甘露阵";
                    break;
                case "hero_leixiu":
                    weaponLine = "主修：掌心雷（天雷落阵）";
                    ultLine = "大招：九霄天雷诀";
                    break;
                case "hero_huofu":
                    weaponLine = "主修：三昧火符（灼烧火场）";
                    ultLine = "大招：赤焰招财阵";
                    break;
                case "hero_jianxia":
                    weaponLine = "主修：八卦旋镖（环绕多段）";
                    ultLine = "大招：玉衡万刃阵";
                    break;
                default:
                    weaponLine = "主修：飞剑诀（追踪锁敌）";
                    ultLine = "大招：万剑镇妖符";
                    break;
            }
        }

        private string GetAffixSummary()
        {
            if (selectedAffixes.Count == 0) return "未选词缀";
            string first = selectedAffixes[0] == "affix_festive_bounty" ? "招财灯会"
                : (selectedAffixes[0] == "affix_swift_wind" ? "乘风御剑" : "万妖来朝");
            return selectedAffixes.Count == 1 ? (first + " (1)") : (first + " 等" + selectedAffixes.Count + "项");
        }

        private string GetShortFormationName()
        {
            string full = FormationNames[selectedFormationIdx % FormationNames.Length];
            int idx = full.IndexOf('(');
            return idx > 0 ? full.Substring(0, idx) : full;
        }

        private void ShowLobbyPage()
        {
            ResetPage(false);
            onLobbyPage = true;
            bool portrait = Screen.height > Screen.width;
            Color colInk = new Color(0.16f, 0.13f, 0.09f);
            Color colMuted = new Color(0.42f, 0.36f, 0.28f);
            Color colOnJade = new Color(0.99f, 0.96f, 0.86f);
            Color colGoldLight = new Color(0.96f, 0.85f, 0.55f);
            Color colGoldDark = new Color(0.54f, 0.35f, 0.07f);
            Color colJade = new Color(0.12f, 0.42f, 0.32f);

            // 1. 全屏日光道家庭院背景（保留 >55% 呼吸留白）
            var bgImg = MakeImage(portrait ? "original-base__bg_courtyard_portrait" : "original-base__bg_courtyard_landscape",
                canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, scaler.referenceResolution, false);
            bgImg.preserveAspect = false;
            bgImg.rectTransform.anchorMin = Vector2.zero;
            bgImg.rectTransform.anchorMax = Vector2.one;
            bgImg.rectTransform.sizeDelta = Vector2.zero;
            bgImg.rectTransform.SetSiblingIndex(0);
            fullBleedBackdrop = bgImg.gameObject;

            var prof = loginState != null ? loginState.profile : null;
            string nick = prof != null && !string.IsNullOrEmpty(prof.nickname) ? prof.nickname : "道友预览";
            int coinsVal = prof != null ? prof.festiveCoins : 0;
            int essenceVal = prof != null ? prof.forgeEssence : 0;
            int bestWaveVal = prof != null ? prof.bestWave : 0;
            int passTierVal = prof != null ? ComputeTravelPassTier(prof.travelPassXp) : 0;
            string petId = ResolveValidPetId(prof != null ? prof.equippedPetId : "pet_fox_free");
            string petName = PetDisplayName(petId);
            string cardTag = "";
            if (prof != null)
            {
                long nowU = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (prof.lightCardExpiresAtUnix > nowU)
                {
                    int daysLeft = Mathf.Max(1, (int)((prof.lightCardExpiresAtUnix - nowU + 86399) / 86400));
                    cardTag = " · 轻享卡" + daysLeft + "天";
                }
            }

            // 2. 极简贴边顶栏：左身份胶囊 + 中央精巧 Logo/五行周常胶囊 + 右双货币胶囊/音效圆章
            var playerPill = MakeImage("preserved-ui__stat_field", pageRoot, new Vector2(0f, 1f),
                portrait ? new Vector2(220, -68) : new Vector2(252, -56),
                portrait ? new Vector2(390, 68) : new Vector2(430, 68), true);
            var avatarRing = MakeImage("preserved-ui__portrait_ring", playerPill.transform, new Vector2(0f, 0.5f), new Vector2(38, 0), new Vector2(52, 52), false);
            MakeImage("preserved-ui__badge_taiji", avatarRing.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(36, 36), false);
            var nameLbl = MakeLabel(nick + (portrait ? "" : (string.IsNullOrEmpty(cardTag) ? " · 无体力" : cardTag)),
                playerPill.transform, new Vector2(0f, 0.5f), new Vector2(portrait ? 220 : 242, 13), new Vector2(portrait ? 296 : 336, 28), 18);
            nameLbl.alignment = TextAnchor.MiddleLeft;
            nameLbl.fontStyle = FontStyle.Bold;
            nameLbl.color = colInk;
            nameLbl.resizeTextForBestFit = true;
            nameLbl.resizeTextMinSize = 13;
            nameLbl.resizeTextMaxSize = 18;
            var metaLbl = MakeLabel("最高波次 " + bestWaveVal + "  ·  永不过期战令 Lv." + passTierVal + (portrait ? cardTag : ""),
                playerPill.transform, new Vector2(0f, 0.5f), new Vector2(portrait ? 220 : 242, -13), new Vector2(portrait ? 296 : 336, 22), 13);
            metaLbl.alignment = TextAnchor.MiddleLeft;
            metaLbl.color = colMuted;
            metaLbl.resizeTextForBestFit = true;
            metaLbl.resizeTextMinSize = 11;
            metaLbl.resizeTextMaxSize = 13;

            // 左上身份胶囊下方轻便利入口（0 数值：快捷开房预设 & 精彩战绩收藏阁）
            int presetCount = prof != null && prof.loadoutPresets != null ? prof.loadoutPresets.Length : 0;
            int presetCap = prof != null && prof.presetSlotCap > 0 ? prof.presetSlotCap : 2;
            int hlCount = prof != null && prof.pinnedHighlights != null ? prof.pinnedHighlights.Length : 0;
            int hlCap = prof != null && prof.highlightSlotCap > 0 ? prof.highlightSlotCap : 5;
            MakeButton("快捷预设 " + presetCount + "/" + presetCap, pageRoot, new Vector2(0f, 1f),
                portrait ? new Vector2(112, -132) : new Vector2(142, -116),
                portrait ? new Vector2(174, 40) : new Vector2(204, 40), ShowPresetsModal, true);
            MakeButton("战绩收藏 " + hlCount + "/" + hlCap, pageRoot, new Vector2(0f, 1f),
                portrait ? new Vector2(112, -180) : new Vector2(360, -116),
                portrait ? new Vector2(174, 40) : new Vector2(204, 40), ShowHighlightsModal, true);

            // 中上精巧品牌 Logo + 本周五行细胶囊
            MakeImage("branding__yifu-zhen-wanyao-logo-primary", pageRoot, new Vector2(0.5f, 1f),
                portrait ? new Vector2(0, -182) : new Vector2(0, -84),
                portrait ? new Vector2(316, 148) : new Vector2(336, 156), false);
            string weeklyTitle = rotationState != null && !string.IsNullOrEmpty(rotationState.weeklyAffixTitle)
                ? ("本周五行 · " + rotationState.weeklyAffixTitle + "  ▸")
                : "本周五行 · 零加肝轮换  ▸";
            var weekPill = MakeImage("preserved-ui__section_plate", pageRoot, new Vector2(0.5f, 1f),
                portrait ? new Vector2(0, -278) : new Vector2(0, -178), new Vector2(454, 44), true);
            weekPill.raycastTarget = true;
            var weekBtn = weekPill.gameObject.AddComponent<Button>();
            weekBtn.targetGraphic = weekPill;
            weekBtn.onClick.AddListener(() => { audioManager?.PlayUiClick(); selectedLobbyTab = "rotation"; ShowLobbyPage(); });
            var weekLbl = MakeLabel(weeklyTitle, weekPill.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(326, 30), 15);
            weekLbl.color = colGoldLight;
            weekLbl.fontStyle = FontStyle.Bold;
            weekLbl.resizeTextForBestFit = true;
            weekLbl.resizeTextMinSize = 12;
            weekLbl.resizeTextMaxSize = 15;

            // 右上：双货币胶囊 + 圆形音效设置章
            float curY = portrait ? -68f : -56f;
            float curW = portrait ? 176f : 216f;
            var coinPill = MakeImage("preserved-ui__stat_field", pageRoot, new Vector2(1f, 1f),
                new Vector2(portrait ? -396 : -436, curY), new Vector2(curW, 54), true);
            MakeImage("preserved-ui__reward_coin_tile", coinPill.transform, new Vector2(0f, 0.5f), new Vector2(28, 0), new Vector2(32, 32), false);
            var coinLbl = MakeLabel((portrait ? "灵币 " : "招财灵币 ") + coinsVal, coinPill.transform, new Vector2(0.5f, 0.5f), new Vector2(18, 0), new Vector2(curW - 56f, 34), 16);
            coinLbl.fontStyle = FontStyle.Bold;
            coinLbl.color = colInk;
            coinLbl.resizeTextForBestFit = true;
            coinLbl.resizeTextMinSize = 12;
            coinLbl.resizeTextMaxSize = 16;

            var essPill = MakeImage("preserved-ui__stat_field", pageRoot, new Vector2(1f, 1f),
                new Vector2(portrait ? -208 : -208, curY), new Vector2(curW, 54), true);
            essPill.raycastTarget = true;
            var essBtn = essPill.gameObject.AddComponent<Button>();
            essBtn.targetGraphic = essPill;
            essBtn.onClick.AddListener(() => { audioManager?.PlayUiClick(); ShowForgeModal(); });
            MakeImage("preserved-ui__badge_lotus", essPill.transform, new Vector2(0f, 0.5f), new Vector2(28, 0), new Vector2(32, 32), false);
            var essLbl = MakeLabel((portrait ? "灵粹 " : "炼器灵粹 ") + essenceVal, essPill.transform, new Vector2(0.5f, 0.5f), new Vector2(18, 0), new Vector2(curW - 56f, 34), 16);
            essLbl.fontStyle = FontStyle.Bold;
            essLbl.color = colInk;
            essLbl.resizeTextForBestFit = true;
            essLbl.resizeTextMinSize = 12;
            essLbl.resizeTextMaxSize = 16;

            var audioRing = MakeImage("preserved-ui__portrait_ring", pageRoot, new Vector2(1f, 1f), new Vector2(-58, curY), new Vector2(58, 58), false);
            audioRing.raycastTarget = true;
            var audioBtn = audioRing.gameObject.AddComponent<Button>();
            audioBtn.targetGraphic = audioRing;
            audioBtn.onClick.AddListener(() => { audioManager?.PlayUiClick(); ShowAudioSettingsModal(); });
            MakeImage("preserved-ui__badge_compass", audioRing.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(38, 38), false);

            // 瞬态轻提示 Toast（仅在显式操作反馈/排队/异常时出现，居中于左侧庭院舞台，绝不触碰右侧指令卡）
            bool showToast = !string.IsNullOrEmpty(statusBanner) &&
                (Time.unscaledTime <= statusToastUntil || matchmakingQueued || statusBanner.Contains("离线") || statusBanner.Contains("失败") || statusBanner.Contains("阻断"));
            if (showToast)
            {
                var toastBg = MakeRect("LobbyToast", pageRoot, portrait ? new Vector2(0.5f, 1f) : new Vector2(0f, 1f),
                    portrait ? new Vector2(0, -326) : new Vector2(540, -228), new Vector2(portrait ? 840 : 620, 36));
                var tImg = toastBg.gameObject.AddComponent<Image>();
                tImg.color = new Color(0.08f, 0.25f, 0.19f, 0.88f);
                tImg.raycastTarget = false;
                var tLbl = MakeLabel(statusBanner, toastBg, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(portrait ? 804 : 584, 30), 14);
                tLbl.color = colOnJade;
                tLbl.resizeTextForBestFit = true;
                tLbl.resizeTextMinSize = 11;
                tLbl.resizeTextMaxSize = 14;
                lobbyToastObj = toastBg.gameObject;
            }

            // 3. 开放庭院舞台：当前出战主角大立绘 + 道伴灵宠 + 左侧精简道号铭牌 + 紧凑 5 英雄头像坞
            var activeHeroRow = ArtCatalog.Actor(selectedHeroId);
            GetHeroBrief(selectedHeroId, out string weaponLine, out string ultLine);

            if (activeRoom != null && !string.IsNullOrEmpty(activeRoom.sharedByPlayerId))
            {
                string sharer = !string.IsNullOrEmpty(activeRoom.sharedByNickname) ? activeRoom.sharedByNickname : activeRoom.sharedByPlayerId;
                string themeName = activeRoom.sharedRoomThemeId == "theme_immortal_tea_pavilion" ? "聚宝仙茶庭院" : "招财灯会";
                string dlcTag = !string.IsNullOrEmpty(activeRoom.sharedDlcId)
                    ? (" · " + (!string.IsNullOrEmpty(activeRoom.sharedDlcByNickname) ? activeRoom.sharedDlcByNickname : "房主") + "共享DLC")
                    : "";
                var ribbon = MakeImage("preserved-ui__section_plate", pageRoot, portrait ? new Vector2(0.5f, 1f) : new Vector2(0f, 1f),
                    portrait ? new Vector2(0, -374) : new Vector2(468, -238), new Vector2(portrait ? 820 : 680, 50), true);
                ribbon.color = new Color(1f, 0.88f, 0.82f, 1f);
                var ribLbl = MakeLabel("由 " + sharer + " 请全队赏景【" + themeName + "】" + dlcTag, ribbon.transform, new Vector2(0f, 0.5f),
                    new Vector2(portrait ? 344 : 280, 0), new Vector2(portrait ? 540 : 440, 34), 15);
                ribLbl.color = colOnJade;
                ribLbl.fontStyle = FontStyle.Bold;
                ribLbl.resizeTextForBestFit = true;
                ribLbl.resizeTextMinSize = 12;
                ribLbl.resizeTextMaxSize = 15;
                MakeButton("同款主题", ribbon.transform, new Vector2(1f, 0.5f), new Vector2(-94, 0), new Vector2(138, 36), () =>
                {
                    SendFunnelEvent("room_shared_theme_preview", activeRoom.sharedRoomThemeId);
                    OpenShopWithCategory("social");
                }, true);
            }

            // 英雄大立绘 + 道伴灵宠自然立于太极庭院
            Vector2 heroStagePos = portrait ? new Vector2(0, 290) : new Vector2(616, activeRoom != null ? 10 : -8);
            Vector2 heroStageAnchor = portrait ? new Vector2(0.5f, 0.5f) : new Vector2(0f, 0.5f);
            float heroArtPx = portrait ? 410f : 430f;
            MakeImage(activeHeroRow.staticArt, pageRoot, heroStageAnchor, heroStagePos, new Vector2(heroArtPx, heroArtPx), false);

            // 装备的道伴灵宠立于主角身旁（点击可前往外观商城更换）
            var petArt = MakeImage(ArtCatalog.Actor(petId).staticArt, pageRoot, heroStageAnchor,
                heroStagePos + (portrait ? new Vector2(198, -108) : new Vector2(210, -112)),
                new Vector2(portrait ? 138 : 150, portrait ? 138 : 150), false);
            petArt.raycastTarget = true;
            var petBtn = petArt.gameObject.AddComponent<Button>();
            petBtn.targetGraphic = petArt;
            petBtn.onClick.AddListener(() => { audioManager?.PlayUiClick(); OpenShopWithCategory("social"); });

            if (!portrait)
            {
                // 横屏左侧道号铭牌（简洁透亮，不压人物）
                var plate = MakeImage("preserved-ui__card_paper", pageRoot, new Vector2(0f, 0.5f), new Vector2(196, 16), new Vector2(276, 188), true);
                var badgeBg = MakeRect("RoleBadge", plate.transform, new Vector2(0.5f, 1f), new Vector2(0, -32), new Vector2(214, 26));
                badgeBg.gameObject.AddComponent<Image>().color = new Color(0.79f, 0.23f, 0.17f, 0.96f);
                var badgeTxt = MakeLabel("出战道友 · 0付费属性差", badgeBg, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(204, 22), 12);
                badgeTxt.color = colOnJade;
                badgeTxt.fontStyle = FontStyle.Bold;

                var hTitle = MakeLabel(activeHeroRow.name, plate.transform, new Vector2(0.5f, 0.5f), new Vector2(0, 22), new Vector2(236, 40), 28);
                hTitle.fontStyle = FontStyle.Bold;
                hTitle.color = colInk;
                var hDesc = MakeLabel(weaponLine + "\n" + ultLine + "\n道伴：" + petName, plate.transform, new Vector2(0.5f, 0f), new Vector2(0, 48), new Vector2(236, 66), 13);
                hDesc.color = colMuted;
                hDesc.resizeTextForBestFit = true;
                hDesc.resizeTextMinSize = 11;
                hDesc.resizeTextMaxSize = 13;
            }
            else
            {
                // 竖屏角色紧凑名牌胶囊
                var pTag = MakeImage("preserved-ui__stat_field", pageRoot, new Vector2(0.5f, 0.5f), new Vector2(0, 62), new Vector2(540, 46), true);
                var pTagLbl = MakeLabel(activeHeroRow.name + "  ·  " + weaponLine.Replace("主修：", "") + "  ·  道伴：" + petName,
                    pTag.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(506, 32), 15);
                pTagLbl.color = colInk;
                pTagLbl.fontStyle = FontStyle.Bold;
                pTagLbl.resizeTextForBestFit = true;
                pTagLbl.resizeTextMinSize = 12;
                pTagLbl.resizeTextMaxSize = 15;
            }

            // 横屏开黑组队态：5 人开黑席位条浮现于英雄坞正上方（不遮庭院、替代底部丑陋长条）
            if (!portrait && activeRoom != null)
            {
                var sqBar = MakeImage("preserved-ui__card_paper", pageRoot, new Vector2(0f, 0f), new Vector2(540, 222), new Vector2(860, 78), true);
                int maxSlots = Mathf.Clamp(activeRoom.maxPlayers, 2, 5);
                float slotW = 156f;
                float slotStep = 164f;
                for (int s = 0; s < maxSlots; s++)
                {
                    bool hasMember = activeRoom.members != null && s < activeRoom.members.Length && activeRoom.members[s] != null;
                    float sx = (s - (maxSlots - 1) * 0.5f) * slotStep;
                    var slotCard = MakeImage(hasMember ? "preserved-ui__stat_field" : "preserved-ui__card_normal",
                        sqBar.transform, new Vector2(0.5f, 0.5f), new Vector2(sx, 0), new Vector2(slotW, 56), true);
                    if (hasMember)
                    {
                        var mem = activeRoom.members[s];
                        string memHero = IsValidHeroId(mem.heroId) ? mem.heroId : "hero_daotong";
                        MakeImage(ArtCatalog.Actor(memHero).staticArt, slotCard.transform, new Vector2(0f, 0.5f), new Vector2(24, 0), new Vector2(36, 36), false);
                        bool memHost = !string.IsNullOrEmpty(activeRoom.hostPlayerId) && mem.playerId == activeRoom.hostPlayerId;
                        var mName = MakeLabel(mem.nickname, slotCard.transform, new Vector2(0f, 0.5f), new Vector2(96, 10), new Vector2(104, 22), 13);
                        mName.alignment = TextAnchor.MiddleLeft;
                        mName.fontStyle = FontStyle.Bold;
                        mName.color = colInk;
                        mName.resizeTextForBestFit = true;
                        mName.resizeTextMinSize = 10;
                        mName.resizeTextMaxSize = 13;
                        var mRole = MakeLabel((memHost ? "房主 · " : "") + ArtCatalog.Actor(memHero).name, slotCard.transform, new Vector2(0f, 0.5f), new Vector2(96, -11), new Vector2(104, 18), 11);
                        mRole.alignment = TextAnchor.MiddleLeft;
                        mRole.color = memHost ? colGoldDark : colMuted;
                        mRole.resizeTextForBestFit = true;
                        mRole.resizeTextMinSize = 10;
                        mRole.resizeTextMaxSize = 11;
                    }
                    else
                    {
                        slotCard.raycastTarget = true;
                        var invBtn = slotCard.gameObject.AddComponent<Button>();
                        invBtn.targetGraphic = slotCard;
                        invBtn.onClick.AddListener(() =>
                        {
                            audioManager?.PlayUiClick();
                            platform.InviteFriend(activeRoom.roomCode, "来《一符镇万妖》一起开黑镇妖！", (_, msg) => { SetBanner(msg); ShowLobbyPage(); });
                        });
                        MakeImage("preserved-ui__add_round", slotCard.transform, new Vector2(0f, 0.5f), new Vector2(24, 0), new Vector2(30, 30), false);
                        var invLbl = MakeLabel("邀请道友\n空位 " + (s + 1) + "/" + maxSlots, slotCard.transform, new Vector2(0f, 0.5f), new Vector2(96, 0), new Vector2(100, 38), 12);
                        invLbl.alignment = TextAnchor.MiddleLeft;
                        invLbl.color = colMuted;
                    }
                }
            }

            // 紧凑 5 英雄头像切换坞（替代占满中屏的 5 张大卡）
            string[] heroes = { "hero_daotong", "hero_lingyi", "hero_leixiu", "hero_huofu", "hero_jianxia" };
            var heroDock = MakeImage("preserved-ui__card_paper", pageRoot,
                portrait ? new Vector2(0.5f, 0.5f) : new Vector2(0f, 0f),
                portrait ? new Vector2(0, -34) : new Vector2(540, 108),
                portrait ? new Vector2(944, 138) : new Vector2(582, 134), true);
            float hChipW = portrait ? 172f : 102f;
            float hChipH = portrait ? 114f : 112f;
            float hStep = portrait ? 182f : 110f;
            float hArtSz = portrait ? 70f : 68f;
            for (int i = 0; i < heroes.Length; i++)
            {
                string hid = heroes[i];
                var row = ArtCatalog.Actor(hid);
                bool isSel = selectedHeroId == hid;
                var chip = MakeImage(isSel ? "preserved-ui__card_selected" : "preserved-ui__card_normal",
                    heroDock.transform, new Vector2(0.5f, 0.5f), new Vector2((i - 2f) * hStep, 0), new Vector2(hChipW, hChipH), true);
                chip.raycastTarget = true;
                var btn = chip.gameObject.AddComponent<Button>();
                btn.targetGraphic = chip;
                btn.onClick.AddListener(() => { audioManager?.PlayUiClick(); selectedHeroId = hid; ShowLobbyPage(); });
                MakeImage(row.staticArt, chip.transform, new Vector2(0.5f, 0.5f), new Vector2(0, 14), new Vector2(hArtSz, hArtSz), false);
                var lbl = MakeLabel(row.name, chip.transform, new Vector2(0.5f, 0f), new Vector2(0, 18), new Vector2(hChipW - 12f, 24), portrait ? 16 : 14);
                lbl.color = isSel ? colOnJade : colInk;
                lbl.fontStyle = isSel ? FontStyle.Bold : FontStyle.Normal;
                lbl.resizeTextForBestFit = true;
                lbl.resizeTextMinSize = 11;
                lbl.resizeTextMaxSize = portrait ? 16 : 14;
            }

            // 左下/底部极简良心承诺微标
            var microBg = MakeRect("AntiWorkMicroTag", pageRoot,
                portrait ? new Vector2(0.5f, 0f) : new Vector2(0f, 0f),
                portrait ? new Vector2(0, 26) : new Vector2(236, 26),
                new Vector2(portrait ? 460 : 390, 28));
            microBg.gameObject.AddComponent<Image>().color = new Color(0.09f, 0.23f, 0.18f, 0.72f);
            var microLbl = MakeLabel("无体力限制  ·  0 付费数值  ·  随时开黑随时停", microBg, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(portrait ? 440 : 374, 24), 12);
            microLbl.color = colOnJade;

            // 4. 焦点主行动指令卡（横屏靠右悬停 564×738 / 竖屏贴底拇指热区 1008×700）
            var cmdPanel = MakeImage("preserved-ui__panel_main", pageRoot,
                portrait ? new Vector2(0.5f, 0f) : new Vector2(1f, 0.5f),
                portrait ? new Vector2(0, 410) : new Vector2(-326, -34),
                portrait ? new Vector2(1008, 704) : new Vector2(564, 738), true);
            float innerW = portrait ? 904f : 476f;
            float halfW = (innerW - 16f) * 0.5f;

            if (activeRoom != null)
            {
                BuildSquadCommandCard(cmdPanel.transform, innerW, halfW, portrait, colInk, colMuted, colOnJade, colGoldLight, colGoldDark);
            }
            else
            {
                BuildDefaultCommandCard(cmdPanel.transform, innerW, halfW, portrait, colInk, colMuted, colOnJade, colGoldDark, colJade);
            }

            // 面板底部分割线 + 5 圆章系统功能坞（严格承袭 01-main.webp 道家圆章美学）
            float divY = portrait ? -144f : -154f;
            var divRect = MakeRect("CommandDivider", cmdPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0, divY), new Vector2(innerW, 2));
            divRect.gameObject.AddComponent<Image>().color = new Color(0.78f, 0.65f, 0.42f, 0.45f);

            bool showVoluntary = loginState != null && YifuMonetizationGuard.ShouldShowVoluntaryRewardEntry(
                loginState.monetizationPolicy, platform.SupportsVoluntaryRewardedAds, loginState.profile.hasPermanentAdFree);
            BuildLobbyFeatureDock(cmdPanel.transform, innerW, portrait ? -238f : -246f, essenceVal, showVoluntary, colInk, colOnJade);

            UnifiedInputController.FocusFirstSelectable(pageRoot);
        }

        private void BuildDefaultCommandCard(Transform parent, float innerW, float halfW, bool portrait, Color colInk, Color colMuted, Color colOnJade, Color colGoldDark, Color colJade)
        {
            // 顶部标题与轻松节奏徽章（横屏显示，竖屏保持紧凑高度直接上模式卡）
            float modeY = portrait ? 256f : 238f;
            if (!portrait)
            {
                var hdr = MakeLabel("山门启程", parent, new Vector2(0.5f, 0.5f), new Vector2(-innerW * 0.5f + 78f, 304f), new Vector2(156, 40), 28);
                hdr.alignment = TextAnchor.MiddleLeft;
                hdr.fontStyle = FontStyle.Bold;
                hdr.color = colInk;

                var calmPill = MakeImage("preserved-ui__stat_field", parent, new Vector2(0.5f, 0.5f), new Vector2(innerW * 0.5f - 108f, 304f), new Vector2(216, 32), true);
                var calmLbl = MakeLabel("单局 6~10 分钟 · 随时撤离", calmPill.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(198, 24), 12);
                calmLbl.color = colJade;
                calmLbl.fontStyle = FontStyle.Bold;
            }

            // 3 模式切换卡（替代原散落两行的 6 个模式按钮）
            string featuredMode = rotationState != null && !string.IsNullOrEmpty(rotationState.featuredMode) ? rotationState.featuredMode : "skill_clone";
            string featuredName = ModeLabel(featuredMode);
            string[] tabIds = { "coop", "rotation", "pvp" };
            string[] tabTitles = { "镇妖合作", "本周轮换", "演武斗法" };
            string[] tabSubs = { "1~5人 · 经典", featuredName, "1v1 / 5v5 对抗" };
            float tabW = (innerW - 20f) / 3f;
            float tabStep = tabW + 10f;
            for (int i = 0; i < 3; i++)
            {
                string tid = tabIds[i];
                bool sel = selectedLobbyTab == tid;
                var tab = MakeImage(sel ? "preserved-ui__card_selected" : "preserved-ui__card_normal",
                    parent, new Vector2(0.5f, 0.5f), new Vector2((i - 1) * tabStep, modeY), new Vector2(tabW, 66), true);
                tab.raycastTarget = true;
                var tBtn = tab.gameObject.AddComponent<Button>();
                tBtn.targetGraphic = tab;
                tBtn.onClick.AddListener(() => { audioManager?.PlayUiClick(); selectedLobbyTab = tid; ShowLobbyPage(); });
                var tMain = MakeLabel(tabTitles[i], tab.transform, new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(tabW - 14f, 26), 17);
                tMain.fontStyle = FontStyle.Bold;
                tMain.color = sel ? colOnJade : colInk;
                var tSub = MakeLabel(tabSubs[i], tab.transform, new Vector2(0.5f, 0.5f), new Vector2(0, -14), new Vector2(tabW - 14f, 20), 12);
                tSub.color = sel ? new Color(0.96f, 0.85f, 0.55f) : colMuted;
                tSub.resizeTextForBestFit = true;
                tSub.resizeTextMinSize = 10;
                tSub.resizeTextMaxSize = 12;
            }

            // 模式简介卡
            float descY = portrait ? 166f : 146f;
            var descBox = MakeImage("preserved-ui__card_paper", parent, new Vector2(0.5f, 0.5f), new Vector2(0, descY), new Vector2(innerW, portrait ? 80 : 92), true);
            string descTitle;
            string descBody;
            if (selectedLobbyTab == "rotation")
            {
                string weekAff = rotationState != null && !string.IsNullOrEmpty(rotationState.weeklyAffixTitle) ? rotationState.weeklyAffixTitle : "五行周常词缀";
                descTitle = "本周零加肝轮换 · " + featuredName + "（" + weekAff + "）";
                descBody = featuredMode == "guard_furnace"
                    ? "1~5 人守护聚宝招财炉坚持 180 秒，拾取元宝自动修炉，共享常规奖励池不加肝。"
                    : (featuredMode == "polarity_doufa"
                        ? "2v2~5v5 阴阳极每 25 秒切换 +40% 爆发，公平预设拉平 0 养成差。"
                        : "全员锁定同 1 把轮换法宝畅爽刷怪，公平预设拉平 0 养成差，随时可撤离。");
            }
            else if (selectedLobbyTab == "pvp")
            {
                descTitle = "轻对抗演武斗法 · 公平拉平（0 局外养成差）";
                descBody = "1v1 好友演武（150s 选卡双停防偷杀）或 5v5 镇妖斗法（镜像战场竞速空投精英），输赢皆得永不过期战令经验。";
            }
            else
            {
                descTitle = "镇妖合作 · 五大春节首领 + 局内法宝升品";
                descBody = "自由单刷或 2~5 人开黑，免费阵法全队共享，\n倒地可互救，无体力限制、随时可撤离结算。";
            }
            var dTitleLbl = MakeLabel(descTitle, descBox.transform, new Vector2(0.5f, 1f), new Vector2(0, -24), new Vector2(innerW - 36f, 26), 15);
            dTitleLbl.alignment = TextAnchor.MiddleLeft;
            dTitleLbl.fontStyle = FontStyle.Bold;
            dTitleLbl.color = colInk;
            dTitleLbl.resizeTextForBestFit = true;
            dTitleLbl.resizeTextMinSize = 12;
            dTitleLbl.resizeTextMaxSize = 15;
            var dBodyLbl = MakeLabel(descBody, descBox.transform, new Vector2(0.5f, 0f), new Vector2(0, portrait ? 26 : 32), new Vector2(innerW - 36f, portrait ? 38 : 48), 13);
            dBodyLbl.alignment = TextAnchor.MiddleLeft;
            dBodyLbl.color = colMuted;
            dBodyLbl.resizeTextForBestFit = true;
            dBodyLbl.resizeTextMinSize = 11;
            dBodyLbl.resizeTextMaxSize = 13;

            // 战前轻配置双胶囊：阵法一键切 + 词缀浮层入口
            float prepY = portrait ? 88f : 64f;
            BuildPrepRow(parent, halfW, prepY, colInk, colGoldDark);

            // 唯一焦点主按钮 + 下方双次行动按钮
            float priY = portrait ? 8f : -16f;
            float secY = portrait ? -76f : -100f;
            string mmLabel = matchmakingQueued ? (!string.IsNullOrEmpty(matchmakingStatusText) ? matchmakingStatusText : "匹配中…点击取消") : "一键快速匹配";
            if (selectedLobbyTab == "rotation")
            {
                MakeButton("立即挑战 · " + featuredName, parent, new Vector2(0.5f, 0.5f), new Vector2(0, priY), new Vector2(innerW, 74), StartFeaturedRotation, false);
                MakeButton("单人秒开镇妖", parent, new Vector2(0.5f, 0.5f), new Vector2(-(halfW * 0.5f + 8f), secY), new Vector2(halfW, 56), () => StartQuickMatch("solo"), true);
                MakeButton("好友开黑 / 房码", parent, new Vector2(0.5f, 0.5f), new Vector2(halfW * 0.5f + 8f, secY), new Vector2(halfW, 56), ShowPartyRoomModal, true);
            }
            else if (selectedLobbyTab == "pvp")
            {
                MakeButton("镇妖斗法 5v5", parent, new Vector2(0.5f, 0.5f), new Vector2(0, priY), new Vector2(innerW, 74), () => StartQuickMatch("doufa"), false);
                MakeButton("1v1 好友演武", parent, new Vector2(0.5f, 0.5f), new Vector2(-(halfW * 0.5f + 8f), secY), new Vector2(halfW, 56), () => StartQuickMatch("duel_1v1"), true);
                MakeButton("好友开黑 / 房码", parent, new Vector2(0.5f, 0.5f), new Vector2(halfW * 0.5f + 8f, secY), new Vector2(halfW, 56), ShowPartyRoomModal, true);
            }
            else
            {
                MakeButton(mmLabel, parent, new Vector2(0.5f, 0.5f), new Vector2(0, priY), new Vector2(innerW, 74), () => ToggleQuickMatchQueue("coop"), matchmakingQueued);
                MakeButton("单人秒开镇妖", parent, new Vector2(0.5f, 0.5f), new Vector2(-(halfW * 0.5f + 8f), secY), new Vector2(halfW, 56), () => StartQuickMatch("solo"), true);
                MakeButton("好友开黑 / 房码", parent, new Vector2(0.5f, 0.5f), new Vector2(halfW * 0.5f + 8f, secY), new Vector2(halfW, 56), ShowPartyRoomModal, true);
            }
        }

        private void BuildSquadCommandCard(Transform parent, float innerW, float halfW, bool portrait, Color colInk, Color colMuted, Color colOnJade, Color colGoldLight, Color colGoldDark)
        {
            int memberCount = activeRoom.members != null ? activeRoom.members.Length : 1;
            bool isHost = loginState == null || string.IsNullOrEmpty(activeRoom.hostPlayerId) || activeRoom.hostPlayerId == loginState.profile.playerId;

            // 1. 深玉鎏金房码顶盒
            float headerY = portrait ? 248f : 254f;
            var roomBox = MakeImage("preserved-ui__section_plate", parent, new Vector2(0.5f, 0.5f), new Vector2(0, headerY), new Vector2(innerW, portrait ? 102 : 112), true);
            var rMeta = MakeLabel(ModeLabel(activeRoom.mode) + "  ·  " + memberCount + "/" + activeRoom.maxPlayers + " 人就位",
                roomBox.transform, new Vector2(0f, 1f), new Vector2(214, -26), new Vector2(290, 26), 15);
            rMeta.alignment = TextAnchor.MiddleLeft;
            rMeta.color = colOnJade;
            rMeta.fontStyle = FontStyle.Bold;

            var rCode = MakeLabel("房码  " + activeRoom.roomCode, roomBox.transform, new Vector2(0f, 0f), new Vector2(214, 32), new Vector2(290, 40), 26);
            rCode.alignment = TextAnchor.MiddleLeft;
            rCode.color = colGoldLight;
            rCode.fontStyle = FontStyle.Bold;

            MakeButton("复制房码", roomBox.transform, new Vector2(1f, 0.5f), new Vector2(-196, 0), new Vector2(128, 42), () =>
            {
                GUIUtility.systemCopyBuffer = activeRoom.roomCode;
                SetBanner("已复制开黑房码：" + activeRoom.roomCode + "，发给好友即可一键入队！");
                ShowLobbyPage();
            }, true);
            MakeButton("退出", roomBox.transform, new Vector2(1f, 0.5f), new Vector2(-84, 0), new Vector2(88, 42), () =>
            {
                activeRoom = null;
                SetBanner("已离开房间，返回山门大厅");
                ShowLobbyPage();
            }, true);

            // 2. 竖屏队员概览 / 全队同乐礼炮与仙茶席条（保留全量庆祝玩法）
            float celY = portrait ? 156f : 154f;
            if (portrait)
            {
                string membersDesc = "";
                if (activeRoom.members != null)
                {
                    for (int m = 0; m < activeRoom.members.Length; m++)
                    {
                        if (m > 0) membersDesc += "、";
                        membersDesc += activeRoom.members[m].nickname;
                    }
                }
                var mLine = MakeLabel("队员：" + membersDesc, parent, new Vector2(0.5f, 0.5f), new Vector2(0, 184), new Vector2(innerW - 12f, 26), 14);
                mLine.color = colMuted;
                mLine.resizeTextForBestFit = true;
                mLine.resizeTextMinSize = 11;
                mLine.resizeTextMaxSize = 14;
                celY = 142f;
            }
            MakeButton("放招财礼炮(请全队)", parent, new Vector2(0.5f, 0.5f), new Vector2(-(halfW * 0.5f + 8f), celY), new Vector2(halfW, 50), () => CastCelebrationInActiveRoom("celebration_firework"), true);
            var claimableCel = FindClaimableCelebration(activeRoom);
            if (claimableCel != null)
            {
                string celId = claimableCel.celebrationId;
                MakeButton("沾喜气 +" + claimableCel.rewardCoins + "币(" + claimableCel.casterNickname + ")", parent, new Vector2(0.5f, 0.5f),
                    new Vector2(halfW * 0.5f + 8f, celY), new Vector2(halfW, 50), () => ClaimRoomCelebrationFromBar(celId), false);
            }
            else
            {
                MakeButton("摆仙茶席(全队+70币)", parent, new Vector2(0.5f, 0.5f), new Vector2(halfW * 0.5f + 8f, celY), new Vector2(halfW, 50), () => CastCelebrationInActiveRoom("celebration_tea_feast"), true);
            }

            // 3. 战前阵法与词缀双芯片
            BuildPrepRow(parent, halfW, portrait ? 78f : 76f, colInk, colGoldDark);

            // 4. 房主立即开战主按钮 + 邀请好友 / 刷新队伍双次钮
            string startLabel = activeRoom.status == "in_battle"
                ? "进入战斗"
                : (isHost ? ("立即开战 (" + memberCount + "/" + activeRoom.maxPlayers + ")") : "等待房主开战");
            MakeButton(startLabel, parent, new Vector2(0.5f, 0.5f), new Vector2(0, portrait ? 2f : -6f), new Vector2(innerW, 74), LaunchRoomIntoBattle, !isHost && activeRoom.status != "in_battle");

            float secY = portrait ? -78f : -94f;
            MakeButton("邀请好友", parent, new Vector2(0.5f, 0.5f), new Vector2(-(halfW * 0.5f + 8f), secY), new Vector2(halfW, 56), () =>
            {
                platform.InviteFriend(activeRoom.roomCode, "来《一符镇万妖》一起开黑镇妖！", (_, msg) => { SetBanner(msg); ShowLobbyPage(); });
            }, true);
            MakeButton("刷新队伍", parent, new Vector2(0.5f, 0.5f), new Vector2(halfW * 0.5f + 8f, secY), new Vector2(halfW, 56), RefreshActiveRoom, true);
        }

        private void BuildPrepRow(Transform parent, float halfW, float yPos, Color colInk, Color colGoldDark)
        {
            var formChip = MakeImage("preserved-ui__stat_field", parent, new Vector2(0.5f, 0.5f), new Vector2(-(halfW * 0.5f + 8f), yPos), new Vector2(halfW, 48), true);
            formChip.raycastTarget = true;
            var fBtn = formChip.gameObject.AddComponent<Button>();
            fBtn.targetGraphic = formChip;
            fBtn.onClick.AddListener(() => { audioManager?.PlayUiClick(); CycleFormation(); });
            var fLbl = MakeLabel("阵法：" + GetShortFormationName(), formChip.transform, new Vector2(0f, 0.5f), new Vector2(halfW * 0.5f - 12f, 0), new Vector2(halfW - 44f, 32), 15);
            fLbl.alignment = TextAnchor.MiddleLeft;
            fLbl.color = colInk;
            fLbl.fontStyle = FontStyle.Bold;
            fLbl.resizeTextForBestFit = true;
            fLbl.resizeTextMinSize = 12;
            fLbl.resizeTextMaxSize = 15;
            MakeImage("preserved-ui__dropdown_arrow", formChip.transform, new Vector2(1f, 0.5f), new Vector2(-20, 0), new Vector2(16, 12), false);

            var affixChip = MakeImage("preserved-ui__stat_field", parent, new Vector2(0.5f, 0.5f), new Vector2(halfW * 0.5f + 8f, yPos), new Vector2(halfW, 48), true);
            affixChip.raycastTarget = true;
            var aBtn = affixChip.gameObject.AddComponent<Button>();
            aBtn.targetGraphic = affixChip;
            aBtn.onClick.AddListener(() => { audioManager?.PlayUiClick(); ShowAffixModal(); });
            var aLbl = MakeLabel("词缀：" + GetAffixSummary(), affixChip.transform, new Vector2(0f, 0.5f), new Vector2(halfW * 0.5f - 12f, 0), new Vector2(halfW - 44f, 32), 15);
            aLbl.alignment = TextAnchor.MiddleLeft;
            aLbl.color = selectedAffixes.Count > 0 ? colGoldDark : colInk;
            aLbl.fontStyle = FontStyle.Bold;
            aLbl.resizeTextForBestFit = true;
            aLbl.resizeTextMinSize = 12;
            aLbl.resizeTextMaxSize = 15;
            MakeImage("preserved-ui__dropdown_arrow", affixChip.transform, new Vector2(1f, 0.5f), new Vector2(-20, 0), new Vector2(16, 12), false);
        }

        private void BuildLobbyFeatureDock(Transform parent, float innerW, float yPos, int essenceVal, bool showVoluntary, Color colInk, Color colOnJade)
        {
            var entries = new List<(string label, string icon, string badge, UnityEngine.Events.UnityAction action)>
            {
                ("炼器台", "preserved-ui__badge_lotus", essenceVal > 0 ? essenceVal.ToString() : "", ShowForgeModal),
                ("公开房", "preserved-ui__icon_pavilion", "", OpenRoomListPage),
                ("外观商城", "preserved-ui__badge_compass", "", OpenShopPage),
                ("永不战令", "preserved-ui__icon_scroll", "", OpenTravelPassPage)
            };
            if (showVoluntary)
            {
                string rewardTitle = (loginState != null && loginState.profile != null && loginState.profile.hasPermanentAdFree) ? "免广福礼" : "招财福礼";
                entries.Add((rewardTitle, "preserved-ui__reward_coin_tile", "", ClaimVoluntaryReward));
            }
            int count = entries.Count;
            float step = innerW / count;
            for (int i = 0; i < count; i++)
            {
                var item = entries[i];
                float x = (i - (count - 1) * 0.5f) * step;
                var slot = MakeRect("Dock_" + item.label, parent, new Vector2(0.5f, 0.5f), new Vector2(x, yPos), new Vector2(88, 96));
                var ring = MakeImage("preserved-ui__portrait_ring", slot, new Vector2(0.5f, 1f), new Vector2(0, -34), new Vector2(64, 64), false);
                ring.raycastTarget = true;
                var btn = ring.gameObject.AddComponent<Button>();
                btn.targetGraphic = ring;
                var captured = item.action;
                btn.onClick.AddListener(() => { audioManager?.PlayUiClick(); captured?.Invoke(); });
                MakeImage(item.icon, ring.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(44, 44), false);
                if (!string.IsNullOrEmpty(item.badge))
                {
                    var bRect = MakeRect("Badge", ring.transform, new Vector2(1f, 1f), new Vector2(-4, -8), new Vector2(34, 18));
                    bRect.gameObject.AddComponent<Image>().color = new Color(0.79f, 0.23f, 0.17f, 0.96f);
                    var bTxt = MakeLabel(item.badge, bRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(30, 16), 11);
                    bTxt.color = colOnJade;
                    bTxt.fontStyle = FontStyle.Bold;
                }
                var lbl = MakeLabel(item.label, slot, new Vector2(0.5f, 0f), new Vector2(0, 14), new Vector2(88, 24), 14);
                lbl.color = colInk;
                lbl.fontStyle = FontStyle.Bold;
            }
        }

        private void ShowAffixModal()
        {
            BeginModal("AffixModal", "affix", new Vector2(780, 520));
            var bg = MakeImage("preserved-ui__panel_main", modalLayer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(780, 520), true);
            var titlePlate = MakeImage("preserved-ui__title_plate", bg.transform, new Vector2(0.5f, 1f), new Vector2(0, 6), new Vector2(380, 74), true);
            var tTxt = MakeLabel("局内房间词缀（最多选 2 项）", titlePlate.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(320, 40), 22);
            tTxt.color = new Color(0.99f, 0.96f, 0.86f);

            var affixes = new (string id, string title, string desc)[]
            {
                ("affix_festive_bounty", "招财灯会", "局内招财灵币掉落与节日欢庆氛围提升（纯外观奖励）"),
                ("affix_swift_wind", "乘风御剑", "全队移动与节奏更轻快，适合快节奏爽刷"),
                ("affix_boss_rush", "万妖来朝", "妖魔与首领攻势更猛烈，适合开黑小队配合挑战")
            };
            for (int i = 0; i < affixes.Length; i++)
            {
                var af = affixes[i];
                bool on = HasAffix(af.id);
                var row = MakeImage(on ? "preserved-ui__card_selected" : "preserved-ui__card_paper",
                    bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -138 - i * 96), new Vector2(676, 82), true);
                row.raycastTarget = true;
                var btn = row.gameObject.AddComponent<Button>();
                btn.targetGraphic = row;
                string capturedId = af.id;
                btn.onClick.AddListener(() => { audioManager?.PlayUiClick(); ToggleAffix(capturedId); ShowAffixModal(); });
                MakeImage(on ? "preserved-ui__checkbox_on" : "preserved-ui__checkbox_off", row.transform, new Vector2(0f, 0.5f), new Vector2(44, 0), new Vector2(36, 36), false);
                var nm = MakeLabel(af.title + (on ? "  ✓ 已启用" : ""), row.transform, new Vector2(0f, 0.5f), new Vector2(360, 14), new Vector2(560, 28), 20);
                nm.alignment = TextAnchor.MiddleLeft;
                nm.fontStyle = FontStyle.Bold;
                nm.color = on ? new Color(0.99f, 0.96f, 0.86f) : new Color(0.16f, 0.13f, 0.09f);
                var ds = MakeLabel(af.desc, row.transform, new Vector2(0f, 0.5f), new Vector2(360, -16), new Vector2(560, 24), 14);
                ds.alignment = TextAnchor.MiddleLeft;
                ds.color = on ? new Color(0.95f, 0.88f, 0.68f) : new Color(0.42f, 0.36f, 0.28f);
            }
            MakeButton("确定", bg.transform, new Vector2(0.5f, 0f), new Vector2(0, 54), new Vector2(240, 56), ClearModal, false);
            UnifiedInputController.FocusFirstSelectable(modalLayer);
        }

        private void ShowPartyRoomModal()
        {
            BeginModal("PartyRoomModal", "party", new Vector2(820, 540));
            var bg = MakeImage("preserved-ui__panel_main", modalLayer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820, 540), true);
            var titlePlate = MakeImage("preserved-ui__title_plate", bg.transform, new Vector2(0.5f, 1f), new Vector2(0, 6), new Vector2(380, 74), true);
            var tTxt = MakeLabel("好友开黑 / 房码直连", titlePlate.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(320, 40), 23);
            tTxt.color = new Color(0.99f, 0.96f, 0.86f);

            MakeLabel("支持 1~5 人好友同队不撞角，任一队友持春节主题或 DLC 即全队免费共享",
                bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -96), new Vector2(720, 36), 16);

            // 创建开黑房间 & 公开房入口
            MakeButton("创建开黑房间 (1~5人)", bg.transform, new Vector2(0.5f, 0.5f), new Vector2(-176, 76), new Vector2(320, 66), () =>
            {
                ClearModal();
                StartQuickMatch("coop");
            }, false);
            MakeButton("浏览公开开黑房", bg.transform, new Vector2(0.5f, 0.5f), new Vector2(176, 76), new Vector2(320, 66), () =>
            {
                ClearModal();
                OpenRoomListPage();
            }, true);

            // 6 位房码直连卡片
            var codeCard = MakeImage("preserved-ui__card_paper", bg.transform, new Vector2(0.5f, 0.5f), new Vector2(0, -48), new Vector2(692, 134), true);
            var cHint = MakeLabel("已有好友房间码？输入 6 位房码立即入队", codeCard.transform, new Vector2(0.5f, 1f), new Vector2(0, -28), new Vector2(620, 28), 16);
            cHint.fontStyle = FontStyle.Bold;
            var codeField = MakeInputField("输入好友6位房码…", joinRoomCodeInput, codeCard.transform, new Vector2(0.5f, 0f), new Vector2(-148, 48), new Vector2(344, 56));
            codeField.onValueChanged.AddListener(v => joinRoomCodeInput = (v ?? "").Trim().ToUpperInvariant());
            MakeButton("房码加入开黑", codeCard.transform, new Vector2(0.5f, 0f), new Vector2(182, 48), new Vector2(268, 58), () =>
            {
                ClearModal();
                JoinRoomByCode(joinRoomCodeInput);
            }, false);

            MakeButton("返回大厅", bg.transform, new Vector2(0.5f, 0f), new Vector2(0, 54), new Vector2(220, 54), ClearModal, true);
            UnifiedInputController.FocusFirstSelectable(modalLayer);
        }

        private void ShowPresetsModal()
        {
            if (loginState == null || loginState.profile == null)
            {
                SetBanner("尚未连接平台服，暂不可管理快捷预设");
                ShowLobbyPage();
                return;
            }
            var prof = loginState.profile;
            int cap = prof.presetSlotCap > 0 ? prof.presetSlotCap : 2;
            var list = prof.loadoutPresets ?? new LoadoutPresetDto[0];
            BeginModal("PresetsModal", "presets", new Vector2(1040, 680));
            var bg = MakeImage("preserved-ui__panel_main", modalLayer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1040, 680), true);
            MakeLabel("开黑快捷方案预设（" + list.Length + "/" + cap + " 套 · 0 战斗数值轻便利）", bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -48), new Vector2(880, 44), 24);
            string curFormationId = FormationIds[selectedFormationIdx % FormationIds.Length];
            string curHeroName = ArtCatalog.Actor(selectedHeroId).name;
            MakeButton("保存当前配置（" + curHeroName + "）", bg.transform, new Vector2(0.5f, 1f), new Vector2(-170, -106), new Vector2(360, 48), () =>
            {
                string mode = string.IsNullOrEmpty(selectedLobbyTab) || selectedLobbyTab == "rotation" ? "coop" : selectedLobbyTab;
                StartCoroutine(api.SaveLoadoutPreset(new SavePresetRequestDto
                {
                    playerId = prof.playerId,
                    presetId = "",
                    name = curHeroName + "·" + ModeLabel(mode),
                    mode = mode,
                    heroId = selectedHeroId,
                    formationId = curFormationId,
                    affixes = selectedAffixes.ToArray()
                }, (resp, err) =>
                {
                    if (resp != null && resp.ok && resp.profile != null)
                    {
                        loginState.profile = resp.profile;
                        SetBanner(resp.message);
                    }
                    else SetBanner("保存预设提示：" + err);
                    ShowPresetsModal();
                }));
            });
            if (!IsProfileOwned("preset_slot_expand"))
            {
                MakeButton("商城扩容至 5 套（¥6）", bg.transform, new Vector2(0.5f, 1f), new Vector2(210, -106), new Vector2(310, 48), () =>
                {
                    ClearModal();
                    OpenShopWithCategory("pass_card");
                }, true);
            }

            if (list.Length == 0)
            {
                MakeLabel("暂无已保存方案。选好出战道友、阵法与词缀后点上方按钮一键保存。", bg.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(840, 64), 20);
            }
            else
            {
                int showCount = Mathf.Min(list.Length, 5);
                for (int i = 0; i < showCount; i++)
                {
                    var pr = list[i];
                    var row = MakeImage("preserved-ui__list_row", bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -182 - i * 82), new Vector2(920, 70), true);
                    string hName = IsValidHeroId(pr.heroId) ? ArtCatalog.Actor(pr.heroId).name : pr.heroId;
                    MakeLabel(pr.name + "  |  " + ModeLabel(pr.mode) + "  |  " + hName + "  |  阵法:" + pr.formationId,
                        row.transform, new Vector2(0f, 0.5f), new Vector2(320, 0), new Vector2(580, 48), 16);
                    var captured = pr;
                    MakeButton("一键套用", row.transform, new Vector2(1f, 0.5f), new Vector2(-204, 0), new Vector2(138, 46), () =>
                    {
                        if (IsValidHeroId(captured.heroId)) selectedHeroId = captured.heroId;
                        for (int f = 0; f < FormationIds.Length; f++)
                            if (FormationIds[f] == captured.formationId) selectedFormationIdx = f;
                        selectedAffixes.Clear();
                        if (captured.affixes != null) selectedAffixes.AddRange(captured.affixes);
                        if (!string.IsNullOrEmpty(captured.mode)) selectedLobbyTab = captured.mode;
                        SetBanner("已一键切换至快捷方案【" + captured.name + "】");
                        ClearModal();
                        ShowLobbyPage();
                    });
                    MakeButton("删除", row.transform, new Vector2(1f, 0.5f), new Vector2(-72, 0), new Vector2(102, 46), () =>
                    {
                        StartCoroutine(api.DeleteLoadoutPreset(new DeletePresetRequestDto
                        {
                            playerId = prof.playerId,
                            presetId = captured.presetId
                        }, (resp, err) =>
                        {
                            if (resp != null && resp.ok && resp.profile != null)
                            {
                                loginState.profile = resp.profile;
                                SetBanner(resp.message);
                            }
                            else SetBanner("删除预设失败：" + err);
                            ShowPresetsModal();
                        }));
                    }, true);
                }
            }
            MakeButton("返回大厅", bg.transform, new Vector2(0.5f, 0f), new Vector2(0, 48), new Vector2(220, 52), () => { ClearModal(); ShowLobbyPage(); }, true);
            UnifiedInputController.FocusFirstSelectable(modalLayer);
        }

        private void ShowHighlightsModal()
        {
            if (loginState == null || loginState.profile == null)
            {
                SetBanner("尚未连接平台服，暂不可查看战绩收藏");
                ShowLobbyPage();
                return;
            }
            var prof = loginState.profile;
            int cap = prof.highlightSlotCap > 0 ? prof.highlightSlotCap : 5;
            var pinned = prof.pinnedHighlights ?? new MatchHighlightDto[0];
            var recent = prof.recentMatches ?? new MatchHighlightDto[0];
            BeginModal("HighlightsModal", "highlights", new Vector2(1100, 720));
            var bg = MakeImage("preserved-ui__panel_main", modalLayer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1100, 720), true);
            MakeLabel("精彩战绩永久收藏阁（已收藏 " + pinned.Length + "/" + cap + " 席 · 0 数值纯纪念）", bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -48), new Vector2(920, 44), 24);
            if (!IsProfileOwned("highlight_vault_expand"))
            {
                MakeButton("扩容至 20 席（¥6）", bg.transform, new Vector2(1f, 1f), new Vector2(-148, -48), new Vector2(220, 46), () =>
                {
                    ClearModal();
                    OpenShopWithCategory("pass_card");
                }, true);
            }

            MakeLabel("已永久收藏（最多展示前 4 席）", bg.transform, new Vector2(0f, 1f), new Vector2(210, -104), new Vector2(360, 32), 17);
            if (pinned.Length == 0)
            {
                MakeLabel("暂未收藏对局，完成对局后可在结算页或下方最近战绩一键收藏。", bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -152), new Vector2(940, 40), 16);
            }
            else
            {
                for (int i = 0; i < pinned.Length && i < 4; i++)
                {
                    var h = pinned[i];
                    var row = MakeImage("preserved-ui__list_row", bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -152 - i * 62), new Vector2(980, 54), true);
                    MakeLabel((h.isMvp ? "[MVP] " : "") + ModeLabel(h.mode) + " · " + h.result + " · 波次" + h.wavesCleared + " · 击杀" + h.kills + " · " + h.durationSec + "秒",
                        row.transform, new Vector2(0f, 0.5f), new Vector2(360, 0), new Vector2(680, 38), 15);
                    string mid = h.matchId;
                    MakeButton("移出", row.transform, new Vector2(1f, 0.5f), new Vector2(-84, 0), new Vector2(124, 38), () =>
                    {
                        StartCoroutine(api.UnpinMatchHighlight(new UnpinHighlightRequestDto
                        {
                            playerId = prof.playerId,
                            matchId = mid
                        }, (resp, err) =>
                        {
                            if (resp != null && resp.ok && resp.profile != null)
                            {
                                loginState.profile = resp.profile;
                                SetBanner(resp.message);
                            }
                            else SetBanner("移出失败：" + err);
                            ShowHighlightsModal();
                        }));
                    }, true);
                }
            }

            MakeLabel("最近对局记录（一键收入收藏阁）", bg.transform, new Vector2(0f, 1f), new Vector2(210, -408), new Vector2(360, 32), 17);
            if (recent.Length == 0)
            {
                MakeLabel("暂无最近对局记录，完成一局镇妖或斗法后自动写入。", bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -456), new Vector2(940, 40), 16);
            }
            else
            {
                for (int i = 0; i < recent.Length && i < 3; i++)
                {
                    var h = recent[i];
                    var row = MakeImage("preserved-ui__list_row", bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -456 - i * 62), new Vector2(980, 54), true);
                    MakeLabel((h.isMvp ? "[MVP] " : "") + ModeLabel(h.mode) + " · " + h.result + " · 波次" + h.wavesCleared + " · 击杀" + h.kills + " · " + h.durationSec + "秒",
                        row.transform, new Vector2(0f, 0.5f), new Vector2(360, 0), new Vector2(680, 38), 15);
                    string mid = h.matchId;
                    MakeButton("永久收藏", row.transform, new Vector2(1f, 0.5f), new Vector2(-94, 0), new Vector2(142, 38), () => PinHighlightByMatchId(mid, true));
                }
            }

            MakeButton("返回大厅", bg.transform, new Vector2(0.5f, 0f), new Vector2(0, 42), new Vector2(220, 50), () => { ClearModal(); ShowLobbyPage(); }, true);
            UnifiedInputController.FocusFirstSelectable(modalLayer);
        }

        private void PinHighlightByMatchId(string matchId, bool reopenModal)
        {
            if (loginState == null || loginState.profile == null || string.IsNullOrEmpty(matchId)) return;
            StartCoroutine(api.PinMatchHighlight(new PinHighlightRequestDto
            {
                playerId = loginState.profile.playerId,
                matchId = matchId
            }, (resp, err) =>
            {
                if (resp != null && resp.ok && resp.profile != null)
                {
                    loginState.profile = resp.profile;
                    SetBanner(resp.message);
                }
                else SetBanner("收藏战绩提示：" + err);
                if (reopenModal) ShowHighlightsModal();
            }));
        }

        private bool IsProfileOwned(string itemId)
        {
            if (loginState == null || loginState.profile == null || loginState.profile.ownedItemIds == null) return false;
            for (int i = 0; i < loginState.profile.ownedItemIds.Length; i++)
                if (loginState.profile.ownedItemIds[i] == itemId) return true;
            return false;
        }

        private void OpenRoomListPage()
        {
            if (loginState == null)
            {
                SetBanner("尚未连接平台服");
                ShowLobbyPage();
                return;
            }
            StartCoroutine(api.ListRooms((resp, err) =>
            {
                if (resp == null || !resp.ok)
                {
                    SetBanner("拉取房间列表失败：" + err);
                    ShowLobbyPage();
                    return;
                }
                publicRooms = resp.rooms ?? new RoomViewDto[0];
                RenderRoomListPage();
            }));
        }

        private void RenderRoomListPage()
        {
            ResetPage(false);
            var panel = MakeImage("preserved-ui__panel_main", pageRoot, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1440, 860), true);
            MakeLabel("公开开黑房间列表（点击一键加入，任一队友持主题皮肤即全队共享）", panel.transform, new Vector2(0.5f, 1f), new Vector2(0, -56), new Vector2(1060, 56), 25);
            MakeButton("返回大厅", panel.transform, new Vector2(0f, 1f), new Vector2(130, -56), new Vector2(180, 58), ShowLobbyPage);
            MakeButton("刷新列表", panel.transform, new Vector2(1f, 1f), new Vector2(-130, -56), new Vector2(180, 58), OpenRoomListPage);

            if (publicRooms.Length == 0)
            {
                MakeLabel("当前暂无等待中的公开开黑房，可返回大厅创建一个！", panel.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960, 80), 26);
            }
            else
            {
                for (int i = 0; i < publicRooms.Length && i < 6; i++)
                {
                    var r = publicRooms[i];
                    var row = MakeImage("preserved-ui__list_row", panel.transform, new Vector2(0.5f, 1f),
                        new Vector2(0, -155 - i * 112), new Vector2(1300, 96), true);
                    int count = r.members != null ? r.members.Length : 0;
                    string themeTag = string.IsNullOrEmpty(r.sharedByPlayerId) ? "默认庭院" : ("共享主题:" + r.sharedRoomThemeId);
                    MakeLabel("房码 " + r.roomCode + "  |  人数 " + count + "/" + r.maxPlayers + "  |  状态 " + r.status + "  |  " + themeTag,
                        row.transform, new Vector2(0f, 0.5f), new Vector2(470, 0), new Vector2(900, 76), 21);
                    string targetCode = r.roomCode;
                    MakeButton("一键加入", row.transform, new Vector2(1f, 0.5f), new Vector2(-120, 0), new Vector2(180, 58), () => JoinRoomByCode(targetCode));
                }
            }
            UnifiedInputController.FocusFirstSelectable(pageRoot);
        }

        private void JoinRoomByCode(string code)
        {
            if (loginState == null) return;
            if (string.IsNullOrWhiteSpace(code))
            {
                SetBanner("请输入有效的 6 位开黑房码");
                ShowLobbyPage();
                return;
            }
            StartCoroutine(api.JoinRoom(new JoinRoomRequestDto
            {
                playerId = loginState.profile.playerId,
                roomCode = code.Trim().ToUpperInvariant(),
                heroId = selectedHeroId
            }, (resp, err) =>
            {
                if (resp == null || !resp.ok)
                {
                    SetBanner("加入房间失败：" + err);
                    ShowLobbyPage();
                    return;
                }
                activeRoom = resp.room;
                SetBanner("已加入开黑房间 " + activeRoom.roomCode + "（全队共享主题：" + activeRoom.sharedRoomThemeId + "）");
                ShowLobbyPage();
            }));
        }

        private void RefreshActiveRoom()
        {
            if (activeRoom == null) return;
            StartCoroutine(api.GetRoom(activeRoom.roomId, (resp, err) =>
            {
                if (resp != null && resp.ok && resp.room != null)
                {
                    activeRoom = resp.room;
                    SetBanner("已同步最新队伍状态，当前人数：" + (activeRoom.members != null ? activeRoom.members.Length : 0));
                }
                else SetBanner("刷新房间失败：" + err);
                ShowLobbyPage();
            }));
        }

        private void StartQuickMatch(string mode)
        {
            if (loginState == null)
            {
                SetBanner("尚未连接平台服，请先启动 yifu_platform (:18081)");
                ShowLobbyPage();
                return;
            }
            StartCoroutine(api.CreateRoom(new CreateRoomRequestDto
            {
                playerId = loginState.profile.playerId,
                mode = mode,
                maxPlayers = mode == "solo" ? 1 : (mode == "duel_1v1" ? 2 : ((mode == "doufa" || mode == "polarity_doufa") ? 10 : 5)),
                heroId = selectedHeroId,
                affixes = selectedAffixes.ToArray(),
                formationId = FormationIds[selectedFormationIdx % FormationIds.Length],
                cloneWeaponId = (mode == "skill_clone" && rotationState != null) ? rotationState.cloneWeaponId : ""
            }, (resp, err) =>
            {
                if (resp == null || !resp.ok)
                {
                    SetBanner("建房失败：" + err);
                    ShowLobbyPage();
                    return;
                }
                activeRoom = resp.room;
                if (mode == "solo" || mode == "skill_clone" || mode == "guard_furnace")
                {
                    LaunchRoomIntoBattle();
                }
                else
                {
                    SetBanner(ModeLabel(mode) + " 房间创建成功！房码：" + activeRoom.roomCode + (IsPvpMode(mode) ? "（至少 2 人可开战，入房顺序交替分队）" : ""));
                    ShowLobbyPage();
                }
            }));
        }

        private void CycleFormation()
        {
            selectedFormationIdx = (selectedFormationIdx + 1) % FormationIds.Length;
            SetBanner("已免费切换全队阵法：【" + FormationNames[selectedFormationIdx] + "】（0 门槛全队生效）");
            ShowLobbyPage();
        }

        private void StartFeaturedRotation()
        {
            string mode = rotationState != null && !string.IsNullOrEmpty(rotationState.featuredMode) ? rotationState.featuredMode : "skill_clone";
            if (mode == "polarity_doufa")
            {
                ToggleQuickMatchQueue(mode);
            }
            else
            {
                StartQuickMatch(mode);
            }
        }

        private void ToggleQuickMatchQueue(string mode)
        {
            if (loginState == null)
            {
                SetBanner("尚未连接平台服");
                ShowLobbyPage();
                return;
            }
            if (matchmakingQueued)
            {
                matchmakingQueued = false;
                matchmakingStatusText = "";
                StartCoroutine(api.CancelMatchmaking(new MatchmakingCancelRequestDto { playerId = loginState.profile.playerId }, (_, __) =>
                {
                    SetBanner("已取消快速匹配");
                    ShowLobbyPage();
                }));
                return;
            }
            matchmakingMode = string.IsNullOrEmpty(mode) ? "coop" : mode;
            StartCoroutine(api.EnqueueMatchmaking(new MatchmakingEnqueueRequestDto
            {
                playerId = loginState.profile.playerId,
                mode = matchmakingMode,
                heroId = selectedHeroId,
                formationId = FormationIds[selectedFormationIdx % FormationIds.Length],
                roomId = activeRoom != null && activeRoom.status == "waiting" ? activeRoom.roomId : ""
            }, (resp, err) =>
            {
                if (resp == null || !resp.ok)
                {
                    SetBanner("快速匹配失败：" + err);
                    ShowLobbyPage();
                    return;
                }
                if (resp.status == "matched" && !string.IsNullOrEmpty(resp.battleWsUrl))
                {
                    matchmakingQueued = false;
                    matchmakingStatusText = "";
                    EnterBattleScene(resp.battleWsUrl);
                    return;
                }
                matchmakingQueued = true;
                matchmakingStatusText = "匹配中 (" + resp.queuedPlayers + "/" + resp.targetPlayers + ") · 取消";
                nextMatchPollTime = Time.unscaledTime + 1.0f;
                SetBanner("已加入【" + ModeLabel(matchmakingMode) + "】一键快速匹配队列（8秒自动扩窗、15秒兜底不卡死）");
                ShowLobbyPage();
            }));
        }

        private void ShowForgeModal()
        {
            if (loginState == null || loginState.profile == null) return;
            BeginModal("ForgeModal", "forge", new Vector2(1180, 620));
            var bg = MakeImage("preserved-ui__panel_main", modalLayer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1180, 620), true);
            var titlePlate = MakeImage("preserved-ui__title_plate", bg.transform, new Vector2(0.5f, 1f), new Vector2(0, 6), new Vector2(440, 80), true);
            var titleTxt = MakeLabel("免费 PvE 炼器台", titlePlate.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300, 44), 26);
            titleTxt.color = new Color(0.99f, 0.96f, 0.85f);

            var prof = loginState.profile;
            MakeLabel("免费炼器灵粹：" + prof.forgeEssence + "（仅对局免费产出，商城绝不售卖）  |  保底进度：" + prof.forgePity + "/3（满 3 败必成 · 永不掉级）\n公平红线：仅 PvE 镇妖生效，1v1 演武 / 斗法 / 克隆赛自动拉平（0 付费数值）",
                bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -94), new Vector2(1060, 66), 18);

            string[] slotTitles = { "头冠 · 增伤", "道袍 · 气血", "佩玉 · 身法", "法器 · 护身" };
            string[] slotIcons = { "preserved-ui__badge_lotus", "preserved-ui__icon_pavilion", "preserved-ui__reward_coin_tile", "preserved-ui__badge_taiji" };
            string[] tierNames = { "未炼", "凡品", "灵品", "宝品", "仙品", "鸿蒙" };
            for (int i = 0; i < 4; i++)
            {
                int tier = (prof.forgeTiers != null && i < prof.forgeTiers.Length) ? Mathf.Clamp(prof.forgeTiers[i], 0, 5) : 0;
                int cost = 30 + tier * 20;
                var card = MakeImage("preserved-ui__card_paper", bg.transform, new Vector2(0.5f, 0.5f), new Vector2((i - 1.5f) * 265f, -12f), new Vector2(246, 326), true);
                MakeImage(slotIcons[i], card.transform, new Vector2(0.5f, 1f), new Vector2(0, -64), new Vector2(82, 82), false);
                MakeLabel(slotTitles[i], card.transform, new Vector2(0.5f, 1f), new Vector2(0, -134), new Vector2(220, 36), 20);
                MakeLabel("当前：" + tierNames[tier] + " (" + tier + "/5)", card.transform, new Vector2(0.5f, 0.5f), new Vector2(0, -16), new Vector2(220, 36), 18);
                if (tier >= 5)
                {
                    MakeLabel("已达鸿蒙满阶", card.transform, new Vector2(0.5f, 0f), new Vector2(0, 52), new Vector2(200, 44), 18);
                }
                else
                {
                    int capturedSlot = i;
                    var btn = MakeButton("强化 · " + cost + "粹", card.transform, new Vector2(0.5f, 0f), new Vector2(0, 52), new Vector2(224, 54), () => DoForgeEnhance(capturedSlot), prof.forgeEssence < cost);
                    btn.interactable = prof.forgeEssence >= cost;
                }
            }
            MakeButton("关闭炼器台", bg.transform, new Vector2(0.5f, 0f), new Vector2(0, 48), new Vector2(240, 56), ClearModal, true);
            UnifiedInputController.FocusFirstSelectable(modalLayer);
        }

        private void DoForgeEnhance(int slotIndex)
        {
            if (loginState == null) return;
            StartCoroutine(api.EnhanceForge(new ForgeEnhanceRequestDto
            {
                playerId = loginState.profile.playerId,
                slotIndex = slotIndex
            }, (resp, err) =>
            {
                if (resp != null && resp.ok && resp.profile != null)
                {
                    loginState.profile = resp.profile;
                    SetBanner(resp.succeeded
                        ? ("炼器成功！" + (resp.pityTriggered ? "【保底触发】" : "") + "升至 " + resp.newTierName + " 阶（剩余灵粹 " + resp.essenceLeft + "）")
                        : ("灵粹温养未突破（永不掉级，保底 " + resp.forgePity + "/3，剩余灵粹 " + resp.essenceLeft + "）"));
                    ShowLobbyPage();
                    ShowForgeModal();
                }
                else
                {
                    SetBanner("炼器提示：" + err);
                    ShowForgeModal();
                }
            }));
        }

        private void LaunchRoomIntoBattle()
        {
            if (loginState == null || activeRoom == null || joiningBattleInFlight) return;
            if (activeRoom.status == "in_battle")
            {
                JoinActiveRoomBattle();
                return;
            }
            if (!string.IsNullOrEmpty(activeRoom.hostPlayerId) && activeRoom.hostPlayerId != loginState.profile.playerId)
            {
                SetBanner("已入队（房码 " + activeRoom.roomCode + "），房主点击【立即开战】后全队自动进入战斗");
                ShowLobbyPage();
                return;
            }
            joiningBattleInFlight = true;
            StartCoroutine(api.StartRoom(new StartRoomRequestDto
            {
                playerId = loginState.profile.playerId,
                roomId = activeRoom.roomId
            }, (resp, err) =>
            {
                joiningBattleInFlight = false;
                if (resp == null || !resp.ok || resp.playerGrants == null)
                {
                    SetBanner("拉起多人战斗服失败（请确认 yifuzhenwanyao-battle-server :18082 已启动）：" + err);
                    ShowLobbyPage();
                    return;
                }
                PlayerBattleGrantDto myGrant = null;
                for (int i = 0; i < resp.playerGrants.Length; i++)
                {
                    if (resp.playerGrants[i].playerId == loginState.profile.playerId)
                    {
                        myGrant = resp.playerGrants[i];
                        break;
                    }
                }
                if (myGrant == null)
                {
                    SetBanner("未找到当前玩家战斗入场票据");
                    ShowLobbyPage();
                    return;
                }
                EnterBattleScene(myGrant.battleWsUrl);
            }));
        }

        private void JoinActiveRoomBattle()
        {
            if (loginState == null || activeRoom == null || inBattle || joiningBattleInFlight) return;
            joiningBattleInFlight = true;
            StartCoroutine(api.GetReconnectTicket(new ReconnectTicketRequestDto
            {
                playerId = loginState.profile.playerId,
                roomId = activeRoom.roomId
            }, (resp, err) =>
            {
                joiningBattleInFlight = false;
                if (inBattle) return;
                if (resp != null && resp.ok && !string.IsNullOrEmpty(resp.battleWsUrl))
                {
                    EnterBattleScene(resp.battleWsUrl);
                }
                else
                {
                    SetBanner("进入队伍战斗失败：" + err);
                    if (onLobbyPage) ShowLobbyPage();
                }
            }));
        }

        private void OpenShopPage()
        {
            OpenShopWithCategory(shopCategoryFilter);
        }

        private void OpenShopWithCategory(string category)
        {
            if (loginState == null) return;
            shopCategoryFilter = string.IsNullOrEmpty(category) ? "all" : category;
            shopPageIndex = 0;
            StartCoroutine(api.GetShopCatalog(loginState.profile.playerId, (resp, err) =>
            {
                if (resp == null || !resp.ok)
                {
                    SetBanner("商城加载失败：" + err);
                    ShowLobbyPage();
                    return;
                }
                shopState = resp;
                RenderShopPage();
            }));
        }

        private static bool MatchesShopCategory(CatalogItemDto item, string filter)
        {
            if (string.IsNullOrEmpty(filter) || filter == "all") return true;
            if (filter == "pass_card") return item.category == "travel_pass" || item.category == "perm_ad_free_card" || item.category == "light_card" || item.category == "convenience";
            if (filter == "vfx_skin") return item.category == "vfx_skin";
            if (filter == "hero_skin") return item.category == "hero_skin";
            if (filter == "social") return item.category == "pet_skin" || item.category == "taunt_banner" || item.category == "room_theme" || item.category == "bundle" || item.category == "dlc_pack" || item.category == "emote_pack" || item.category == "banner" || item.category == "mvp_pose" || item.category == "avatar_frame" || item.category == "formation_skin" || item.category == "card_frame" || item.category == "damage_style" || item.category == "settlement_seal" || item.category == "celebration";
            return true;
        }

        private bool IsItemCurrentlyEquipped(CatalogItemDto item)
        {
            if (item == null || loginState == null || loginState.profile == null) return false;
            var p = loginState.profile;
            switch (item.category)
            {
                case "hero_skin": return p.equippedSkinId == item.itemId;
                case "vfx_skin": return p.equippedVfxId == item.itemId;
                case "pet_skin": return p.equippedPetId == item.itemId;
                case "taunt_banner": return p.equippedTauntId == item.itemId;
                case "room_theme": return p.equippedRoomThemeId == item.itemId;
                case "formation_skin": return p.equippedFormationSkinId == item.itemId;
                case "card_frame": return p.equippedCardFrameId == item.itemId;
                case "damage_style": return p.equippedDamageStyleId == item.itemId;
                case "settlement_seal": return p.equippedSealId == item.itemId;
                default: return false;
            }
        }

        private bool HasActiveLightCard(out int daysLeft, out int weeklyTrialsLeft)
        {
            daysLeft = 0;
            weeklyTrialsLeft = 0;
            if (loginState == null || loginState.profile == null) return false;
            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (loginState.profile.lightCardExpiresAtUnix <= nowUnix) return false;
            daysLeft = Mathf.Max(1, (int)((loginState.profile.lightCardExpiresAtUnix - nowUnix + 86399) / 86400));
            weeklyTrialsLeft = Mathf.Max(0, 3 - loginState.profile.lightCardWeeklyTrialsUsed);
            return true;
        }

        private void EquipFreeStarterPet()
        {
            if (loginState == null) return;
            StartCoroutine(api.EquipItem(new EquipRequestDto
            {
                playerId = loginState.profile.playerId,
                heroId = selectedHeroId,
                itemId = "pet_fox_free"
            }, (resp, err) =>
            {
                if (resp != null && resp.ok && resp.profile != null)
                {
                    loginState.profile = resp.profile;
                    SetBanner("已切换回免费道伴【青云小灵狐】（全员免费，0 数值）");
                }
                else SetBanner("切换道伴失败：" + err);
                OpenShopPage();
            }));
        }

        private bool IsOwned(string itemId)
        {
            if (shopState == null || shopState.ownedItemIds == null) return false;
            for (int i = 0; i < shopState.ownedItemIds.Length; i++)
                if (shopState.ownedItemIds[i] == itemId) return true;
            return false;
        }

        private bool IsTrialUsed(string itemId)
        {
            if (loginState == null || loginState.profile == null || loginState.profile.trialUsedItemIds == null) return false;
            for (int i = 0; i < loginState.profile.trialUsedItemIds.Length; i++)
                if (loginState.profile.trialUsedItemIds[i] == itemId) return true;
            return false;
        }

        private bool IsTrialActive(string itemId, out int minsLeft)
        {
            minsLeft = 0;
            if (loginState == null || loginState.profile == null || loginState.profile.activeTrials == null) return false;
            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            for (int i = 0; i < loginState.profile.activeTrials.Length; i++)
            {
                var tr = loginState.profile.activeTrials[i];
                if (tr != null && tr.itemId == itemId && tr.expiresAtUnix > nowUnix)
                {
                    minsLeft = Mathf.Max(1, (int)((tr.expiresAtUnix - nowUnix + 59) / 60));
                    return true;
                }
            }
            return false;
        }

        private bool IsCosmeticActiveForSelf(string itemId, string category)
        {
            if (loginState == null || loginState.profile == null || string.IsNullOrEmpty(itemId)) return false;
            if (IsTrialActive(itemId, out _)) return true;
            var p = loginState.profile;
            switch (category)
            {
                case "formation_skin": return p.equippedFormationSkinId == itemId;
                case "card_frame": return p.equippedCardFrameId == itemId;
                case "damage_style": return p.equippedDamageStyleId == itemId;
                case "settlement_seal": return p.equippedSealId == itemId;
                default: return false;
            }
        }

        private RoomCelebrationDto FindClaimableCelebration(RoomViewDto room)
        {
            if (room == null || room.celebrations == null || loginState == null || loginState.profile == null) return null;
            string myId = loginState.profile.playerId;
            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            for (int i = 0; i < room.celebrations.Length; i++)
            {
                var c = room.celebrations[i];
                if (c == null || c.expiresAtUnix <= nowUnix) continue;
                bool claimed = false;
                if (c.claimedPlayerIds != null)
                {
                    for (int j = 0; j < c.claimedPlayerIds.Length; j++)
                        if (c.claimedPlayerIds[j] == myId) { claimed = true; break; }
                }
                if (!claimed) return c;
            }
            return null;
        }

        private void CastCelebrationInActiveRoom(string itemId)
        {
            if (loginState == null || activeRoom == null)
            {
                SetBanner("请先创建或加入开黑房间，再请全队燃放同乐礼炮/仙茶席");
                ShowLobbyPage();
                return;
            }
            int coinCost = itemId == "celebration_tea_feast" ? 180 : 90;
            int centsCost = itemId == "celebration_tea_feast" ? 600 : 300;
            bool payCoins = loginState.profile.festiveCoins >= coinCost;
            if (payCoins)
            {
                StartCoroutine(api.CastRoomCelebration(new RoomCelebrateRequestDto
                {
                    playerId = loginState.profile.playerId,
                    roomId = activeRoom.roomId,
                    itemId = itemId,
                    payWithCoins = true,
                    platformReceipt = ""
                }, (resp, err) =>
                {
                    if (resp != null && resp.ok)
                    {
                        if (resp.profile != null) loginState.profile = resp.profile;
                        if (resp.room != null) activeRoom = resp.room;
                        SetBanner(resp.message);
                    }
                    else SetBanner("庆典提示：" + err);
                    ShowLobbyPage();
                }));
                return;
            }
            platform.PurchaseProduct(itemId, centsCost, res =>
            {
                if (!res.success) return;
                string receipt = (res.receipt ?? "cel_rcpt") + "_" + DateTime.UtcNow.Ticks;
                StartCoroutine(api.CastRoomCelebration(new RoomCelebrateRequestDto
                {
                    playerId = loginState.profile.playerId,
                    roomId = activeRoom.roomId,
                    itemId = itemId,
                    payWithCoins = false,
                    platformReceipt = receipt
                }, (resp, err) =>
                {
                    if (resp != null && resp.ok)
                    {
                        if (resp.profile != null) loginState.profile = resp.profile;
                        if (resp.room != null) activeRoom = resp.room;
                        SetBanner(resp.message);
                    }
                    else SetBanner("庆典提示：" + err);
                    ShowLobbyPage();
                }));
            });
        }

        private void ClaimRoomCelebrationFromBar(string celebrationId)
        {
            if (loginState == null || activeRoom == null || string.IsNullOrEmpty(celebrationId)) return;
            StartCoroutine(api.ClaimRoomCelebration(new ClaimCelebrationRequestDto
            {
                playerId = loginState.profile.playerId,
                roomId = activeRoom.roomId,
                celebrationId = celebrationId
            }, (resp, err) =>
            {
                if (resp != null && resp.ok)
                {
                    if (resp.profile != null) loginState.profile = resp.profile;
                    SetBanner(resp.message);
                    RefreshActiveRoom();
                }
                else
                {
                    SetBanner("沾喜气提示：" + err);
                    ShowLobbyPage();
                }
            }));
        }

        private void StartItemTrial(CatalogItemDto item)
        {
            if (loginState == null || item == null) return;
            StartCoroutine(api.StartCosmeticTrial(new StartTrialRequestDto
            {
                playerId = loginState.profile.playerId,
                itemId = item.itemId
            }, (resp, err) =>
            {
                if (resp != null && resp.ok && resp.profile != null)
                {
                    loginState.profile = resp.profile;
                    SendFunnelEvent("cosmetic_free_trial_click", item.itemId);
                    SetBanner(resp.message);
                }
                else SetBanner("试穿提示：" + err);
                OpenShopPage();
            }));
        }

        private void ExtendItemTrialViaAd(CatalogItemDto item)
        {
            if (loginState == null || item == null) return;
            platform.ShowVoluntaryRewardedAd("shop_trial_extend",
                loginState.profile.hasPermanentAdFree,
                loginState.monetizationPolicy.rewardedAdSlotEnabled,
                adRes =>
                {
                    if (!adRes.rewarded)
                    {
                        SetBanner(adRes.message);
                        OpenShopPage();
                        return;
                    }
                    StartCoroutine(api.ClaimVoluntaryRewardedAd(new ClaimRewardedAdRequestDto
                    {
                        playerId = loginState.profile.playerId,
                        platformId = platform.PlatformId,
                        slotId = "shop_trial_extend",
                        targetItemId = item.itemId,
                        userInitiated = true
                    }, (resp, err) =>
                    {
                        if (resp != null && resp.ok)
                        {
                            if (resp.profile != null) loginState.profile = resp.profile;
                            SendFunnelEvent("ad_trial_extend_click", item.itemId);
                            SetBanner(resp.message);
                        }
                        else SetBanner("续享试穿提示：" + err);
                        OpenShopPage();
                    }));
                });
        }

        private void RenderShopPage()
        {
            ResetPage(false);
            var panel = MakeImage("preserved-ui__panel_main", pageRoot, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1660, 960), true);
            MakeLabel("良心纯外观直购商城（严守 0 数值 / 0 抽卡 / 透明标价） · 招财灵币：" + shopState.festiveCoins,
                panel.transform, new Vector2(0.5f, 1f), new Vector2(0, -46), new Vector2(1180, 48), 24);
            MakeButton("返回大厅", panel.transform, new Vector2(0f, 1f), new Vector2(130, -46), new Vector2(180, 54), ShowLobbyPage);
            if (loginState != null && loginState.profile != null && ResolveValidPetId(loginState.profile.equippedPetId) != "pet_fox_free")
            {
                MakeButton("换回免费灵狐", panel.transform, new Vector2(1f, 1f), new Vector2(-142, -46), new Vector2(204, 50), EquipFreeStarterPet, true);
            }

            // 分类筛选页签（全部 / 特权与战令 / 满屏特效 / 英雄外观 / 灵宠共享与合集）
            string[] tabIds = { "all", "pass_card", "vfx_skin", "hero_skin", "social" };
            string[] tabNames = { "全部商品", "轻享与战令", "满屏特效", "五英雄外观", "灵宠共享与合集" };
            for (int t = 0; t < tabIds.Length; t++)
            {
                string capturedTab = tabIds[t];
                bool active = shopCategoryFilter == capturedTab;
                MakeButton(tabNames[t], panel.transform, new Vector2(0.5f, 1f), new Vector2((t - 2) * 238f, -104), new Vector2(220, 48), () =>
                {
                    shopCategoryFilter = capturedTab;
                    shopPageIndex = 0;
                    RenderShopPage();
                }, !active);
            }

            var filtered = new List<CatalogItemDto>();
            if (shopState.items != null)
            {
                for (int i = 0; i < shopState.items.Length; i++)
                {
                    var item = shopState.items[i];
                    if (!YifuMonetizationGuard.ValidateCatalogItem(item, out _)) continue;
                    if (!MatchesShopCategory(item, shopCategoryFilter)) continue;
                    filtered.Add(item);
                }
            }

            const int pageSize = 8;
            int totalPages = Mathf.Max(1, Mathf.CeilToInt(filtered.Count / (float)pageSize));
            shopPageIndex = Mathf.Clamp(shopPageIndex, 0, totalPages - 1);
            int startIdx = shopPageIndex * pageSize;

            for (int idx = 0; idx < pageSize && startIdx + idx < filtered.Count; idx++)
            {
                var item = filtered[startIdx + idx];
                int col = idx % 4;
                int row = idx / 4;
                var card = MakeImage("preserved-ui__card_paper", panel.transform, new Vector2(0.5f, 0.5f),
                    new Vector2((col - 1.5f) * 380f, (0.5f - row) * 348f - 46f), new Vector2(356, 330), true);

                if (!string.IsNullOrEmpty(item.previewSpriteId))
                {
                    MakeImage(item.previewSpriteId, card.transform, new Vector2(0.5f, 1f), new Vector2(0, -52), new Vector2(82, 82), false);
                }
                var titleLbl = MakeLabel(item.title, card.transform, new Vector2(0.5f, 1f), new Vector2(0, -114), new Vector2(326, 44), 18);
                titleLbl.resizeTextForBestFit = true;
                titleLbl.resizeTextMinSize = 13;
                titleLbl.resizeTextMaxSize = 18;
                var captured = item;
                bool isBundle = item.bundleItemIds != null && item.bundleItemIds.Length > 0;
                bool bundleDone = isBundle && (item.missingItemIds == null || item.missingItemIds.Length == 0) && item.ownedInBundleCount > 0;
                bool owned = !item.consumable && (IsOwned(item.itemId) || bundleDone);
                bool lightCardActive = HasActiveLightCard(out int lcDays, out int lcTrialsLeft);
                int trialMins = 0;
                bool trialActive = !owned && IsTrialActive(item.itemId, out trialMins);
                bool canTrial = !owned && item.supportsTrial && (!IsTrialUsed(item.itemId) || (lightCardActive && lcTrialsLeft > 0));
                string extraTag = "";
                if (item.category == "light_card" && lightCardActive)
                    extraTag = "\n[轻享生效·剩" + lcDays + "天·本周试穿剩" + lcTrialsLeft + "/3]";
                else if (isBundle && !bundleDone && item.ownedInBundleCount > 0)
                    extraTag = "\n[已抵扣" + item.ownedInBundleCount + "件·按缺口补齐]";
                else if (trialActive)
                    extraTag = "\n[实战试穿中·剩" + trialMins + "分]";
                var descLbl = MakeLabel(item.description + extraTag + "\n[战斗数值加成：0]", card.transform, new Vector2(0.5f, 0.5f), new Vector2(0, -24), new Vector2(318, 96), 14);
                descLbl.resizeTextForBestFit = true;
                descLbl.resizeTextMinSize = 11;
                descLbl.resizeTextMaxSize = 14;

                bool equippable = owned && (item.category == "hero_skin" || item.category == "vfx_skin" || item.category == "pet_skin" || item.category == "taunt_banner" || item.category == "room_theme" || item.category == "formation_skin" || item.category == "card_frame" || item.category == "damage_style" || item.category == "settlement_seal");
                bool canAdExtendTrial = !owned && item.supportsTrial && !canTrial && loginState != null &&
                    YifuMonetizationGuard.ShouldShowVoluntaryRewardEntry(
                        loginState.monetizationPolicy, platform.SupportsVoluntaryRewardedAds, loginState.profile.hasPermanentAdFree);
                if (item.category == "celebration")
                {
                    string celLabel = activeRoom != null ? "房内燃放" : "建房可放";
                    MakeButton(celLabel + " · ¥" + (item.priceCentsCny / 100f).ToString("0"), card.transform, new Vector2(0.5f, 0f), new Vector2(0, 38), new Vector2(260, 48), () => CastCelebrationInActiveRoom(captured.itemId));
                }
                else if (item.category == "light_card")
                {
                    string lcDaysText = item.itemId == "light_card_quarterly" ? "90天" : "30天";
                    string lcBtn = lightCardActive ? ("续费" + lcDaysText + " · ¥" + (item.priceCentsCny / 100f).ToString("0")) : ("¥" + (item.priceCentsCny / 100f).ToString("0") + " 开通" + lcDaysText);
                    MakeButton(lcBtn, card.transform, new Vector2(0.5f, 0f), new Vector2(-68, 38), new Vector2(180, 48), () => BuyCatalogItem(captured, false));
                }
                else if (equippable)
                {
                    string eqLabel = IsItemCurrentlyEquipped(captured) ? "当前装备中" : "已拥有 · 装备";
                    MakeButton(eqLabel, card.transform, new Vector2(0.5f, 0f), new Vector2(item.supportsGifting ? -68 : 0, 38), new Vector2(item.supportsGifting ? 174 : 254, 48), () => EquipCatalogItem(captured), IsItemCurrentlyEquipped(captured));
                }
                else if (owned)
                {
                    MakeLabel(bundleDone ? "套装已集齐" : "已永久拥有", card.transform, new Vector2(0.5f, 0f), new Vector2(item.supportsGifting ? -68 : 0, 38), new Vector2(174, 44), 18);
                }
                else
                {
                    int effCoins = item.effectivePriceCoins > 0 ? item.effectivePriceCoins : item.priceCoins;
                    int effCents = item.effectivePriceCentsCny > 0 ? item.effectivePriceCentsCny : item.priceCentsCny;
                    string prefix = (isBundle && item.ownedInBundleCount > 0) ? "补齐 " : "";
                    string priceText = effCoins > 0 ? (prefix + effCoins + "币/¥" + (effCents / 100f).ToString("0.##")) : (prefix + "¥" + (effCents / 100f).ToString("0.##") + " 直购");
                    bool payCoins = effCoins > 0 && shopState.festiveCoins >= effCoins;
                    bool splitRight = canTrial || canAdExtendTrial || item.supportsGifting;
                    MakeButton(priceText, card.transform, new Vector2(0.5f, 0f), new Vector2(splitRight ? -72 : 0, 38),
                        new Vector2(splitRight ? 176 : 254, 48), () => BuyCatalogItem(captured, payCoins));
                    if (canTrial)
                    {
                        string trLabel = IsTrialUsed(item.itemId) ? "轻享试穿" : "免费试穿";
                        MakeButton(trLabel, card.transform, new Vector2(0.5f, 0f), new Vector2(96, 38), new Vector2(128, 48), () => StartItemTrial(captured), true);
                    }
                    else if (canAdExtendTrial)
                    {
                        string adTrLabel = loginState.profile.hasPermanentAdFree ? "免广续试" : "观影续试";
                        MakeButton(adTrLabel, card.transform, new Vector2(0.5f, 0f), new Vector2(96, 38), new Vector2(128, 48), () => ExtendItemTrialViaAd(captured), true);
                    }
                }

                if (item.supportsGifting)
                {
                    if (canTrial || canAdExtendTrial)
                    {
                        MakeButton("赠好友", card.transform, new Vector2(1f, 1f), new Vector2(-58, -32), new Vector2(94, 36), () => ShowGiftModal(captured), true);
                    }
                    else
                    {
                        MakeButton("赠好友", card.transform, new Vector2(0.5f, 0f), new Vector2(98, 38), new Vector2(122, 48), () => ShowGiftModal(captured));
                    }
                }
            }

            if (totalPages > 1)
            {
                MakeButton("上一页", panel.transform, new Vector2(0.5f, 0f), new Vector2(-170, 34), new Vector2(150, 44), () => { shopPageIndex = Mathf.Max(0, shopPageIndex - 1); RenderShopPage(); }, true);
                MakeLabel("第 " + (shopPageIndex + 1) + " / " + totalPages + " 页（共 " + filtered.Count + " 项）", panel.transform, new Vector2(0.5f, 0f), new Vector2(0, 34), new Vector2(220, 40), 17);
                MakeButton("下一页", panel.transform, new Vector2(0.5f, 0f), new Vector2(170, 34), new Vector2(150, 44), () => { shopPageIndex = Mathf.Min(totalPages - 1, shopPageIndex + 1); RenderShopPage(); }, true);
            }
            UnifiedInputController.FocusFirstSelectable(pageRoot);
        }

        private void EquipCatalogItem(CatalogItemDto item)
        {
            if (loginState == null) return;
            StartCoroutine(api.EquipItem(new EquipRequestDto
            {
                playerId = loginState.profile.playerId,
                heroId = selectedHeroId,
                itemId = item.itemId
            }, (resp, err) =>
            {
                if (resp != null && resp.ok && resp.profile != null)
                {
                    loginState.profile = resp.profile;
                    SetBanner("已装备【" + item.title + "】（纯视觉，0 数值加成）");
                }
                else SetBanner("装备失败：" + err);
                OpenShopPage();
            }));
        }

        private void ShowGiftModal(CatalogItemDto item)
        {
            BeginModal("GiftModal", "gift", new Vector2(780, 360));
            var bg = MakeImage("preserved-ui__panel_main", modalLayer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(780, 360), true);
            MakeLabel("好友外观赠礼 · " + item.title + "（0 数值）", bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -56), new Vector2(700, 52), 24);
            var targetInput = MakeInputField("输入好友玩家 ID…", giftTargetPlayerId, bg.transform, new Vector2(0.5f, 0.5f), new Vector2(0, 12), new Vector2(540, 58));
            targetInput.onValueChanged.AddListener(v => giftTargetPlayerId = (v ?? "").Trim());
            MakeButton("确认赠送", bg.transform, new Vector2(0.5f, 0f), new Vector2(-130, 62), new Vector2(210, 58), () =>
            {
                if (string.IsNullOrEmpty(giftTargetPlayerId)) return;
                StartCoroutine(api.GiftCosmetic(new GiftRequestDto
                {
                    fromPlayerId = loginState.profile.playerId,
                    toPlayerId = giftTargetPlayerId,
                    itemId = item.itemId,
                    payWithCoins = item.priceCoins > 0 && loginState.profile.festiveCoins >= item.priceCoins
                }, (resp, err) =>
                {
                    ClearModal();
                    SetBanner((resp != null && resp.ok) ? ("已赠予好友【" + item.title + "】") : ("赠礼失败：" + err));
                    OpenShopPage();
                }));
            });
            MakeButton("取消", bg.transform, new Vector2(0.5f, 0f), new Vector2(130, 62), new Vector2(180, 58), ClearModal);
            UnifiedInputController.FocusFirstSelectable(modalLayer);
        }

        private void BuyCatalogItem(CatalogItemDto item, bool payWithCoins)
        {
            if (loginState == null) return;
            int effCoins = item.effectivePriceCoins > 0 ? item.effectivePriceCoins : item.priceCoins;
            int effCents = item.effectivePriceCentsCny > 0 ? item.effectivePriceCentsCny : item.priceCentsCny;
            if (payWithCoins)
            {
                StartCoroutine(api.Purchase(new PurchaseRequestDto
                {
                    playerId = loginState.profile.playerId,
                    itemId = item.itemId,
                    payWithCoins = true,
                    platformReceipt = "",
                    expectedPriceCoins = effCoins
                }, (resp, err) =>
                {
                    if (resp == null || !resp.ok)
                    {
                        SetBanner("购买失败：" + err);
                        OpenShopPage();
                        return;
                    }
                    loginState.profile = resp.profile;
                    SetBanner("已用灵币兑换【" + item.title + "】（0 战斗数值加成）");
                    OpenShopPage();
                }));
                return;
            }

            platform.PurchaseProduct(item.itemId, effCents, res =>
            {
                if (!res.success) return;
                string uniqueReceipt = (res.receipt ?? "rcpt") + "_" + DateTime.UtcNow.Ticks;
                StartCoroutine(api.VerifyPayment(new VerifyPaymentRequestDto
                {
                    playerId = loginState.profile.playerId,
                    platformId = platform.PlatformId,
                    itemId = item.itemId,
                    receiptId = uniqueReceipt,
                    amountCentsCny = effCents
                }, (resp, err) =>
                {
                    if (resp == null || !resp.ok)
                    {
                        SetBanner("订单校验失败：" + err);
                        OpenShopPage();
                        return;
                    }
                    loginState.profile = resp.profile;
                    SetBanner("订单已落账，已获得【" + item.title + "】（0 战斗数值加成）");
                    OpenShopPage();
                }));
            });
        }

        private void OpenTravelPassPage()
        {
            OpenTravelPassBook("");
        }

        private void OpenTravelPassBook(string passId)
        {
            if (loginState == null) return;
            StartCoroutine(api.GetTravelPass(loginState.profile.playerId, (resp, err) =>
            {
                if (resp == null || !resp.ok)
                {
                    SetBanner("通行证加载失败：" + err);
                    ShowLobbyPage();
                    return;
                }
                passState = resp;
                RenderTravelPassPage();
            }, passId));
        }

        private void SelectTravelPassBook(string passId)
        {
            if (loginState == null || string.IsNullOrEmpty(passId)) return;
            StartCoroutine(api.SelectTravelPass(new SelectPassRequestDto
            {
                playerId = loginState.profile.playerId,
                passId = passId
            }, (resp, err) =>
            {
                if (resp != null && resp.ok)
                {
                    passState = resp;
                    loginState.profile.activePassId = resp.activePassId;
                    loginState.profile.travelPassXp = resp.currentXp;
                    loginState.profile.travelPassUnlocked = resp.unlocked;
                    SetBanner("已切换当前在研手记：【" + resp.title + "】（永不过期，满级自动顺延）");
                    RenderTravelPassPage();
                }
                else
                {
                    SetBanner("切换手记失败：" + err);
                    OpenTravelPassPage();
                }
            }));
        }

        private void RenderTravelPassPage()
        {
            ResetPage(false);
            var panel = MakeImage("preserved-ui__panel_main", pageRoot, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1520, 880), true);
            string activeTag = passState.passId == passState.activePassId ? " · 在研中" : "";
            var passTitleLbl = MakeLabel(passState.title + activeTag + " · 经验：" + passState.currentXp + "/" + (passState.maxXp > 0 ? passState.maxXp : 920),
                panel.transform, new Vector2(0.5f, 1f), new Vector2(-36, -50), new Vector2(780, 50), 22);
            passTitleLbl.resizeTextForBestFit = true;
            passTitleLbl.resizeTextMinSize = 15;
            passTitleLbl.resizeTextMaxSize = 22;
            MakeButton("返回大厅", panel.transform, new Vector2(0f, 1f), new Vector2(130, -50), new Vector2(180, 54), ShowLobbyPage);

            if (!passState.unlocked)
            {
                string unlockPassId = string.IsNullOrEmpty(passState.passId) ? "travel_pass_spring_v1" : passState.passId;
                int unlockCents = passState.priceCentsCny > 0 ? passState.priceCentsCny : 1800;
                MakeButton("解锁本卷（¥" + (unlockCents / 100f).ToString("0") + " 永不过期）", panel.transform, new Vector2(1f, 1f), new Vector2(-180, -50), new Vector2(300, 54), () =>
                {
                    platform.PurchaseProduct(unlockPassId, unlockCents, res =>
                    {
                        if (!res.success) return;
                        string uniquePassRcpt = (res.receipt ?? "pass_rcpt") + "_" + unlockPassId + "_" + DateTime.UtcNow.Ticks;
                        StartCoroutine(api.Purchase(new PurchaseRequestDto
                        {
                            playerId = loginState.profile.playerId,
                            itemId = unlockPassId,
                            payWithCoins = false,
                            platformReceipt = uniquePassRcpt
                        }, (resp, err) =>
                        {
                            if (resp != null && resp.ok) loginState.profile = resp.profile;
                            SetBanner(string.IsNullOrEmpty(err) ? ("已永久解锁【" + passState.title + "】（永不过期）") : ("解锁失败：" + err));
                            OpenTravelPassBook(unlockPassId);
                        }));
                    });
                });
            }

            // 永不绝版书架切换条（多卷接力、自由切换在研卷、0 焦虑）
            if (passState.books != null && passState.books.Length > 0)
            {
                int bCount = Mathf.Min(passState.books.Length, 4);
                for (int b = 0; b < bCount; b++)
                {
                    var book = passState.books[b];
                    string capturedPassId = book.passId;
                    bool viewing = book.passId == passState.passId;
                    string shortName = "第" + (b + 1) + "卷";
                    if (b == 0) shortName = "第1卷·新春招财";
                    else if (b == 1) shortName = "第2卷·五岳仙锋";
                    else if (b == 2) shortName = "第3卷·群英赏灯";
                    else if (b == 3) shortName = "第4卷·十殿瑞兽";
                    string badge = book.active ? " [在研]" : "";
                    if (book.claimableCount > 0) badge += " 可领" + book.claimableCount;
                    MakeButton(shortName + badge, panel.transform, new Vector2(0.5f, 1f),
                        new Vector2((b - (bCount - 1) * 0.5f) * 352f, -108), new Vector2(332, 46),
                        () => SelectTravelPassBook(capturedPassId), !viewing);
                }
            }

            if (passState.tiers != null)
            {
                for (int i = 0; i < passState.tiers.Length; i++)
                {
                    var tier = passState.tiers[i];
                    var row = MakeImage("preserved-ui__list_row", panel.transform, new Vector2(0.5f, 1f),
                        new Vector2(0, -194 - i * 122), new Vector2(1360, 104), true);
                    MakeLabel("Lv." + tier.level + " (需 " + tier.requiredXp + " 经验)\n免费：" + tier.freeRewardTitle + "  |  典藏：" + tier.paidRewardTitle,
                        row.transform, new Vector2(0f, 0.5f), new Vector2(460, 0), new Vector2(860, 88), 20);
                    int lvl = tier.level;
                    bool reached = passState.currentXp >= tier.requiredXp;
                    bool freeDone = ContainsInt(passState.claimedFreeLevels, lvl);
                    bool paidDone = ContainsInt(passState.claimedPaidLevels, lvl);
                    string freeLabel = freeDone ? "已领取" : (reached ? "领免费" : "未达标");
                    string paidLabel = paidDone ? "已领取" : (!passState.unlocked ? "需解锁" : (reached ? "领典藏" : "未达标"));
                    var freeBtn = MakeButton(freeLabel, row.transform, new Vector2(1f, 0.5f), new Vector2(-280, 0), new Vector2(160, 58), () => ClaimPassLevel(lvl, false), freeDone || !reached);
                    freeBtn.interactable = reached && !freeDone;
                    var paidBtn = MakeButton(paidLabel, row.transform, new Vector2(1f, 0.5f), new Vector2(-100, 0), new Vector2(160, 58), () => ClaimPassLevel(lvl, true), paidDone || !passState.unlocked || !reached);
                    paidBtn.interactable = reached && passState.unlocked && !paidDone;
                }
            }
            UnifiedInputController.FocusFirstSelectable(pageRoot);
        }

        private void ClaimPassLevel(int level, bool paidTrack)
        {
            if (loginState == null) return;
            string pid = passState != null ? passState.passId : "";
            StartCoroutine(api.ClaimTravelPass(new ClaimPassRequestDto
            {
                playerId = loginState.profile.playerId,
                passId = pid,
                level = level,
                paidTrack = paidTrack
            }, (_, err) =>
            {
                SetBanner(string.IsNullOrEmpty(err) ? ("已领取游历手记 Lv." + level + " 奖励") : ("领取提示：" + err));
                OpenTravelPassBook(pid);
            }));
        }

        private void ClaimVoluntaryReward()
        {
            if (loginState == null) return;
            platform.ShowVoluntaryRewardedAd("lobby_voluntary_bag",
                loginState.profile.hasPermanentAdFree,
                loginState.monetizationPolicy.rewardedAdSlotEnabled,
                adRes =>
                {
                    if (!adRes.rewarded)
                    {
                        SetBanner(adRes.message);
                        ShowLobbyPage();
                        return;
                    }
                    StartCoroutine(api.ClaimVoluntaryRewardedAd(new ClaimRewardedAdRequestDto
                    {
                        playerId = loginState.profile.playerId,
                        platformId = platform.PlatformId,
                        slotId = "lobby_voluntary_bag",
                        userInitiated = true
                    }, (resp, err) =>
                    {
                        if (resp != null && resp.ok)
                        {
                            if (resp.profile != null) loginState.profile = resp.profile;
                            else loginState.profile.festiveCoins = resp.totalFestiveCoins;
                            SetBanner(resp.message);
                        }
                        else SetBanner("领取失败：" + err);
                        ShowLobbyPage();
                    }));
                });
        }

        private void EnterBattleScene(string wsUrl)
        {
            ResetPage(false);
            inBattle = true;
            currentBattleWsUrl = wsUrl;
            BuildBattleArenaWorld();

            var inputOverlay = MakeRect("TouchDragArea", pageRoot, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            inputOverlay.anchorMin = Vector2.zero;
            inputOverlay.anchorMax = Vector2.one;
            inputOverlay.offsetMin = Vector2.zero;
            inputOverlay.offsetMax = Vector2.zero;
            var hitImg = inputOverlay.gameObject.AddComponent<Image>();
            hitImg.color = Color.clear;
            hitImg.raycastTarget = true;
            dragInput = inputOverlay.gameObject.AddComponent<UnifiedInputController>();

            BuildBattleHud();
            PopulateStarterSkillPreview();

            wsClient.Connect(wsUrl);
        }

        private void BuildBattleArenaWorld()
        {
            battleWorld = new GameObject("YifuBattleWorld");
            var poolGo = new GameObject("EntityPools");
            poolGo.transform.SetParent(battleWorld.transform, false);
            poolGo.SetActive(false);
            poolRoot = poolGo.transform;

            // 1. 复用唯一 4 顶点 Quad Mesh 承载石板地面，防止长稳换场原生 Mesh 泄漏并兼容物理裁剪
            var quad = new GameObject("BattleGround", typeof(MeshFilter), typeof(MeshRenderer));
            quad.transform.SetParent(battleWorld.transform, false);
            quad.transform.position = new Vector3(0, 0, 5);
            quad.transform.localScale = new Vector3(220, 220, 1);
            if (groundQuadMesh == null)
            {
                groundQuadMesh = new Mesh { name = "YifuGroundQuad" };
                groundQuadMesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(-0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0) };
                groundQuadMesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
                groundQuadMesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            }
            quad.GetComponent<MeshFilter>().sharedMesh = groundQuadMesh;
            repeatedGround = quad.transform;
            if (groundMat == null)
            {
                var groundTex = ArtCatalog.Texture("env_battle_ground_01");
                groundMat = ArtCatalog.CreateGroundMaterial(groundTex, new Vector2(44, 44));
            }
            quad.GetComponent<MeshRenderer>().sharedMaterial = groundMat;

            // 2. 庭院中央太极八卦招财石阵与石灯笼柱（斗法模式进入后还会在 x=±70 镜像各生成一份）
            SpawnArenaLandmarks(0f, "Main");
        }

        private void SpawnArenaLandmarks(float centerX, string tag)
        {
            if (battleWorld == null) return;
            SpawnWorldSprite("ArenaCenterPlaza_" + tag, "env_battle_arena_center_plaza", new Vector3(centerX, 0f, 4.5f), 1.05f, -12000, Color.white);
            Vector2[] pillarCoords =
            {
                new Vector2(-6.2f, 4.4f), new Vector2(6.2f, 4.4f),
                new Vector2(-6.2f, -4.6f), new Vector2(6.2f, -4.6f),
                new Vector2(-13.5f, 0f), new Vector2(13.5f, 0f),
                new Vector2(0f, 13.5f), new Vector2(0f, -13.5f),
                new Vector2(-16f, 15f), new Vector2(16f, 15f),
                new Vector2(-16f, -15f), new Vector2(16f, -15f)
            };
            for (int i = 0; i < pillarCoords.Length; i++)
            {
                var pos = pillarCoords[i];
                float px = centerX + pos.x;
                SpawnWorldSprite("PillarShadow_" + tag + "_" + i, "soft_shadow", new Vector3(px, pos.y - 0.1f, 0.2f), 0.72f, -11000, new Color(0.28f, 0.22f, 0.14f, 0.36f));
                int order = -Mathf.RoundToInt(pos.y * 100f);
                SpawnWorldSprite("LanternPillar_" + tag + "_" + i, "env_battle_prop_lantern_pillar", new Vector3(px, pos.y, 0f), 0.30f, order, Color.white);
            }
        }

        private SpriteRenderer AcquireWorldSprite(string name, string spriteId, Vector3 pos, float scale, int sortingOrder, Color tint)
        {
            SpriteRenderer sr = null;
            while (spritePool.Count > 0 && sr == null) sr = spritePool.Pop();
            if (sr == null)
            {
                var go = new GameObject(name, typeof(SpriteRenderer));
                sr = go.GetComponent<SpriteRenderer>();
            }
            else
            {
                sr.name = name;
            }
            if (battleWorld != null && sr.transform.parent != battleWorld.transform)
                sr.transform.SetParent(battleWorld.transform, false);
            sr.transform.position = pos;
            sr.transform.localRotation = Quaternion.identity;
            sr.transform.localScale = Vector3.one * scale;
            ArtCatalog.ApplySprite(sr, spriteId);
            sr.color = tint;
            sr.sortingOrder = sortingOrder;
            sr.gameObject.SetActive(true);
            return sr;
        }

        private void ReleaseWorldSprite(SpriteRenderer sr)
        {
            if (sr == null) return;
            sr.gameObject.SetActive(false);
            if (poolRoot != null) sr.transform.SetParent(poolRoot, false);
            spritePool.Push(sr);
        }

        private SpriteRenderer SpawnWorldSprite(string name, string spriteId, Vector3 pos, float scale, int sortingOrder, Color tint)
        {
            return AcquireWorldSprite(name, spriteId, pos, scale, sortingOrder, tint);
        }

        private void BuildBattleHud()
        {
            // 0. 池化飘血伤害跳字层 + 受击红边柔闪层（位于 HUD 卡片下方，绝不遮挡按钮）
            damagePopupRoot = MakeRect("DamagePopupRoot", pageRoot, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            damagePopupRoot.anchorMin = Vector2.zero;
            damagePopupRoot.anchorMax = Vector2.one;
            damagePopupRoot.offsetMin = Vector2.zero;
            damagePopupRoot.offsetMax = Vector2.zero;

            var vigRect = MakeRect("HurtVignetteOverlay", pageRoot, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            vigRect.anchorMin = Vector2.zero;
            vigRect.anchorMax = Vector2.one;
            vigRect.offsetMin = Vector2.zero;
            vigRect.offsetMax = Vector2.zero;
            hurtVignetteImage = vigRect.gameObject.AddComponent<Image>();
            hurtVignetteImage.color = new Color(0.86f, 0.12f, 0.10f, 0f);
            hurtVignetteImage.raycastTarget = false;

            // A. 左上：道家角色气血 / 修为经验状态卡（对齐 survival_hud_normal 视觉规范，文字与进度条分层清晰）
            var statusCard = MakeImage("preserved-ui__panel_main", pageRoot, new Vector2(0f, 1f), new Vector2(248, -100), new Vector2(468, 168), true);
            var ring = MakeImage("preserved-ui__portrait_ring", statusCard.transform, new Vector2(0f, 0.5f), new Vector2(68, 0), new Vector2(106, 106), false);
            var heroRow = ArtCatalog.Actor(selectedHeroId);
            battleHeroPortrait = MakeImage(heroRow.staticArt, ring.transform, new Vector2(0.5f, 0.5f), new Vector2(0, 2), new Vector2(84, 84), false);
            MakeImage("preserved-ui__badge_taiji", ring.transform, new Vector2(1f, 0f), new Vector2(-10, 10), new Vector2(36, 36), false);

            battleHeroNameText = MakeLabel(heroRow.name + " · Lv.1", statusCard.transform, new Vector2(0f, 1f), new Vector2(288, -28), new Vector2(316, 30), 21);
            battleHeroNameText.alignment = TextAnchor.MiddleLeft;

            // 气血数值与实心血条（高度留足 28px 以兼容 NotoSansCJKsc 行高）
            battleHpText = MakeLabel("气血 120 / 120", statusCard.transform, new Vector2(0f, 1f), new Vector2(288, -56), new Vector2(316, 28), 16);
            battleHpText.alignment = TextAnchor.MiddleLeft;
            var hpTrack = MakeBarTrack(statusCard.transform, new Vector2(0f, 1f), new Vector2(288, -82), new Vector2(316, 18), new Color(0.14f, 0.25f, 0.21f, 0.90f));
            battleHpFill = MakeProgressFill(hpTrack, new Color(0.82f, 0.30f, 0.23f, 0.98f));

            // 团队修为数值与经验条
            battleXpText = MakeLabel("修为 0 / 60", statusCard.transform, new Vector2(0f, 1f), new Vector2(288, -108), new Vector2(316, 28), 16);
            battleXpText.alignment = TextAnchor.MiddleLeft;
            var xpTrack = MakeBarTrack(statusCard.transform, new Vector2(0f, 1f), new Vector2(288, -134), new Vector2(316, 14), new Color(0.14f, 0.25f, 0.21f, 0.85f));
            battleXpFill = MakeProgressFill(xpTrack, new Color(0.24f, 0.68f, 0.48f, 0.98f));
            battleXpFill.fillAmount = 0f;

            // A2. 左侧边栏竖排局内法宝 4 槽（贴左距仅 73px；支持点击用本局临时灵币升品 凡→灵→宝→仙→鸿蒙，永不掉级）
            string[] relicSlotNames = { "头冠", "道袍", "佩玉", "法器" };
            for (int i = 0; i < 4; i++)
            {
                int slotIdx = i;
                var tile = MakeImage("preserved-ui__item_slot_tile", pageRoot, new Vector2(0f, 1f), new Vector2(48, -220 - i * 76), new Vector2(56, 56), true);
                tile.raycastTarget = true;
                var slotBtn = tile.gameObject.AddComponent<Button>();
                slotBtn.targetGraphic = tile;
                slotBtn.onClick.AddListener(() => RequestInRunRelicForge(slotIdx));
                var icon = MakeImage("preserved-ui__badge_taiji", tile.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(38, 38), false);
                icon.enabled = false;
                relicIcons.Add(icon);
                var slotLbl = MakeLabel(relicSlotNames[i], tile.transform, new Vector2(0.5f, 0f), new Vector2(0, -12), new Vector2(78, 22), 12);
                slotLbl.color = new Color(0.16f, 0.24f, 0.18f);
                relicSlotLabels.Add(slotLbl);
            }

            // B. 顶部居中：波次 / 时间 / 击破 / 灵币横幅 + 奇遇/队友副提示
            var wavePill = MakeImage("preserved-ui__panel_main", pageRoot, new Vector2(0.5f, 1f), new Vector2(0, -52), new Vector2(560, 74), true);
            battleWaveText = MakeLabel("第 1 波 · 00:00 · 击破 0 · 灵币 0", wavePill.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520, 46), 22);

            battleSquadStatusText = MakeLabel("", pageRoot, new Vector2(0.5f, 1f), new Vector2(0, -108), new Vector2(560, 30), 17);
            battleSquadStatusText.resizeTextForBestFit = true;
            battleSquadStatusText.resizeTextMinSize = 13;
            battleSquadStatusText.resizeTextMaxSize = 17;
            battleThemeBannerText = MakeLabel("", pageRoot, new Vector2(0.5f, 1f), new Vector2(0, -138), new Vector2(560, 28), 16);
            battleThemeBannerText.resizeTextForBestFit = true;
            battleThemeBannerText.resizeTextMinSize = 12;
            battleThemeBannerText.resizeTextMaxSize = 16;

            // C. 右上：断线重连 & 随时撤离结算 + 局内快捷音效静音/减震开关
            MakeButton("断线重连", pageRoot, new Vector2(1f, 1f), new Vector2(-380, -54), new Vector2(188, 62), ReconnectBattle, true);
            MakeButton("撤离结算", pageRoot, new Vector2(1f, 1f), new Vector2(-148, -54), new Vector2(252, 68), () =>
            {
                wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "extract_now", seq = ++inputSeq }));
            }, false);
            var audioBtn = MakeButton(audioManager != null && audioManager.Muted ? "音效：静" : "音效：开", pageRoot, new Vector2(1f, 1f), new Vector2(-382, -116), new Vector2(184, 48), ToggleHudMute, true);
            hudAudioBtnText = audioBtn.GetComponentInChildren<Text>();
            var shakeBtn = MakeButton(reduceShake ? "震屏：柔" : "震屏：开", pageRoot, new Vector2(1f, 1f), new Vector2(-184, -116), new Vector2(184, 48), ToggleHudReduceShake, true);
            hudShakeBtnText = shakeBtn.GetComponentInChildren<Text>();

            // D. 左下：太极虚拟摇杆视觉指示（实时响应 WASD / 鼠标触控拖动）
            var joyRing = MakeImage("preserved-ui__portrait_ring", pageRoot, new Vector2(0f, 0f), new Vector2(118, 122), new Vector2(154, 154), false);
            joyRing.color = new Color(1f, 1f, 1f, 0.88f);
            var thumb = MakeImage("preserved-ui__badge_taiji", joyRing.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(74, 74), false);
            joystickThumb = thumb.rectTransform;
            var joyHint = MakeLabel("WASD / 拖动移动", pageRoot, new Vector2(0f, 0f), new Vector2(118, 28), new Vector2(210, 30), 18);
            joyHint.color = new Color(0.16f, 0.24f, 0.18f);

            // E. 右下：道法技能栏（1 个可点击/空格施放的本命符法大招 + 4 个自动施放道法槽 + 6 个被动心法徽章）
            var skillDock = MakeRect("BattleSkillDock", pageRoot, new Vector2(1f, 0f), new Vector2(-318, 114), new Vector2(604, 210));

            // 联机快捷表情 + 一键「放置挂机」护道开关（仅 PvE 生效，随时手动接管）
            MakeButton("发元宝表情", skillDock, new Vector2(1f, 1f), new Vector2(-92, 18), new Vector2(184, 52), () =>
            {
                wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "emote", seq = ++inputSeq, emoteId = "emote_spring_lantern" }));
            }, true);
            var idleBtn = MakeButton("放置挂机：关", skillDock, new Vector2(1f, 1f), new Vector2(-286, 18), new Vector2(184, 52), ToggleAutoIdleBattle, true);
            autoIdleBtnText = idleBtn.GetComponentInChildren<Text>();

            // 被动心法小图标行（位于武器技能槽上方）
            for (int i = 0; i < 6; i++)
            {
                var pSlot = CreateSkillSlotUi(skillDock, "PassiveSlot_" + i, new Vector2(-190 + i * 64, 54), new Vector2(54, 54), false, true, null);
                pSlot.root.SetActive(false);
                passiveSlots.Add(pSlot);
            }

            // 4 个自动道法技能槽
            for (int i = 0; i < 4; i++)
            {
                var wSlot = CreateSkillSlotUi(skillDock, "WeaponSlot_" + i, new Vector2(-208 + i * 108, -34), new Vector2(96, 96), false, false, null);
                weaponSlots.Add(wSlot);
            }

            // 最右侧：本命符法大招（点击或按空格/J 立即施放八方镇妖符）
            ultimateSlot = CreateSkillSlotUi(skillDock, "UltimateSlot", new Vector2(238, -28), new Vector2(112, 112), true, false, TriggerUltimateSkill);
        }

        private Transform MakeBarTrack(Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Color bgColor)
        {
            var r = MakeRect("BarTrack", parent, anchor, pos, size);
            var img = r.gameObject.AddComponent<Image>();
            try { img.sprite = ArtCatalog.Sprite("flash_white"); } catch { }
            img.color = bgColor;
            img.raycastTarget = false;
            return r;
        }

        private Image MakeProgressFill(Transform trackParent, Color tint)
        {
            var r = MakeRect("Fill", trackParent, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            r.anchorMin = new Vector2(0.01f, 0.12f);
            r.anchorMax = new Vector2(0.99f, 0.88f);
            r.offsetMin = Vector2.zero;
            r.offsetMax = Vector2.zero;
            var img = r.gameObject.AddComponent<Image>();
            try { img.sprite = ArtCatalog.Sprite("flash_white"); } catch { }
            img.color = tint;
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillOrigin = (int)Image.OriginHorizontal.Left;
            img.fillAmount = 1f;
            img.raycastTarget = false;
            return img;
        }

        private SkillSlotUi CreateSkillSlotUi(Transform parent, string name, Vector2 pos, Vector2 size, bool isUltimate, bool isPassive, UnityEngine.Events.UnityAction onClick)
        {
            var root = MakeRect(name, parent, new Vector2(0.5f, 0.5f), pos, size);
            var bg = MakeImage(isUltimate ? "preserved-ui__card_selected" : "preserved-ui__item_slot_tile", root, new Vector2(0.5f, 0.5f), Vector2.zero, size, true);
            if (onClick != null)
            {
                bg.raycastTarget = true;
                var btn = bg.gameObject.AddComponent<Button>();
                btn.targetGraphic = bg;
                btn.onClick.AddListener(onClick);
            }

            var iconSize = isPassive ? size * 0.72f : size * 0.70f;
            var icon = MakeImage("abilities__icon_sword", root, new Vector2(0.5f, 0.5f), new Vector2(0, isPassive ? 0 : 2), iconSize, false);
            icon.enabled = false;

            var maskRect = MakeRect("CooldownMask", root, new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(10, 10));
            var cdMask = maskRect.gameObject.AddComponent<Image>();
            try { cdMask.sprite = ArtCatalog.Sprite("preserved-ui__cooldown_mask"); } catch { }
            cdMask.color = new Color(0.07f, 0.14f, 0.12f, 0.68f);
            cdMask.type = Image.Type.Filled;
            cdMask.fillMethod = Image.FillMethod.Vertical;
            cdMask.fillOrigin = (int)Image.OriginVertical.Bottom;
            cdMask.fillAmount = 0f;
            cdMask.raycastTarget = false;

            MakeImage("preserved-ui__item_slot_frame", root, new Vector2(0.5f, 0.5f), Vector2.zero, size, true);

            var lvlBg = MakeRect("LvlTag", root, new Vector2(1f, 1f), new Vector2(-24, -14), new Vector2(isPassive ? 38 : 48, 22));
            var lvlImg = lvlBg.gameObject.AddComponent<Image>();
            lvlImg.color = isUltimate ? new Color(0.78f, 0.24f, 0.16f, 0.92f) : new Color(0.11f, 0.34f, 0.25f, 0.90f);
            lvlImg.raycastTarget = false;
            var lvlTxt = MakeLabel(isUltimate ? "空格" : "", lvlBg, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(isPassive ? 38 : 48, 22), isPassive ? 12 : 13);
            lvlTxt.color = new Color(0.99f, 0.96f, 0.84f);

            Text nameTxt = null;
            if (!isPassive)
            {
                nameTxt = MakeLabel("待领悟", root, new Vector2(0.5f, 0f), new Vector2(0, -18), new Vector2(size.x + 18, 26), isUltimate ? 17 : 15);
                nameTxt.color = new Color(0.12f, 0.22f, 0.16f);
            }

            return new SkillSlotUi
            {
                root = root.gameObject,
                icon = icon,
                cdMask = cdMask,
                levelText = lvlTxt,
                nameText = nameTxt
            };
        }

        private void PopulateStarterSkillPreview()
        {
            string startIcon = "abilities__icon_sword";
            string startName = "飞剑诀";
            string ultName = "万剑镇妖符";
            if (selectedHeroId == "hero_lingyi") { startIcon = "abilities__icon_gourd"; startName = "青囊灵葫"; ultName = "回春甘露阵"; }
            else if (selectedHeroId == "hero_leixiu") { startIcon = "abilities__icon_thunder"; startName = "掌心雷"; ultName = "九霄天雷诀"; }
            else if (selectedHeroId == "hero_huofu") { startIcon = "abilities__ability_molotov"; startName = "三昧火符"; ultName = "赤焰招财阵"; }
            else if (selectedHeroId == "hero_jianxia") { startIcon = "abilities__ability_shuriken"; startName = "八卦旋镖"; ultName = "玉衡万刃阵"; }

            if (weaponSlots.Count > 0)
            {
                ApplySkillSlot(weaponSlots[0], startIcon, "Lv.1", startName, 0f, true);
                for (int i = 1; i < weaponSlots.Count; i++)
                    ApplySkillSlot(weaponSlots[i], null, "", "待领悟", 0f, false);
            }
            if (ultimateSlot != null)
            {
                ApplySkillSlot(ultimateSlot, startIcon, "空格", ultName, 0f, true);
            }
        }

        private void ApplySkillSlot(SkillSlotUi slot, string iconId, string badge, string label, float cdRatio, bool active)
        {
            if (slot == null) return;
            if (slot.icon != null)
            {
                if (active && !string.IsNullOrEmpty(iconId))
                {
                    try { slot.icon.sprite = ArtCatalog.Sprite(iconId); slot.icon.enabled = true; } catch { slot.icon.enabled = false; }
                }
                else
                {
                    slot.icon.enabled = false;
                }
            }
            if (slot.cdMask != null) slot.cdMask.fillAmount = active ? Mathf.Clamp01(cdRatio) : 0f;
            if (slot.levelText != null)
            {
                slot.levelText.text = badge ?? "";
                if (slot.levelText.transform.parent != null)
                    slot.levelText.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(badge));
            }
            if (slot.nameText != null) slot.nameText.text = label ?? "";
        }

        private void TriggerUltimateSkill()
        {
            if (!inBattle || wsClient == null || !wsClient.IsConnected) return;
            wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "cast_ultimate", seq = ++inputSeq }));
            AddCameraTrauma(0.45f);
            TriggerHitStop(0.035f);
        }

        private void ToggleHudMute()
        {
            if (audioManager == null) return;
            bool nextMuted = !audioManager.Muted;
            audioManager.SetVolumes(audioManager.MasterLinear, audioManager.SfxLinear, audioManager.UiLinear, nextMuted);
            if (hudAudioBtnText != null) hudAudioBtnText.text = nextMuted ? "音效：静" : "音效：开";
        }

        private void ToggleHudReduceShake()
        {
            reduceShake = !reduceShake;
            PlayerPrefs.SetInt("yifu_reduce_shake", reduceShake ? 1 : 0);
            PlayerPrefs.Save();
            if (hudShakeBtnText != null) hudShakeBtnText.text = reduceShake ? "震屏：柔" : "震屏：开";
            if (battleThemeBannerText != null)
            {
                battleThemeBannerText.text = reduceShake ? "已开启【柔震模式】：大幅减弱震屏并关闭顿帧" : "已恢复标准打击感震屏与顿帧";
                bannerOverrideUntil = Time.unscaledTime + 2.5f;
            }
        }

        private static bool HasValidSnapshot(BattleSnapshotDto s)
        {
            return s != null && (s.tick > 0 || s.wave > 0 || (s.players != null && s.players.Length > 0));
        }

        private static bool HasValidUpgradeOffer(UpgradeOfferViewDto o)
        {
            return o != null && o.offerId > 0 && o.choices != null && o.choices.Length > 0;
        }

        private static bool HasValidEmote(EmoteBroadcastViewDto e)
        {
            return e != null && !string.IsNullOrEmpty(e.emoteId);
        }

        private static bool HasValidSettlement(SettlementSummaryDto s)
        {
            return s != null && !string.IsNullOrEmpty(s.result);
        }

        private void ReconnectBattle()
        {
            if (loginState != null && activeRoom != null)
            {
                StartCoroutine(api.GetReconnectTicket(new ReconnectTicketRequestDto
                {
                    playerId = loginState.profile.playerId,
                    roomId = activeRoom.roomId
                }, (resp, err) =>
                {
                    if (resp != null && resp.ok && !string.IsNullOrEmpty(resp.battleWsUrl))
                    {
                        currentBattleWsUrl = resp.battleWsUrl;
                        wsClient.Connect(resp.battleWsUrl);
                    }
                    else if (!string.IsNullOrEmpty(currentBattleWsUrl))
                    {
                        wsClient.Connect(currentBattleWsUrl);
                    }
                }));
            }
            else if (!string.IsNullOrEmpty(currentBattleWsUrl))
            {
                wsClient.Connect(currentBattleWsUrl);
            }
        }

        private void HandleBattleMessage(string jsonText)
        {
            var env = JsonUtility.FromJson<BattleServerEnvelopeDto>(jsonText);
            if (env == null) return;
            if (!string.IsNullOrEmpty(env.reconnectToken)) reconnectToken = env.reconnectToken;

            switch (env.type)
            {
                case "welcome":
                case "snapshot":
                    if (HasValidSnapshot(env.snapshot))
                    {
                        latestSnapshot = env.snapshot;
                        SyncBattleWorld(env.snapshot);
                    }
                    if (HasValidUpgradeOffer(env.upgradeOffer))
                    {
                        if (pendingUpgrade == null || pendingUpgrade.offerId != env.upgradeOffer.offerId || modalLayer == null || activeModalKind != "upgrade")
                        {
                            pendingUpgrade = env.upgradeOffer;
                            ShowUpgradeModal(env.upgradeOffer);
                        }
                    }
                    break;
                case "upgrade_offer":
                    if (HasValidUpgradeOffer(env.upgradeOffer))
                    {
                        pendingUpgrade = env.upgradeOffer;
                        ShowUpgradeModal(env.upgradeOffer);
                    }
                    break;
                case "emote_broadcast":
                    if (HasValidEmote(env.emoteEvent) && battleThemeBannerText != null)
                    {
                        bool isBossCallout = !string.IsNullOrEmpty(env.emoteEvent.playerId) && env.emoteEvent.playerId.StartsWith("boss:");
                        bool isTauntBanner = !string.IsNullOrEmpty(env.emoteEvent.playerId) && env.emoteEvent.playerId.StartsWith("taunt:");
                        if (isTauntBanner)
                        {
                            battleThemeBannerText.text = "【财神送福】" + env.emoteEvent.nickname + "：" + env.emoteEvent.emoteId;
                            bannerOverrideUntil = Time.unscaledTime + 4.0f;
                            audioManager?.PlayTauntGong();
                            AddCameraTrauma(0.24f);
                        }
                        else
                        {
                            battleThemeBannerText.text = isBossCallout
                                ? env.emoteEvent.nickname + "：" + env.emoteEvent.emoteId
                                : env.emoteEvent.nickname + " 发送联机表情：" + env.emoteEvent.emoteId;
                            bannerOverrideUntil = Time.unscaledTime + (isBossCallout ? 2.6f : 3.5f);
                        }
                    }
                    break;
                case "settlement":
                    if (HasValidSettlement(env.settlement))
                    {
                        latestSettlement = env.settlement;
                        ShowSettlementModal(env.settlement);
                    }
                    break;
            }
        }

        private void SyncBattleWorld(BattleSnapshotDto snap)
        {
            if (battleWorld == null) return;

            BattlePlayerViewDto myPlayer = null;
            if (snap.players != null && snap.players.Length > 0)
            {
                myPlayer = snap.players[0];
                if (loginState != null && loginState.profile != null)
                {
                    for (int i = 0; i < snap.players.Length; i++)
                    {
                        if (snap.players[i].playerId == loginState.profile.playerId)
                        {
                            myPlayer = snap.players[i];
                            break;
                        }
                    }
                }
            }

            // 顶部居中：波次 / 时长 / 击破 / 招财灵币（演武/斗法/护卫招财炉/阴阳易势/万法同源各有专属显示）
            myTeam = myPlayer != null ? myPlayer.team : 0;
            bool pvp = IsPvpMode(snap.mode);
            if ((snap.mode == "doufa" || snap.mode == "polarity_doufa") && !doufaLandmarksBuilt)
            {
                doufaLandmarksBuilt = true;
                SpawnArenaLandmarks(-70f, "DoufaLeft");
                SpawnArenaLandmarks(70f, "DoufaRight");
            }
            if (snap.mode == "guard_furnace" && furnaceView == null && battleWorld != null)
            {
                furnaceView = SpawnWorldSprite("GuardFurnace", "original-base__chest_open", new Vector3(0f, 0f, 0f), 1.35f, 0, new Color(1f, 0.92f, 0.55f, 1f));
            }
            if (battleWaveText != null)
            {
                int sec = Mathf.Max(0, Mathf.FloorToInt(snap.elapsedSec));
                string mmss = MmSs(sec);
                int left = Mathf.Max(0, Mathf.CeilToInt(snap.timeLimitSec - snap.elapsedSec));
                int coins = myPlayer != null ? myPlayer.coinsCollected : 0;
                if (snap.phase == "waiting_opponent")
                    battleWaveText.text = ModeLabel(snap.mode) + " · 等待对手入场…";
                else if (snap.mode == "duel_1v1")
                    battleWaveText.text = "1v1 演武 · 剩余 " + MmSs(left) + " · 击倒对手即胜";
                else if (snap.mode == "doufa" || snap.mode == "polarity_doufa")
                {
                    string polTag = snap.mode == "polarity_doufa"
                        ? (snap.polarity == "yin" ? "[阴极·法+40% " : "[阳极·剑+40% ") + Mathf.CeilToInt(snap.polarityLeftSec) + "s] "
                        : "";
                    battleWaveText.text = polTag + "我方 " + TeamVal(snap.teamScores, myTeam, 0) + " : " + TeamVal(snap.teamScores, 1 - myTeam, 0) +
                        " 对方 · 灵气 " + TeamVal(snap.teamGauges, myTeam, 0) + "% · " + MmSs(left);
                }
                else if (snap.mode == "guard_furnace")
                    battleWaveText.text = "护卫招财炉 · 炉血 " + snap.furnaceHp + "/" + snap.furnaceMaxHp + " · 剩余 " + MmSs(left) + " · 灵币 " + coins;
                else if (snap.mode == "skill_clone")
                    battleWaveText.text = "万法同源 · 第 " + snap.wave + " 波 · " + mmss + " · 击破 " + snap.totalKills + " · 灵币 " + coins;
                else
                    battleWaveText.text = "第 " + snap.wave + " 波" + (snap.endlessMode ? " [无尽]" : "") +
                        "  ·  " + mmss + "  ·  击破 " + snap.totalKills + "  ·  灵币 " + coins;
            }
            int teamLevel = TeamVal(snap.teamLevels, myTeam, snap.teamLevel);
            if (lastTrackedTeamLevel >= 0 && teamLevel > lastTrackedTeamLevel) audioManager?.PlayLevelUp();
            lastTrackedTeamLevel = teamLevel;
            int teamXp = TeamVal(snap.teamXps, myTeam, snap.teamXp);
            int teamNextXp = TeamVal(snap.teamNextXps, myTeam, snap.nextLevelXp);

            // 左上：当前角色气血条 / 团队修为经验条 / 右下：实时道法技能栏
            if (myPlayer != null)
            {
                var hRow = ArtCatalog.Actor(myPlayer.heroId);
                if (battleHeroPortrait != null)
                {
                    try { battleHeroPortrait.sprite = ArtCatalog.Sprite(hRow.staticArt); } catch { }
                }
                if (battleHeroNameText != null)
                {
                    battleHeroNameText.text = hRow.name + " · Lv." + teamLevel;
                }
                float hpRatio = myPlayer.maxHp > 0 ? Mathf.Clamp01((float)myPlayer.hp / myPlayer.maxHp) : 0f;
                if (battleHpFill != null)
                {
                    battleHpFill.fillAmount = hpRatio;
                    battleHpFill.color = hpRatio < 0.3f
                        ? new Color(0.92f, 0.20f, 0.16f, 0.96f)
                        : new Color(0.84f, 0.30f, 0.24f, 0.95f);
                }
                if (battleHpText != null)
                {
                    battleHpText.text = myPlayer.downed
                        ? ("气血 0 / " + myPlayer.maxHp + "（待互救）")
                        : ("气血 " + myPlayer.hp + " / " + myPlayer.maxHp);
                }
                float xpRatio = teamNextXp > 0 ? Mathf.Clamp01((float)teamXp / teamNextXp) : 0f;
                if (battleXpFill != null) battleXpFill.fillAmount = xpRatio;
                if (battleXpText != null) battleXpText.text = "修为 " + teamXp + " / " + teamNextXp;

                UpdateSkillBarFromPlayer(myPlayer);
                SyncRelicHud(myPlayer);
                if (lastTrackedMyCoins >= 0 && myPlayer.coinsCollected > lastTrackedMyCoins)
                    audioManager?.PlayCoin();
                lastTrackedMyCoins = myPlayer.coinsCollected;
            }

            // 共享春节/仙茶庭院主题视觉氛围（0 数值加成）：任一队友拥有或试穿时在两侧点亮道家灯笼与流苏
            if ((snap.roomThemeId == "theme_spring_golden_courtyard" || snap.roomThemeId == "theme_immortal_tea_pavilion") && springLanternDecorRoot == null)
            {
                springLanternDecorRoot = new GameObject("SharedSpringThemeDecor", typeof(RectTransform));
                var rt = springLanternDecorRoot.GetComponent<RectTransform>();
                rt.SetParent(pageRoot, false);
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                MakeImage("preserved-ui__lantern", rt, new Vector2(0f, 1f), new Vector2(54, -210), new Vector2(82, 114), false);
                MakeImage("preserved-ui__lantern", rt, new Vector2(1f, 1f), new Vector2(-54, -210), new Vector2(82, 114), false);
                MakeImage("preserved-ui__tassel", rt, new Vector2(0f, 1f), new Vector2(54, -300), new Vector2(40, 78), false);
                MakeImage("preserved-ui__tassel", rt, new Vector2(1f, 1f), new Vector2(-54, -300), new Vector2(40, 78), false);
            }
            if (battleThemeBannerText != null && Time.unscaledTime >= bannerOverrideUntil)
            {
                string formInfo = !string.IsNullOrEmpty(snap.formationTitle) ? ("阵法：" + snap.formationTitle) : "";
                string weekInfo = !string.IsNullOrEmpty(snap.weeklyAffixTitle) && !pvp ? (" · " + snap.weeklyAffixTitle) : "";
                string fairInfo = snap.useFreePreset ? " · 公平预设(0养成差)" : "";
                string daoxinInfo = myPlayer != null && myPlayer.daoxinStacks > 0 ? (" · 道心×" + myPlayer.daoxinStacks) : "";
                if (!string.IsNullOrEmpty(snap.sharedByPlayerId))
                    battleThemeBannerText.text = formInfo + weekInfo + fairInfo + daoxinInfo + " · 共享节日氛围(0数值)";
                else if (!string.IsNullOrEmpty(formInfo))
                    battleThemeBannerText.text = formInfo + weekInfo + fairInfo + daoxinInfo + " · 点左侧法宝槽可灵币升品";
            }

            // 1. 同步 1~5 名玩家真实 ArtActor + 道伴灵宠跟随 + 脚底柔影 + 倒地互救圈
            var squadSummary = "";
            reusableSeenString.Clear();
            if (snap.players != null)
            {
                for (int i = 0; i < snap.players.Length; i++)
                {
                    var p = snap.players[i];
                    reusableSeenString.Add(p.playerId);
                    if (!playerActors.TryGetValue(p.playerId, out var actor))
                    {
                        actor = AcquireArtActor(p.heroId, new Vector2(p.x, p.y), 1f);
                        AttachGroundShadow(actor, 0.55f);
                        playerActors[p.playerId] = actor;
                    }
                    actor.transform.position = new Vector3(p.x, p.y, 0);
                    actor.walking = p.moving && !p.downed;
                    var sr = actor.GetComponent<SpriteRenderer>();
                    if (sr != null)
                    {
                        sr.flipX = p.facingLeft;
                    }
                    Color teamTint = pvp && p.team != myTeam ? new Color(1f, 0.70f, 0.70f, 1f) : Color.white;
                    actor.SetTint(p.downed ? new Color(1f, 0.55f, 0.55f, 0.72f) : teamTint);

                    // 同步全员可见的道伴灵宠（免费青云小灵狐 / 招财金蟾崽 / 醒狮年兽崽 / 丹炉小玉兔，0 数值纯陪伴）
                    string petId = ResolveValidPetId(p.equippedPetId);
                    Vector2 petGoal = new Vector2(p.x + (p.facingLeft ? 1.05f : -1.05f), p.y - 0.22f);
                    if (!playerPets.TryGetValue(p.playerId, out var petActor) || petActor == null ||
                        !playerPetIds.TryGetValue(p.playerId, out var oldPetId) || oldPetId != petId)
                    {
                        if (petActor != null && playerPetIds.TryGetValue(p.playerId, out var prevPet))
                            ReleaseArtActor(prevPet, petActor);
                        petActor = AcquireArtActor(petId, petGoal, 1.45f);
                        AttachGroundShadow(petActor, 0.28f);
                        playerPets[p.playerId] = petActor;
                        playerPetIds[p.playerId] = petId;
                    }
                    playerPetTargetPos[p.playerId] = petGoal;
                    playerPetFacingLeft[p.playerId] = p.facingLeft;
                    petActor.SetTint(p.downed ? new Color(1f, 0.72f, 0.72f, 0.75f) : Color.white);

                    bool isAlly = !pvp || p.team == myTeam;
                    if (p.downed && isAlly)
                    {
                        if (!reviveRings.TryGetValue(p.playerId, out var ring))
                        {
                            ring = SpawnWorldSprite("ReviveRing_" + p.playerId, "fx_gravity_well", new Vector3(p.x, p.y, 0), 1.4f, -9000, new Color(0.35f, 0.95f, 0.55f, 0.65f));
                            reviveRings[p.playerId] = ring;
                        }
                        ring.transform.position = new Vector3(p.x, p.y, 0);
                        squadSummary += p.nickname + "[倒地·靠近复活 " + Mathf.RoundToInt(p.reviveProgress * 100f) + "%]  ";
                    }
                    else
                    {
                        if (reviveRings.TryGetValue(p.playerId, out var ring))
                        {
                            ReleaseWorldSprite(ring);
                            reviveRings.Remove(p.playerId);
                        }
                        if (snap.players.Length > 1 && ((snap.mode != "doufa" && snap.mode != "polarity_doufa") || isAlly))
                        {
                            string tag = pvp ? (isAlly ? "[我方]" : "[敌方]") : "";
                            squadSummary += tag + p.nickname + " HP:" + p.hp + "/" + p.maxHp + "  ";
                        }
                    }

                    if (myPlayer != null && p.playerId == myPlayer.playerId)
                    {
                        if (lastTrackedMyHp > 0 && p.hp < lastTrackedMyHp)
                        {
                            AddCameraTrauma(p.hp <= 0 ? 0.65f : 0.30f);
                            TriggerHurtVignette();
                            actor.TriggerHitFlash(new Color(1f, 0.32f, 0.28f, 1f), 0.11f, 0.16f);
                            audioManager?.PlayHurt();
                        }
                        lastTrackedMyHp = p.hp;
                        Vector3 nextTarget = new Vector3(p.x, p.y, -10f);
                        if (!cameraTargetReady)
                        {
                            cameraFollowPos = nextTarget;
                            mainCam.transform.position = nextTarget;
                            cameraTargetReady = true;
                        }
                        cameraTargetPos = nextTarget;
                        if (repeatedGround != null)
                            repeatedGround.position = new Vector3(Mathf.Floor(p.x / 5f) * 5f, Mathf.Floor(p.y / 5f) * 5f, 5);
                        // 局内脚底八卦金光瑞纹（零改战斗服同步代码、纯视觉 0 数值）
                        if (IsCosmeticActiveForSelf("formation_skin_bagua_gold", "formation_skin"))
                        {
                            if (myFormationHalo == null)
                            {
                                myFormationHalo = SpawnWorldSprite("MyFormationHalo", "preserved-ui__badge_compass",
                                    new Vector3(p.x, p.y - 0.16f, 0f), 1.35f, -9450, new Color(1f, 0.84f, 0.34f, 0.52f));
                            }
                            myFormationHalo.transform.position = new Vector3(p.x, p.y - 0.16f, 0f);
                            myFormationHalo.transform.rotation = Quaternion.Euler(0f, 0f, Time.unscaledTime * 28f);
                        }
                        else if (myFormationHalo != null)
                        {
                            ReleaseWorldSprite(myFormationHalo);
                            myFormationHalo = null;
                        }
                    }
                }
            }
            reusableStaleString.Clear();
            foreach (var kv in playerPets) if (!reusableSeenString.Contains(kv.Key)) reusableStaleString.Add(kv.Key);
            for (int i = 0; i < reusableStaleString.Count; i++)
            {
                string pid = reusableStaleString[i];
                string oldPid = playerPetIds.TryGetValue(pid, out var pp) ? pp : "pet_fox_free";
                ReleaseArtActor(oldPid, playerPets[pid]);
                playerPets.Remove(pid);
                playerPetIds.Remove(pid);
                playerPetTargetPos.Remove(pid);
                playerPetFacingLeft.Remove(pid);
            }

            // 2. 同步联机奇遇祭坛（Co-op Shrines）
            reusableSeenString.Clear();
            if (snap.shrines != null)
            {
                for (int i = 0; i < snap.shrines.Length; i++)
                {
                    var sh = snap.shrines[i];
                    reusableSeenString.Add(sh.shrineId);
                    if (!shrineViews.TryGetValue(sh.shrineId, out var sr))
                    {
                        sr = SpawnWorldSprite("Shrine_" + sh.shrineId, "fx_gravity_well", new Vector3(sh.x, sh.y, 0), 1.25f, -8900, new Color(0.95f, 0.72f, 0.25f, 0.85f));
                        shrineViews[sh.shrineId] = sr;
                    }
                    ArtCatalog.ApplySprite(sr, sh.completed ? "original-base__chest_open" : "fx_gravity_well");
                    sr.color = sh.completed ? new Color(1f, 0.92f, 0.55f, 0.95f) : new Color(0.95f, 0.72f, 0.25f, 0.88f);
                    sr.transform.position = new Vector3(sh.x, sh.y, 0);
                    if (!sh.completed)
                    {
                        squadSummary += (squadSummary.Length > 0 ? " | " : "") + "奇遇【" + sh.title + "】" + Mathf.RoundToInt(sh.progress * 100f) + "%";
                    }
                }
            }
            reusableStaleString.Clear();
            foreach (var kv in shrineViews) if (!reusableSeenString.Contains(kv.Key)) reusableStaleString.Add(kv.Key);
            for (int i = 0; i < reusableStaleString.Count; i++)
            {
                ReleaseWorldSprite(shrineViews[reusableStaleString[i]]);
                shrineViews.Remove(reusableStaleString[i]);
            }
            if (battleSquadStatusText != null) battleSquadStatusText.text = squadSummary;

            // 3. 同步妖魔与首领实体（对象池复用 + 脚底柔影 + 受击闪白弹跳/火花粒子 + 血条）
            bool killsIncreased = lastTrackedTotalKills >= 0 && snap.totalKills > lastTrackedTotalKills;
            if (killsIncreased) audioManager?.PlayKill();
            lastTrackedTotalKills = snap.totalKills;

            bool anyBossHit = false;
            bool anyMonsterHit = false;
            reusableSeenLong.Clear();
            if (snap.monsters != null)
            {
                for (int i = 0; i < snap.monsters.Length; i++)
                {
                    var m = snap.monsters[i];
                    reusableSeenLong.Add(m.entityId);
                    float scaleMult = m.elite ? 1.25f : 1f;
                    if (!monsterActors.TryGetValue(m.entityId, out var actor) || actor == null)
                    {
                        actor = AcquireArtActor(m.actorId, new Vector2(m.x, m.y), scaleMult);
                        AttachGroundShadow(actor, m.isBoss ? 0.95f : 0.45f);
                        monsterActors[m.entityId] = actor;
                        monsterActorIds[m.entityId] = m.actorId;
                    }
                    else
                    {
                        actor.SetScaleMultiplier(scaleMult);
                    }
                    actor.transform.position = new Vector3(m.x, m.y, 0);
                    actor.walking = true;
                    monsterLastPos[m.entityId] = new Vector2(m.x, m.y);
                    if (m.isBoss) trackedBossIds.Add(m.entityId);
                    if (monsterPrevHp.TryGetValue(m.entityId, out int prevHp) && m.hp < prevHp)
                    {
                        anyMonsterHit = true;
                        if (m.isBoss) anyBossHit = true;
                        int dmg = prevHp - m.hp;
                        actor.TriggerHitFlash(new Color(1f, 0.95f, 0.72f, 1f), 0.085f, m.isBoss ? 0.08f : 0.16f);
                        SpawnHitSparks(new Vector2(m.x, m.y + 0.35f), m.isBoss ? new Color(1f, 0.85f, 0.30f, 1f) : new Color(1f, 0.55f, 0.25f, 1f), m.isBoss ? 3 : 2);
                        SpawnDamagePopup(new Vector3(m.x, m.y + (m.isBoss ? 1.55f : 0.92f), 0f), dmg, m.isBoss || dmg >= 45);
                    }
                    monsterPrevHp[m.entityId] = m.hp;
                    var sr = actor.GetComponent<SpriteRenderer>();
                    if (sr != null) sr.flipX = m.facingLeft;
                    // 蓄力冲锋闪红预警；斗法空投精英镀金色
                    bool flash = m.windingUp && Mathf.Repeat(Time.unscaledTime * 8f, 2f) > 1f;
                    actor.SetTint(flash ? new Color(1f, 0.35f, 0.30f, 1f) : (m.elite ? new Color(1f, 0.86f, 0.42f, 1f) : Color.white));
                    SyncMonsterHpBar(m);
                }
            }
            if (anyMonsterHit) audioManager?.PlayHit(anyBossHit);
            if (anyBossHit) AddCameraTrauma(0.05f);
            ReleaseMissingMonsters(killsIncreased);
            ReleaseMissingHpBars();

            // 4. 同步地面法阵/Boss 红圈、符法弹体（带方向旋转）与掉落物
            SyncZones(snap.zones);
            SyncSimpleSprites(snap.projectiles, projectileViews);
            SyncPickupSprites(snap.pickups, pickupViews);

            if (snap.phase == "boss_clear_choice" && modalLayer == null)
            {
                ShowBossChoiceModal();
            }
        }

        private void UpdateSkillBarFromPlayer(BattlePlayerViewDto p)
        {
            if (p == null) return;
            reusableWeapons.Clear();
            reusablePassives.Clear();
            if (p.activeAbilities != null)
            {
                for (int i = 0; i < p.activeAbilities.Length; i++)
                {
                    var ab = p.activeAbilities[i];
                    if (ab == null || string.IsNullOrEmpty(ab.abilityId)) continue;
                    if (ab.category == "passive") reusablePassives.Add(ab);
                    else reusableWeapons.Add(ab);
                }
            }

            if (reusableWeapons.Count > 0)
            {
                for (int i = 0; i < weaponSlots.Count; i++)
                {
                    if (i < reusableWeapons.Count)
                    {
                        var w = reusableWeapons[i];
                        ApplySkillSlot(weaponSlots[i], w.iconId, w.evolved ? "超武" : "Lv." + w.level, w.title, w.cooldownRatio, true);
                        if (w.evolved && !string.IsNullOrEmpty(w.abilityId) && trackedEvolvedWeaponIds.Add(w.abilityId))
                        {
                            audioManager?.PlayEvolution();
                            AddCameraTrauma(0.42f);
                            TriggerHitStop(0.045f);
                            if (battleThemeBannerText != null)
                            {
                                battleThemeBannerText.text = "★ 超武飞升觉醒【" + w.title + "】！弹幕威力与范围大幅跃升！";
                                bannerOverrideUntil = Time.unscaledTime + 4.2f;
                            }
                        }
                    }
                    else
                    {
                        ApplySkillSlot(weaponSlots[i], null, "", "待领悟", 0f, false);
                    }
                }
            }

            for (int i = 0; i < passiveSlots.Count; i++)
            {
                if (i < reusablePassives.Count)
                {
                    var pa = reusablePassives[i];
                    passiveSlots[i].root.SetActive(true);
                    ApplySkillSlot(passiveSlots[i], pa.iconId, "Lv." + pa.level, "", 0f, true);
                }
                else
                {
                    passiveSlots[i].root.SetActive(false);
                }
            }

            if (ultimateSlot != null)
            {
                float maxCd = p.ultimateMaxCd > 0.1f ? p.ultimateMaxCd : 8f;
                float ratio = Mathf.Clamp01(p.ultimateCooldown / maxCd);
                string badge = p.ultimateCooldown > 0.05f ? (p.ultimateCooldown.ToString("0.0") + "s") : "空格";
                string title = !string.IsNullOrEmpty(p.ultimateTitle) ? p.ultimateTitle : "本命符法";
                string iconId = !string.IsNullOrEmpty(p.ultimateIconId) ? p.ultimateIconId : "abilities__icon_sword";
                ApplySkillSlot(ultimateSlot, iconId, badge, title, ratio, true);
            }
        }

        private static readonly string[] RelicSlotOrder = { "crown", "robe", "jade", "artifact" };
        private readonly Dictionary<long, string> zoneSpriteIds = new Dictionary<long, string>();

        private static bool IsPvpMode(string mode) => mode == "duel_1v1" || mode == "doufa" || mode == "polarity_doufa";

        private static string ModeLabel(string mode)
        {
            switch (mode)
            {
                case "duel_1v1": return "1v1 好友演武";
                case "doufa": return "镇妖斗法";
                case "polarity_doufa": return "阴阳易势斗法";
                case "skill_clone": return "万法同源克隆赛";
                case "guard_furnace": return "护卫招财炉";
                case "solo": return "单人镇妖";
                default: return "开黑镇妖";
            }
        }

        private void RequestInRunRelicForge(int slotIdx)
        {
            if (!inBattle || wsClient == null || !wsClient.IsConnected || slotIdx < 0 || slotIdx >= RelicSlotOrder.Length) return;
            wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto
            {
                type = "upgrade_relic",
                seq = ++inputSeq,
                upgradeId = RelicSlotOrder[slotIdx]
            }));
        }

        private void ToggleAutoIdleBattle()
        {
            if (latestSnapshot != null && IsPvpMode(latestSnapshot.mode))
            {
                if (battleThemeBannerText != null)
                {
                    battleThemeBannerText.text = "公平竞技模式（演武/斗法）禁托管，请亲自操作走位";
                    bannerOverrideUntil = Time.unscaledTime + 2.5f;
                }
                return;
            }
            autoIdleBattle = !autoIdleBattle;
            if (autoIdleBtnText != null) autoIdleBtnText.text = autoIdleBattle ? "放置挂机：开" : "放置挂机：关";
            if (battleThemeBannerText != null)
            {
                battleThemeBannerText.text = autoIdleBattle ? "已开启【放置挂机护道】：自动拾取、躲红圈与选卡（随时滑动接管）" : "已切回手动操作";
                bannerOverrideUntil = Time.unscaledTime + 3.0f;
            }
        }

        private Vector2 ComputeAutoIdleMove(BattleSnapshotDto snap)
        {
            if (snap == null || snap.players == null || snap.players.Length == 0) return Vector2.zero;
            BattlePlayerViewDto me = snap.players[0];
            string myId = loginState != null && loginState.profile != null ? loginState.profile.playerId : "";
            for (int i = 0; i < snap.players.Length; i++)
                if (snap.players[i] != null && snap.players[i].playerId == myId) { me = snap.players[i]; break; }
            if (me == null || me.downed) return Vector2.zero;

            Vector2 steer = Vector2.zero;
            // 1. 优先躲避 Boss 预警红圈
            if (snap.zones != null)
            {
                for (int i = 0; i < snap.zones.Length; i++)
                {
                    var z = snap.zones[i];
                    if (z == null || !z.hostile) continue;
                    Vector2 away = new Vector2(me.x - z.x, me.y - z.y);
                    float dist = away.magnitude;
                    if (dist < z.radius + 1.4f)
                        steer += (dist > 0.05f ? away / dist : Vector2.right) * 3.0f;
                }
            }
            // 2. 与贴身妖魔拉开安全风筝距离
            if (snap.monsters != null)
            {
                for (int i = 0; i < snap.monsters.Length; i++)
                {
                    var m = snap.monsters[i];
                    if (m == null) continue;
                    Vector2 away = new Vector2(me.x - m.x, me.y - m.y);
                    float dist = away.magnitude;
                    if (dist < 3.4f && dist > 0.01f)
                        steer += (away / dist) * (3.4f - dist);
                }
            }
            // 3. 安全时自动拾取最近宝箱/元宝/经验珠，护炉模式向中央靠拢
            if (steer.sqrMagnitude < 0.25f && snap.pickups != null && snap.pickups.Length > 0)
            {
                float bestD = 14f;
                Vector2 bestDir = Vector2.zero;
                for (int i = 0; i < snap.pickups.Length; i++)
                {
                    var pk = snap.pickups[i];
                    if (pk == null) continue;
                    Vector2 to = new Vector2(pk.x - me.x, pk.y - me.y);
                    float d = to.magnitude;
                    float weight = pk.kind == "chest" ? 0.35f : 1.0f;
                    if (d * weight < bestD && d > 0.1f)
                    {
                        bestD = d * weight;
                        bestDir = to / d;
                    }
                }
                steer += bestDir;
            }
            if (steer.sqrMagnitude < 0.04f && snap.mode == "guard_furnace")
            {
                Vector2 toCenter = new Vector2(-me.x, -me.y);
                if (toCenter.magnitude > 4f) steer = toCenter.normalized;
            }
            return steer.sqrMagnitude > 1f ? steer.normalized : steer;
        }

        private static int TeamVal(int[] arr, int team, int fallback) => arr != null && team >= 0 && team < arr.Length ? arr[team] : fallback;

        private static string MmSs(int sec) => (sec / 60).ToString("00") + ":" + (sec % 60).ToString("00");

        private static bool ContainsInt(int[] arr, int val)
        {
            if (arr == null) return false;
            for (int i = 0; i < arr.Length; i++) if (arr[i] == val) return true;
            return false;
        }

        private void SyncRelicHud(BattlePlayerViewDto p)
        {
            if (relicIcons.Count == 0 || p == null) return;
            string[] baseSlotNames = { "头冠", "道袍", "佩玉", "法器" };
            for (int i = 0; i < relicIcons.Count; i++)
            {
                relicIcons[i].enabled = false;
                if (i < relicSlotLabels.Count) relicSlotLabels[i].text = baseSlotNames[i] + "(30币)";
            }
            string sig = "";
            if (p.relics != null)
            {
                foreach (var rl in p.relics)
                {
                    if (rl == null || string.IsNullOrEmpty(rl.relicId)) continue;
                    int idx = Array.IndexOf(RelicSlotOrder, rl.slot);
                    if (idx < 0 || idx >= relicIcons.Count) continue;
                    try { relicIcons[idx].sprite = ArtCatalog.Sprite(rl.iconId); relicIcons[idx].enabled = true; } catch { }
                    string tierTag = !string.IsNullOrEmpty(rl.tierName) ? rl.tierName : "凡";
                    if (idx < relicSlotLabels.Count)
                    {
                        relicSlotLabels[idx].text = rl.upgradeCost > 0
                            ? (tierTag + "·" + rl.upgradeCost + "币")
                            : (tierTag + "·满");
                    }
                    string entryKey = rl.relicId + ":" + rl.tier;
                    sig += entryKey + ";";
                    if (!lastRelicSignature.Contains(entryKey) && battleThemeBannerText != null)
                    {
                        battleThemeBannerText.text = (rl.tier > 1 ? "法宝升品" : "获得法宝") + "【" + tierTag + "·" + rl.title + "】：" + rl.description;
                        bannerOverrideUntil = Time.unscaledTime + 3.5f;
                    }
                }
            }
            lastRelicSignature = sig;
        }

        // 地面法阵：火场/灵露圈/八卦阵/落雷 + Boss 红圈预警（预警期闪烁，提示走位）
        private void SyncZones(ZoneViewDto[] zones)
        {
            reusableSeenLong.Clear();
            if (zones != null)
            {
                for (int i = 0; i < zones.Length; i++)
                {
                    var z = zones[i];
                    if (z == null) continue;
                    reusableSeenLong.Add(z.entityId);
                    bool warning = z.warnRemaining > 0.001f;
                    string spriteId;
                    Color tint;
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 14f);
                    switch (z.kind)
                    {
                        case "fire":
                            spriteId = "combat__fx_firefield_0" + (Mathf.FloorToInt(Time.unscaledTime * 10f) % 6);
                            tint = new Color(1f, 1f, 1f, 0.92f);
                            break;
                        case "thunder":
                            spriteId = warning ? "fx_gravity_well" : "combat__fx_explosion_02";
                            tint = warning ? new Color(0.62f, 0.82f, 1f, 0.50f) : Color.white;
                            break;
                        case "heal":
                            spriteId = "fx_gravity_well";
                            tint = new Color(0.45f, 1f, 0.62f, 0.50f);
                            break;
                        case "bagua":
                            spriteId = "preserved-ui__badge_taiji";
                            tint = new Color(1f, 0.86f, 0.38f, 0.55f);
                            break;
                        default: // boss_slam
                            spriteId = "fx_gravity_well";
                            tint = warning ? new Color(1f, 0.18f, 0.12f, 0.25f + 0.35f * pulse) : new Color(1f, 0.32f, 0.20f, 0.90f);
                            break;
                    }
                    int sortOrder = z.hostile ? -10500 : -10600;
                    if (!zoneViews.TryGetValue(z.entityId, out var sr) || sr == null)
                    {
                        sr = SpawnWorldSprite("Zone_" + z.entityId, spriteId, new Vector3(z.x, z.y, 0.3f), 1f, sortOrder, tint);
                        zoneViews[z.entityId] = sr;
                        zoneSpriteIds[z.entityId] = spriteId;
                    }
                    else
                    {
                        sr.sortingOrder = sortOrder;
                        if (!zoneSpriteIds.TryGetValue(z.entityId, out var cur) || cur != spriteId)
                        {
                            ArtCatalog.ApplySprite(sr, spriteId);
                            zoneSpriteIds[z.entityId] = spriteId;
                        }
                    }
                    sr.color = tint;
                    sr.transform.position = new Vector3(z.x, z.y, 0.3f);
                    if (sr.sprite != null && sr.sprite.bounds.size.x > 0.001f)
                        sr.transform.localScale = Vector3.one * (z.radius * 2f / sr.sprite.bounds.size.x);
                    if (z.kind == "bagua") sr.transform.rotation = Quaternion.Euler(0f, 0f, Time.unscaledTime * 90f);
                }
            }
            reusableStaleLong.Clear();
            foreach (var kv in zoneViews) if (!reusableSeenLong.Contains(kv.Key)) reusableStaleLong.Add(kv.Key);
            for (int i = 0; i < reusableStaleLong.Count; i++)
            {
                long id = reusableStaleLong[i];
                ReleaseWorldSprite(zoneViews[id]);
                zoneViews.Remove(id);
                zoneSpriteIds.Remove(id);
            }
        }

        private void AttachGroundShadow(ArtActor actor, float scale)
        {
            if (actor == null) return;
            var existing = actor.GetShadow();
            if (existing != null)
            {
                existing.transform.localScale = Vector3.one * scale;
                existing.sortingOrder = -9500;
                return;
            }
            var shadow = new GameObject("GroundShadow", typeof(SpriteRenderer));
            shadow.transform.SetParent(actor.transform, false);
            shadow.transform.localPosition = new Vector3(0f, -0.02f, 0.05f);
            shadow.transform.localScale = Vector3.one * scale;
            var sr = shadow.GetComponent<SpriteRenderer>();
            ArtCatalog.ApplySprite(sr, "soft_shadow");
            sr.color = new Color(0.24f, 0.20f, 0.14f, 0.40f);
            sr.sortingOrder = -9500;
            actor.AttachShadow(sr);
        }

        private void SyncMonsterHpBar(BattleMonsterViewDto m)
        {
            if (m.maxHp <= 0 || (!m.isBoss && m.hp >= m.maxHp))
            {
                if (monsterHpBars.TryGetValue(m.entityId, out var existing) && existing != null)
                    existing.gameObject.SetActive(false);
                return;
            }
            if (!monsterHpBars.TryGetValue(m.entityId, out var barRoot) || barRoot == null)
            {
                if (hpBarPool.Count > 0)
                {
                    barRoot = hpBarPool.Pop();
                    if (battleWorld != null) barRoot.SetParent(battleWorld.transform, false);
                }
                else
                {
                    var go = new GameObject("HpBar");
                    if (battleWorld != null) go.transform.SetParent(battleWorld.transform, false);
                    var bg = new GameObject("Bg", typeof(SpriteRenderer));
                    bg.transform.SetParent(go.transform, false);
                    var bgSr = bg.GetComponent<SpriteRenderer>();
                    ArtCatalog.ApplySprite(bgSr, "flash_white");
                    bgSr.color = new Color(0.15f, 0.12f, 0.10f, 0.78f);
                    bgSr.sortingOrder = 5000;

                    var fill = new GameObject("Fill", typeof(SpriteRenderer));
                    fill.transform.SetParent(go.transform, false);
                    var fillSr = fill.GetComponent<SpriteRenderer>();
                    ArtCatalog.ApplySprite(fillSr, "flash_white");
                    fillSr.sortingOrder = 5001;
                    barRoot = go.transform;
                }
                monsterHpBars[m.entityId] = barRoot;
            }
            var bgTf = barRoot.Find("Bg");
            if (bgTf != null) bgTf.localScale = new Vector3(m.isBoss ? 1.55f : 0.85f, m.isBoss ? 0.15f : 0.10f, 1f);
            barRoot.gameObject.SetActive(true);
            barRoot.position = new Vector3(m.x, m.y + (m.isBoss ? 2.15f : 1.18f), 0f);
            float ratio = Mathf.Clamp01((float)m.hp / m.maxHp);
            float fullW = m.isBoss ? 1.48f : 0.80f;
            var fillTf = barRoot.Find("Fill");
            if (fillTf != null)
            {
                var fillSr = fillTf.GetComponent<SpriteRenderer>();
                if (fillSr != null) fillSr.color = m.isBoss ? new Color(0.95f, 0.62f, 0.16f, 0.96f) : new Color(0.88f, 0.25f, 0.20f, 0.95f);
                fillTf.localScale = new Vector3(fullW * ratio, m.isBoss ? 0.11f : 0.07f, 1f);
                fillTf.localPosition = new Vector3(-(fullW * (1f - ratio)) * 0.5f, 0f, 0f);
            }
        }

        private ArtActor AcquireArtActor(string actorId, Vector2 pos, float scaleMult)
        {
            ArtActor actor = null;
            if (monsterActorPools.TryGetValue(actorId, out var stack))
            {
                while (stack.Count > 0 && actor == null) actor = stack.Pop();
            }
            if (actor == null)
            {
                var prefab = Resources.Load<GameObject>("DaoActors/" + actorId);
                GameObject go = prefab != null ? Instantiate(prefab) : new GameObject(actorId, typeof(SpriteRenderer), typeof(ArtActor));
                actor = go.GetComponent<ArtActor>();
            }
            if (battleWorld != null && actor.transform.parent != battleWorld.transform)
                actor.transform.SetParent(battleWorld.transform, false);
            actor.gameObject.SetActive(true);
            actor.ResetForPool(actorId, pos, scaleMult);
            return actor;
        }

        private void ReleaseArtActor(string actorId, ArtActor actor)
        {
            if (actor == null) return;
            actor.gameObject.SetActive(false);
            if (poolRoot != null) actor.transform.SetParent(poolRoot, false);
            if (!monsterActorPools.TryGetValue(actorId, out var stack))
            {
                stack = new Stack<ArtActor>();
                monsterActorPools[actorId] = stack;
            }
            stack.Push(actor);
        }

        private void SyncSimpleSprites(BattleProjectileViewDto[] items, Dictionary<long, SpriteRenderer> pool)
        {
            reusableSeenLong.Clear();
            bool anyNewCast = false;
            if (items != null)
            {
                for (int i = 0; i < items.Length; i++)
                {
                    var it = items[i];
                    reusableSeenLong.Add(it.entityId);
                    bool customHorizontalVfx = it.spriteId == "vfx_proj_golden_ingot" || it.spriteId == "vfx_proj_peach_sword";
                    if (!pool.TryGetValue(it.entityId, out var sr) || sr == null)
                    {
                        float scale = customHorizontalVfx ? 0.56f : (it.vfxSkinId == "vfx_thunder_auspicious_dragon" ? 0.60f : 0.52f);
                        Color tint = it.vfxSkinId == "vfx_thunder_auspicious_dragon" ? new Color(1f, 0.92f, 0.45f, 1f) : Color.white;
                        if (it.hostile)
                        {
                            scale = 0.42f; // 妖弹：紫红色、慢速可躲
                            tint = new Color(0.95f, 0.40f, 0.62f, 1f);
                        }
                        else anyNewCast = true;
                        sr = SpawnWorldSprite("Proj_" + it.entityId, it.spriteId, new Vector3(it.x, it.y, 0), scale, 4000, tint);
                        pool[it.entityId] = sr;
                    }
                    sr.transform.position = new Vector3(it.x, it.y, 0);
                    if (it.hostile)
                    {
                        sr.transform.rotation = Quaternion.Euler(0f, 0f, Time.unscaledTime * 360f);
                    }
                    else if (Mathf.Abs(it.vx) > 0.01f || Mathf.Abs(it.vy) > 0.01f)
                    {
                        float deg = Mathf.Atan2(it.vy, it.vx) * Mathf.Rad2Deg + (customHorizontalVfx ? 0f : -45f);
                        sr.transform.rotation = Quaternion.Euler(0f, 0f, deg);
                    }
                }
            }
            if (anyNewCast) audioManager?.PlayCast();
            ReleaseMissingRenderers(pool);
        }

        private void SyncPickupSprites(BattlePickupViewDto[] items, Dictionary<long, SpriteRenderer> pool)
        {
            reusableSeenLong.Clear();
            if (items != null)
            {
                for (int i = 0; i < items.Length; i++)
                {
                    var it = items[i];
                    reusableSeenLong.Add(it.entityId);
                    if (!pool.TryGetValue(it.entityId, out var sr) || sr == null)
                    {
                        sr = SpawnWorldSprite("Pickup_" + it.entityId, it.spriteId, new Vector3(it.x, it.y, 0), 0.42f, -4000, Color.white);
                        pool[it.entityId] = sr;
                    }
                    sr.transform.position = new Vector3(it.x, it.y, 0);
                }
            }
            ReleaseMissingRenderers(pool);
        }

        private void SpawnHitSparks(Vector2 pos, Color tint, int count)
        {
            if (battleWorld == null || activeFxBursts.Count >= 48) return;
            for (int i = 0; i < count && activeFxBursts.Count < 48; i++)
            {
                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float spd = UnityEngine.Random.Range(1.4f, 3.2f);
                string fxSprite = (i % 2 == 0) ? "combat__particle_fire" : "combat__particle_star";
                var sr = AcquireWorldSprite("FxSpark", fxSprite, new Vector3(pos.x, pos.y, 0f), 0.28f, 3800, tint);
                activeFxBursts.Add(new FxBurst
                {
                    sr = sr,
                    vel = new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd),
                    elapsed = 0f,
                    duration = 0.24f,
                    startScale = 0.28f,
                    color = tint
                });
            }
        }

        private void StepActiveFxBursts(float dt)
        {
            for (int i = activeFxBursts.Count - 1; i >= 0; i--)
            {
                var fx = activeFxBursts[i];
                fx.elapsed += dt;
                if (fx.sr == null || fx.elapsed >= fx.duration)
                {
                    ReleaseWorldSprite(fx.sr);
                    activeFxBursts.RemoveAt(i);
                    continue;
                }
                float t = fx.elapsed / fx.duration;
                var p = fx.sr.transform.position;
                fx.sr.transform.position = new Vector3(p.x + fx.vel.x * dt, p.y + fx.vel.y * dt, 0f);
                fx.sr.transform.localScale = Vector3.one * (fx.startScale * (1f - 0.65f * t));
                var c = fx.color;
                c.a = 1f - t;
                fx.sr.color = c;
                activeFxBursts[i] = fx;
            }
        }

        private void ReleaseMissingMonsters(bool spawnKillSparks)
        {
            reusableStaleLong.Clear();
            foreach (var kv in monsterActors) if (!reusableSeenLong.Contains(kv.Key)) reusableStaleLong.Add(kv.Key);
            for (int i = 0; i < reusableStaleLong.Count; i++)
            {
                long id = reusableStaleLong[i];
                bool wasBoss = trackedBossIds.Remove(id);
                if (spawnKillSparks && monsterLastPos.TryGetValue(id, out var pos))
                {
                    SpawnHitSparks(pos, new Color(1f, 0.86f, 0.38f, 1f), wasBoss ? 10 : 3);
                    if (wasBoss)
                    {
                        audioManager?.PlayEvolution();
                        AddCameraTrauma(0.55f);
                        TriggerHitStop(0.055f);
                    }
                }
                string aid = monsterActorIds.TryGetValue(id, out var s) ? s : "mob_rat";
                ReleaseArtActor(aid, monsterActors[id]);
                monsterActors.Remove(id);
                monsterActorIds.Remove(id);
                monsterPrevHp.Remove(id);
                monsterLastPos.Remove(id);
            }
        }

        private void ReleaseMissingHpBars()
        {
            reusableStaleLong.Clear();
            foreach (var kv in monsterHpBars) if (!reusableSeenLong.Contains(kv.Key)) reusableStaleLong.Add(kv.Key);
            for (int i = 0; i < reusableStaleLong.Count; i++)
            {
                long id = reusableStaleLong[i];
                var bar = monsterHpBars[id];
                if (bar != null)
                {
                    bar.gameObject.SetActive(false);
                    if (poolRoot != null) bar.SetParent(poolRoot, false);
                    hpBarPool.Push(bar);
                }
                monsterHpBars.Remove(id);
            }
        }

        private void ReleaseMissingRenderers(Dictionary<long, SpriteRenderer> activeMap)
        {
            reusableStaleLong.Clear();
            foreach (var kv in activeMap) if (!reusableSeenLong.Contains(kv.Key)) reusableStaleLong.Add(kv.Key);
            for (int i = 0; i < reusableStaleLong.Count; i++)
            {
                long id = reusableStaleLong[i];
                ReleaseWorldSprite(activeMap[id]);
                activeMap.Remove(id);
            }
        }

        private void ShowUpgradeModal(UpgradeOfferViewDto offer)
        {
            if (!HasValidUpgradeOffer(offer)) return;
            BeginModal("UpgradeModal", "upgrade", new Vector2(1320, 680));
            autoUpgradeAtTime = autoIdleBattle ? (Time.unscaledTime + 1.5f) : 0f;
            audioManager?.PlayLevelUp();
            var bg = MakeImage("preserved-ui__panel_main", modalLayer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1320, 680), true);
            var titlePlate = MakeImage("preserved-ui__title_plate", bg.transform, new Vector2(0.5f, 1f), new Vector2(0, 6), new Vector2(420, 82), true);
            var titleTxt = MakeLabel("道法精进", titlePlate.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(260, 48), 28);
            titleTxt.color = new Color(0.99f, 0.96f, 0.85f);
            string upgHint = (latestSnapshot != null && latestSnapshot.mode == "duel_1v1")
                ? ("演武修为突破 Lv." + offer.teamLevel + " · 请选择一道符法（选卡期间双方暂停，8秒内未选自动确认）")
                : ("团队修为突破 Lv." + offer.teamLevel + " · 请选择一道符法（选卡期间已暂停妖魔进攻）");
            MakeLabel(upgHint,
                bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -76), new Vector2(1060, 44), 21);

            for (int i = 0; i < offer.choices.Length; i++)
            {
                var card = offer.choices[i];
                var panel = MakeImage("preserved-ui__card_paper", bg.transform, new Vector2(0.5f, 0.5f),
                    new Vector2((i - 1) * 395, 4), new Vector2(360, 390), true);
                if (!string.IsNullOrEmpty(card.iconId))
                {
                    MakeImage(card.iconId, panel.transform, new Vector2(0.5f, 1f), new Vector2(0, -72), new Vector2(104, 104), false);
                }
                string catTag = card.category == "weapon" ? "【道法】" : "【心法】";
                MakeLabel(catTag + card.title, panel.transform, new Vector2(0.5f, 1f), new Vector2(0, -148), new Vector2(320, 42), 23);
                var lvLbl = MakeLabel(card.nextLevel <= 1 ? "新领悟 · Lv.1" : ("Lv." + (card.nextLevel - 1) + " → Lv." + card.nextLevel),
                    panel.transform, new Vector2(0.5f, 1f), new Vector2(0, -184), new Vector2(300, 32), 18);
                lvLbl.color = new Color(0.58f, 0.36f, 0.14f);
                MakeLabel(card.description, panel.transform, new Vector2(0.5f, 0.5f), new Vector2(0, -42), new Vector2(308, 100), 17);
                string uid = card.upgradeId;
                MakeButton("选定此法", panel.transform, new Vector2(0.5f, 0f), new Vector2(0, 48), new Vector2(260, 62), () =>
                {
                    pendingUpgrade = null;
                    wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "choose_upgrade", seq = ++inputSeq, upgradeId = uid }));
                    ClearModal();
                }, false);
            }

            if (offer.rerollsRemaining > 0)
            {
                MakeButton("免费重随（剩 " + offer.rerollsRemaining + " 次）", bg.transform, new Vector2(0.5f, 0f), new Vector2(-220, 56), new Vector2(340, 58), () =>
                {
                    wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "reroll_upgrade", seq = ++inputSeq }));
                }, true);
            }
            if (offer.canSkip)
            {
                MakeButton("跳过（回血 + 经验）", bg.transform, new Vector2(0.5f, 0f), new Vector2(220, 56), new Vector2(340, 58), () =>
                {
                    pendingUpgrade = null;
                    wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "skip_upgrade", seq = ++inputSeq }));
                    ClearModal();
                }, true);
            }
            UnifiedInputController.FocusFirstSelectable(modalLayer);
        }

        private void ShowBossChoiceModal()
        {
            BeginModal("BossChoiceModal", "boss", new Vector2(960, 420));
            var bg = MakeImage("preserved-ui__panel_main", modalLayer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960, 420), true);
            MakeLabel("终极首领已镇伏！是否继续挑战无尽镇妖模式（5 大首领轮番登场）？", bg.transform, new Vector2(0.5f, 0.5f), new Vector2(0, 70), new Vector2(860, 90), 26);
            MakeButton("圆满收官结算", bg.transform, new Vector2(0.5f, 0f), new Vector2(-210, 95), new Vector2(320, 72), () =>
            {
                wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "choose_endless", seq = ++inputSeq, enterEndless = false }));
                ClearModal();
            }, true);
            MakeButton("进入无尽镇妖", bg.transform, new Vector2(0.5f, 0f), new Vector2(210, 95), new Vector2(320, 72), () =>
            {
                wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "choose_endless", seq = ++inputSeq, enterEndless = true }));
                ClearModal();
            }, false);
            UnifiedInputController.FocusFirstSelectable(modalLayer);
        }

        private void ShowSettlementModal(SettlementSummaryDto summary)
        {
            BeginModal("SettlementModal", "settlement", new Vector2(1320, 760));
            audioManager?.PlayVictory();
            var bg = MakeImage("preserved-ui__panel_main", modalLayer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1320, 760), true);

            string titleLabel = summary.result == "victory" ? "镇妖告捷" : (summary.result == "extracted" ? "平安撤离" : "暂退休整");
            if (summary.result == "pvp_finished")
            {
                bool won = false;
                string me = loginState != null && loginState.profile != null ? loginState.profile.playerId : "";
                if (summary.players != null)
                    foreach (var row in summary.players)
                        if (row != null && row.playerId == me) won = row.won;
                titleLabel = summary.winnerTeam < 0 ? "平分秋色" : (won ? (summary.mode == "duel_1v1" ? "演武告捷" : "斗法告捷") : "惜败再战");
            }
            var titlePlate = MakeImage("preserved-ui__title_plate", bg.transform, new Vector2(0.5f, 1f), new Vector2(0, 6), new Vector2(420, 82), true);
            var plateTxt = MakeLabel(titleLabel, titlePlate.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(260, 48), 28);
            plateTxt.color = new Color(0.99f, 0.96f, 0.85f);

            string subSummary = summary.mode == "duel_1v1"
                ? ("1v1 好友演武  ·  用时 " + summary.durationSec + " 秒")
                : ((summary.mode == "doufa" || summary.mode == "polarity_doufa")
                    ? (ModeLabel(summary.mode) + "  ·  击破妖魔 " + summary.totalKills + "  ·  用时 " + summary.durationSec + " 秒")
                    : (ModeLabel(summary.mode) + "  ·  波次 " + summary.wavesCleared + "  ·  击破妖魔 " + summary.totalKills + "  ·  用时 " + summary.durationSec + " 秒"));
            MakeLabel(subSummary, bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -78), new Vector2(1060, 46), 24);

            var hRow = ArtCatalog.Actor(selectedHeroId);
            MakeImage(hRow.staticArt, bg.transform, new Vector2(0f, 0.5f), new Vector2(166, 36), new Vector2(226, 226), false);

            // 1. 队友战绩榜（10 人斗法双列完整展示，先全量遍历读取本局战令经验避免截断成 +0）
            var statPlate = MakeImage("preserved-ui__card_paper", bg.transform, new Vector2(1f, 0.5f), new Vector2(-478, 52), new Vector2(880, 310), true);
            if (IsCosmeticActiveForSelf("card_frame_wuyue_jade", "card_frame"))
            {
                statPlate.color = new Color(0.88f, 0.99f, 0.92f, 1f);
                var jadeTag = MakeLabel("【五岳灵玉笺】", statPlate.transform, new Vector2(0f, 1f), new Vector2(98, -18), new Vector2(180, 26), 13);
                jadeTag.color = new Color(0.11f, 0.45f, 0.34f, 1f);
                jadeTag.fontStyle = FontStyle.Bold;
            }
            if (IsCosmeticActiveForSelf("seal_settlement_caishen", "settlement_seal"))
            {
                var sealImg = MakeImage("preserved-ui__badge_taiji", bg.transform, new Vector2(1f, 1f), new Vector2(-88, -74), new Vector2(88, 88), false);
                sealImg.color = new Color(0.92f, 0.22f, 0.18f, 0.92f);
                var sealLbl = MakeLabel("御赐招财", sealImg.transform, new Vector2(0.5f, 0f), new Vector2(0, -14), new Vector2(110, 26), 14);
                sealLbl.color = new Color(0.88f, 0.16f, 0.14f, 1f);
                sealLbl.fontStyle = FontStyle.Bold;
            }
            if (loginState != null && !string.IsNullOrEmpty(summary.matchId))
            {
                string capturedMatchId = summary.matchId;
                MakeButton("收藏本局战绩", bg.transform, new Vector2(0f, 1f), new Vector2(126, -74), new Vector2(186, 46), () =>
                {
                    PinHighlightByMatchId(capturedMatchId, false);
                }, true);
            }
            string myId = loginState != null && loginState.profile != null ? loginState.profile.playerId : "";
            int myEarnedXp = 0;
            if (summary.players != null && summary.players.Length > 0)
            {
                for (int i = 0; i < summary.players.Length; i++)
                {
                    if (summary.players[i] != null && summary.players[i].playerId == myId)
                        myEarnedXp = summary.players[i].passXpEarned;
                }
                bool twoCol = summary.mode == "doufa" || summary.mode == "polarity_doufa" || summary.players.Length > 5;
                if (twoCol)
                {
                    var team0 = new List<PlayerSettlementRowDto>();
                    var team1 = new List<PlayerSettlementRowDto>();
                    for (int i = 0; i < summary.players.Length; i++)
                    {
                        var r = summary.players[i];
                        if (r == null) continue;
                        if (r.team == 1) team1.Add(r); else team0.Add(r);
                    }
                    RenderSettlementTeamColumn(statPlate.transform, "青龙队" + (summary.winnerTeam == 0 ? "（胜）" : ""), team0, -218f);
                    RenderSettlementTeamColumn(statPlate.transform, "朱雀队" + (summary.winnerTeam == 1 ? "（胜）" : ""), team1, 218f);
                }
                else
                {
                    int count = summary.players.Length;
                    float rowStep = count <= 2 ? 96f : 56f;
                    float startY = ((count - 1) * 0.5f) * rowStep;
                    for (int i = 0; i < count; i++)
                    {
                        var r = summary.players[i];
                        float rowY = startY - i * rowStep;
                        bool canGift = !string.IsNullOrEmpty(myId) && r.playerId != myId && loginState != null;
                        string rowText = (r.isMvp ? "[MVP] " : "") + r.nickname +
                                         " · 击杀 " + r.kills + " · 互救 " + r.revivesAssisted +
                                         " · 战令+" + r.passXpEarned + " · 灵币+" + r.festiveCoins;
                        var lbl = MakeLabel(rowText, statPlate.transform, new Vector2(0f, 0.5f),
                            new Vector2(canGift ? 356f : 438f, rowY), new Vector2(canGift ? 660f : 820f, 44f), count >= 4 ? 17 : 20);
                        lbl.alignment = TextAnchor.MiddleLeft;
                        lbl.resizeTextForBestFit = true;
                        lbl.resizeTextMinSize = 13;
                        lbl.resizeTextMaxSize = count >= 4 ? 18 : 20;

                        if (canGift)
                        {
                            string targetId = r.playerId;
                            string targetNick = r.nickname;
                            MakeButton("赠福礼", statPlate.transform, new Vector2(1f, 0.5f), new Vector2(-92, rowY), new Vector2(142, 42), () =>
                            {
                                SendFunnelEvent("settlement_gift_click", "emote_pack_spring_coop");
                                QuickGiftTeammateFromSettlement(targetId, targetNick);
                            }, true);
                        }
                    }
                }
            }

            // 2. 永不过期游历通行证实时进度条反馈（米白高对比字 + 左避开卷轴边缘 + 单行按钮防压灯笼）
            int baseXp = loginState != null && loginState.profile != null ? loginState.profile.travelPassXp : 0;
            int totalXp = baseXp + myEarnedXp;
            int reachedTier = ComputeTravelPassTier(totalXp);
            bool passUnlocked = loginState != null && loginState.profile != null && loginState.profile.travelPassUnlocked;
            var passBarCard = MakeImage("preserved-ui__section_plate", bg.transform, new Vector2(0.5f, 0f), new Vector2(0, 178), new Vector2(1180, 108), true);
            var passLbl = MakeLabel("永不过期战令 · 本局 +" + myEarnedXp + " 经验 · 当前 " + totalXp + " / 920（Lv." + reachedTier + " · 永不清零）",
                passBarCard.transform, new Vector2(0f, 1f), new Vector2(476, -30), new Vector2(728, 32), 18);
            passLbl.alignment = TextAnchor.MiddleLeft;
            passLbl.color = new Color(0.99f, 0.96f, 0.86f);
            passLbl.resizeTextForBestFit = true;
            passLbl.resizeTextMinSize = 13;
            passLbl.resizeTextMaxSize = 18;
            var passTrack = MakeBarTrack(passBarCard.transform, new Vector2(0f, 0f), new Vector2(476, 32), new Vector2(728, 18), new Color(0.08f, 0.17f, 0.14f, 0.92f));
            var passFill = MakeProgressFill(passTrack, new Color(0.94f, 0.72f, 0.22f, 0.98f));
            passFill.fillAmount = Mathf.Clamp01(totalXp / 920f);
            MakeButton(passUnlocked ? "前往领战令" : "¥18 永久解锁", passBarCard.transform, new Vector2(1f, 0.5f), new Vector2(-178, 0), new Vector2(268, 58), () =>
            {
                SendFunnelEvent("settlement_pass_cta_click", "travel_pass_spring_v1");
                wsClient.Disconnect();
                activeRoom = null;
                OpenTravelPassPage();
            }, false);

            // 3. 底部操作栏：返回大厅 + 小游戏/移动合规自愿福利与 ¥12 永久免广告卡入口
            bool showVoluntary = loginState != null && YifuMonetizationGuard.ShouldShowVoluntaryRewardEntry(
                loginState.monetizationPolicy, platform.SupportsVoluntaryRewardedAds, loginState.profile.hasPermanentAdFree);
            if (showVoluntary)
            {
                string adBtnTxt = loginState.profile.hasPermanentAdFree ? "免广卡直领 +40灵币" : "自愿礼袋 +40灵币";
                MakeButton(adBtnTxt, bg.transform, new Vector2(0.5f, 0f), new Vector2(-330, 66), new Vector2(280, 64), () =>
                {
                    SendFunnelEvent("settlement_voluntary_ad_click", "settlement_bonus");
                    wsClient.Disconnect();
                    activeRoom = null;
                    ClaimVoluntaryReward();
                }, true);
                if (!loginState.profile.hasPermanentAdFree && loginState.monetizationPolicy.permanentAdFreeCardAvailable)
                {
                    MakeButton("¥12 永久免广告", bg.transform, new Vector2(0.5f, 0f), new Vector2(330, 66), new Vector2(260, 64), () =>
                    {
                        SendFunnelEvent("settlement_ad_free_cta_click", "perm_ad_free_card");
                        wsClient.Disconnect();
                        activeRoom = null;
                        OpenShopWithCategory("pass_card");
                    }, true);
                }
            }

            MakeButton("返回大厅", bg.transform, new Vector2(0.5f, 0f), new Vector2(0, 66), new Vector2(300, 68), () =>
            {
                wsClient.Disconnect();
                activeRoom = null;
                RefreshProfileAndShowLobby();
            }, false);
            UnifiedInputController.FocusFirstSelectable(modalLayer);
        }

        private void RenderSettlementTeamColumn(Transform parent, string header, List<PlayerSettlementRowDto> rows, float offsetX)
        {
            var hdr = MakeLabel(header, parent, new Vector2(0.5f, 1f), new Vector2(offsetX, -28), new Vector2(400, 34), 19);
            hdr.color = new Color(0.58f, 0.28f, 0.12f);
            int n = Mathf.Min(rows.Count, 5);
            for (int i = 0; i < n; i++)
            {
                var r = rows[i];
                string line = (r.isMvp ? "[MVP] " : "") + r.nickname + " · 杀" + r.kills + " · 令+" + r.passXpEarned + " · 币+" + r.festiveCoins;
                var lbl = MakeLabel(line, parent, new Vector2(0.5f, 1f), new Vector2(offsetX, -72 - i * 46), new Vector2(404, 38), 15);
                lbl.alignment = TextAnchor.MiddleLeft;
                lbl.resizeTextForBestFit = true;
                lbl.resizeTextMinSize = 12;
                lbl.resizeTextMaxSize = 16;
            }
        }

        private static int ComputeTravelPassTier(int xp)
        {
            int[] thresholds = { 100, 240, 420, 650, 920 };
            int lvl = 0;
            for (int i = 0; i < thresholds.Length; i++)
                if (xp >= thresholds[i]) lvl = i + 1;
            return lvl;
        }

        private void QuickGiftTeammateFromSettlement(string targetPlayerId, string targetNickname)
        {
            if (loginState == null || string.IsNullOrEmpty(targetPlayerId)) return;
            bool payCoins = loginState.profile.festiveCoins >= 180;
            StartCoroutine(api.GiftCosmetic(new GiftRequestDto
            {
                fromPlayerId = loginState.profile.playerId,
                toPlayerId = targetPlayerId,
                itemId = "emote_pack_spring_coop",
                payWithCoins = payCoins
            }, (resp, err) =>
            {
                if (resp != null && resp.ok)
                {
                    loginState.profile.festiveCoins = resp.senderCoinsLeft;
                    SetBanner("已向道友 " + targetNickname + " 赠出【喜气道童表情包】（0 数值社交福礼）");
                }
                else
                {
                    SetBanner("赠礼提示：" + err);
                }
            }));
        }

        private void BeginModal(string modalName, string kind, Vector2 panelSize)
        {
            ClearModal();
            activeModalKind = kind;
            if (pageRootCanvasGroup != null)
            {
                pageRootCanvasGroup.interactable = false;
                pageRootCanvasGroup.blocksRaycasts = false;
            }
            Transform parentHost = modalHost != null ? (Transform)modalHost : (Transform)pageRoot;
            var scrim = MakeRect("ModalScrim", parentHost, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            scrim.anchorMin = Vector2.zero;
            scrim.anchorMax = Vector2.one;
            scrim.offsetMin = Vector2.zero;
            scrim.offsetMax = Vector2.zero;
            var scrimImg = scrim.gameObject.AddComponent<Image>();
            scrimImg.color = new Color(0.05f, 0.08f, 0.06f, 0.55f);
            scrimImg.raycastTarget = true;
            modalBackdrop = scrim.gameObject;
            modalLayer = MakeRect(modalName, parentHost, new Vector2(0.5f, 0.5f), Vector2.zero, panelSize);
        }

        private void ShowAudioSettingsModal()
        {
            if (audioManager == null) return;
            BeginModal("AudioSettingsModal", "audio", new Vector2(760, 460));
            var bg = MakeImage("preserved-ui__panel_main", modalLayer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 460), true);
            MakeLabel("道法音效设置（平方法 dB 音量控制）", bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -56), new Vector2(680, 48), 24);
            float master = audioManager.MasterLinear;
            float sfx = audioManager.SfxLinear;
            float ui = audioManager.UiLinear;
            bool muted = audioManager.Muted;
            var statusLbl = MakeLabel("", bg.transform, new Vector2(0.5f, 0.5f), new Vector2(0, 78), new Vector2(680, 44), 19);
            Action refreshLabel = () =>
            {
                statusLbl.text = muted
                    ? "状态：已静音 (-80.0 dB)"
                    : ("主音量 " + Mathf.RoundToInt(master * 100f) + "% (" + YifuAudioManager.LinearToDb(master).ToString("0.0") + " dB)  |  战斗 " + Mathf.RoundToInt(sfx * 100f) + "%  |  UI " + Mathf.RoundToInt(ui * 100f) + "%");
            };
            refreshLabel();
            MakeButton("主音量 -15%", bg.transform, new Vector2(0.5f, 0.5f), new Vector2(-170, 12), new Vector2(260, 52), () => { master = Mathf.Clamp01(master - 0.15f); audioManager.SetVolumes(master, sfx, ui, muted); refreshLabel(); }, true);
            MakeButton("主音量 +15%", bg.transform, new Vector2(0.5f, 0.5f), new Vector2(170, 12), new Vector2(260, 52), () => { master = Mathf.Clamp01(master + 0.15f); audioManager.SetVolumes(master, sfx, ui, muted); refreshLabel(); }, false);
            MakeButton("战斗音效 ±", bg.transform, new Vector2(0.5f, 0.5f), new Vector2(-170, -54), new Vector2(260, 52), () => { sfx = sfx <= 0.2f ? 0.9f : Mathf.Clamp01(sfx - 0.25f); audioManager.SetVolumes(master, sfx, ui, muted); refreshLabel(); }, true);
            MakeButton(muted ? "取消静音" : "一键静音", bg.transform, new Vector2(0.5f, 0.5f), new Vector2(170, -54), new Vector2(260, 52), () => { muted = !muted; audioManager.SetVolumes(master, sfx, ui, muted); ShowAudioSettingsModal(); }, true);
            MakeButton("确定关闭", bg.transform, new Vector2(0.5f, 0f), new Vector2(0, 58), new Vector2(240, 58), ClearModal, false);
            UnifiedInputController.FocusFirstSelectable(modalLayer);
        }

        private void ClearModal()
        {
            if (modalLayer != null) Destroy(modalLayer.gameObject);
            if (modalBackdrop != null) Destroy(modalBackdrop);
            modalLayer = null;
            modalBackdrop = null;
            activeModalKind = "";
            if (pageRootCanvasGroup != null)
            {
                pageRootCanvasGroup.interactable = true;
                pageRootCanvasGroup.blocksRaycasts = true;
            }
        }

        private bool HasAffix(string id) => selectedAffixes.Contains(id);
        private void ToggleAffix(string id)
        {
            if (selectedAffixes.Contains(id)) selectedAffixes.Remove(id);
            else if (selectedAffixes.Count < 2) selectedAffixes.Add(id);
            ShowLobbyPage();
        }
        private void SetBanner(string msg)
        {
            statusBanner = msg;
            statusToastUntil = Time.unscaledTime + 5.0f;
        }

        private RectTransform MakeRect(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchor;
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            return r;
        }

        private Image MakeImage(string spriteId, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, bool sliced)
        {
            var r = MakeRect(spriteId, parent, anchor, pos, size);
            var img = r.gameObject.AddComponent<Image>();
            try { img.sprite = ArtCatalog.Sprite(spriteId); } catch { }
            img.raycastTarget = false;
            img.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            img.preserveAspect = !sliced;
            return img;
        }

        private Text MakeLabel(string text, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize)
        {
            var r = MakeRect("Label", parent, anchor, pos, size);
            var lbl = r.gameObject.AddComponent<Text>();
            lbl.font = uiFont;
            lbl.fontSize = fontSize;
            lbl.text = text;
            lbl.color = new Color(0.11f, 0.24f, 0.19f);
            lbl.alignment = TextAnchor.MiddleCenter;
            lbl.raycastTarget = false;
            return lbl;
        }

        private InputField MakeInputField(string placeholder, string initial, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var bg = MakeImage("preserved-ui__stat_field", parent, anchor, pos, size, true);
            bg.raycastTarget = true;
            var field = bg.gameObject.AddComponent<InputField>();
            var textComp = MakeLabel(initial ?? "", bg.transform, new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(24, 10), 22);
            textComp.supportRichText = false;
            var phComp = MakeLabel(placeholder, bg.transform, new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(24, 10), 20);
            phComp.color = new Color(0.45f, 0.45f, 0.45f, 0.85f);
            field.textComponent = textComp;
            field.placeholder = phComp;
            field.text = initial ?? "";
            return field;
        }

        private Button MakeButton(string label, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick, bool secondary = false)
        {
            // 当按钮宽度偏窄时自动切到次级玉牌按钮，避免 primary 两侧 66px 灯笼/中国结遮挡文字
            bool useSecondary = secondary || size.x < 230f;
            var img = MakeImage(useSecondary ? "preserved-ui__button_secondary" : "preserved-ui__button_primary", parent, anchor, pos, size, true);
            img.raycastTarget = true;
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => { audioManager?.PlayUiClick(); if (onClick != null) onClick.Invoke(); });
            float padX = useSecondary ? 76f : 112f;
            var txt = MakeLabel(label, img.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(Mathf.Max(64f, size.x - padX), size.y - 10f), size.x < 190f ? 17 : 20);
            txt.resizeTextForBestFit = true;
            txt.resizeTextMinSize = 13;
            txt.resizeTextMaxSize = size.x < 190f ? 17 : 20;
            txt.color = useSecondary ? new Color(0.11f, 0.24f, 0.19f) : new Color(0.99f, 0.96f, 0.86f);
            return btn;
        }

        private void OnDestroy()
        {
            CancelHitStop();
            if (wsClient != null) wsClient.Disconnect();
            if (groundMat != null) Destroy(groundMat);
            if (groundQuadMesh != null) Destroy(groundQuadMesh);
        }
    }
}
