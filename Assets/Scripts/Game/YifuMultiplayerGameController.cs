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
        private GameObject battleWorld;
        private Material groundMat;
        private Transform repeatedGround;
        private Font uiFont;

        // 玩家与平台状态
        private LoginResponseDto loginState;
        private ShopCatalogResponseDto shopState;
        private TravelPassStatusResponseDto passState;
        private RoomViewDto activeRoom;
        private RoomViewDto[] publicRooms = new RoomViewDto[0];
        private string selectedHeroId = "hero_daotong";
        private readonly List<string> selectedAffixes = new List<string> { "affix_festive_bounty" };
        private string statusBanner = "连接平台服中…";
        private string joinRoomCodeInput = "";
        private string giftTargetPlayerId = "";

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
        private readonly Dictionary<string, SpriteRenderer> reviveRings = new Dictionary<string, SpriteRenderer>();
        private readonly Dictionary<long, ArtActor> monsterActors = new Dictionary<long, ArtActor>();
        private readonly Dictionary<long, Transform> monsterHpBars = new Dictionary<long, Transform>();
        private readonly Dictionary<long, SpriteRenderer> projectileViews = new Dictionary<long, SpriteRenderer>();
        private readonly Dictionary<long, SpriteRenderer> pickupViews = new Dictionary<long, SpriteRenderer>();
        private readonly Dictionary<string, SpriteRenderer> shrineViews = new Dictionary<string, SpriteRenderer>();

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

        private void Awake()
        {
            UnifiedInputController.EnsureEventSystem();
            string urlApi = WebGlMiniGamePlatformService.TryGetUrlQueryParam("api");
            if (!string.IsNullOrEmpty(urlApi)) platformHttpBaseUrl = urlApi.TrimEnd('/');
            string urlWs = WebGlMiniGamePlatformService.TryGetUrlQueryParam("ws");
            if (!string.IsNullOrEmpty(urlWs)) fallbackBattleWsBaseUrl = urlWs.TrimEnd('/');
            string urlHero = WebGlMiniGamePlatformService.TryGetUrlQueryParam("hero");
            if (urlHero == "hero_daotong" || urlHero == "hero_lingyi" || urlHero == "hero_leixiu")
            {
                selectedHeroId = urlHero;
            }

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
                    if (urlHero == "hero_daotong" || urlHero == "hero_lingyi" || urlHero == "hero_leixiu")
                        selectedHeroId = urlHero;
                    else
                        selectedHeroId = string.IsNullOrEmpty(resp.profile.selectedHeroId) ? "hero_daotong" : resp.profile.selectedHeroId;
                    SetBanner("欢迎道友 " + resp.profile.nickname + " · " + platform.DisplayName + "（无体力/0数值/随时停）");
                    ShowLobbyPage();
                }));
            });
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
                    bool changed = prevCount != nextCount || activeRoom.status != resp.room.status || activeRoom.sharedRoomThemeId != resp.room.sharedRoomThemeId;
                    activeRoom = resp.room;
                    if (activeRoom.status == "in_battle")
                    {
                        JoinActiveRoomBattle();
                        return;
                    }
                    if (changed && onLobbyPage) ShowLobbyPage();
                }));
            }

            if (Input.GetKeyDown(KeyCode.Escape) && !inBattle)
            {
                ShowLobbyPage();
            }
        }

        private void ResetPage(bool keepBattleWorld)
        {
            onLobbyPage = false;
            if (pageRoot != null) Destroy(pageRoot.gameObject);
            if (!keepBattleWorld) ClearBattleWorld();
            pageRoot = MakeRect("PageRoot", safeRoot, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            pageRoot.anchorMin = Vector2.zero;
            pageRoot.anchorMax = Vector2.one;
            pageRoot.offsetMin = Vector2.zero;
            pageRoot.offsetMax = Vector2.zero;
            modalLayer = null;
            activeModalKind = "";
            springLanternDecorRoot = null;
            joystickThumb = null;
            ultimateSlot = null;
            weaponSlots.Clear();
            passiveSlots.Clear();
        }

        private void ClearBattleWorld()
        {
            inBattle = false;
            latestSnapshot = null;
            pendingUpgrade = null;
            latestSettlement = null;
            playerActors.Clear();
            reviveRings.Clear();
            monsterActors.Clear();
            monsterHpBars.Clear();
            projectileViews.Clear();
            pickupViews.Clear();
            shrineViews.Clear();
            if (battleWorld != null) Destroy(battleWorld);
            battleWorld = null;
            repeatedGround = null;
            if (mainCam != null) mainCam.transform.position = new Vector3(0, 0, -10);
        }

        private void ShowLobbyPage()
        {
            ResetPage(false);
            onLobbyPage = true;
            bool portrait = Screen.height > Screen.width;
            MakeImage(portrait ? "original-base__bg_courtyard_portrait" : "original-base__bg_courtyard_landscape",
                pageRoot, new Vector2(0.5f, 0.5f), Vector2.zero, scaler.referenceResolution, false);
            MakeImage("branding__yifu-zhen-wanyao-logo-primary", pageRoot, new Vector2(0.5f, 1f), new Vector2(0, -135), new Vector2(520, 290), false);

            var topBar = MakeImage("preserved-ui__panel_main", pageRoot, new Vector2(0.5f, 1f), new Vector2(0, -280), new Vector2(portrait ? 980 : 1520, 96), true);
            string coinsText = loginState != null
                ? ("招财灵币：" + loginState.profile.festiveCoins + "  |  战令经验：" + loginState.profile.travelPassXp + "  |  历史最高波次：" + loginState.profile.bestWave)
                : "本地预览";
            MakeLabel(statusBanner + "\n" + coinsText + "  |  无体力限制 · 0 数值商城 · 随时开黑随时停",
                topBar.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(portrait ? 920 : 1440, 84), 21);

            // 三名道家 Q 版正式可玩角色选择
            string[] heroes = { "hero_daotong", "hero_lingyi", "hero_leixiu" };
            for (int i = 0; i < heroes.Length; i++)
            {
                string hid = heroes[i];
                var row = ArtCatalog.Actor(hid);
                var card = MakeImage(selectedHeroId == hid ? "preserved-ui__card_selected" : "preserved-ui__card_normal",
                    pageRoot, new Vector2(0.5f, 0.5f), new Vector2((i - 1) * 320, 18), new Vector2(288, 304), true);
                card.raycastTarget = true;
                var btn = card.gameObject.AddComponent<Button>();
                btn.targetGraphic = card;
                btn.onClick.AddListener(() => { selectedHeroId = hid; ShowLobbyPage(); });
                MakeImage(row.staticArt, card.transform, new Vector2(0.5f, 0.5f), new Vector2(0, 24), new Vector2(210, 210), false);
                var heroLbl = MakeLabel(row.name + (selectedHeroId == hid ? " · 出战" : ""), card.transform, new Vector2(0.5f, 0.5f), new Vector2(0, -118), new Vector2(260, 46), 24);
                if (selectedHeroId == hid) heroLbl.color = new Color(0.99f, 0.96f, 0.85f);
            }

            // 房间词缀选择（克制扩展，增加复玩策略）
            MakeButton(HasAffix("affix_festive_bounty") ? "词缀：招财灯会 ✓" : "词缀：招财灯会",
                pageRoot, new Vector2(0.5f, 0f), new Vector2(-350, 322), new Vector2(316, 56), () => ToggleAffix("affix_festive_bounty"), !HasAffix("affix_festive_bounty"));
            MakeButton(HasAffix("affix_swift_wind") ? "词缀：乘风御剑 ✓" : "词缀：乘风御剑",
                pageRoot, new Vector2(0.5f, 0f), new Vector2(0, 322), new Vector2(316, 56), () => ToggleAffix("affix_swift_wind"), !HasAffix("affix_swift_wind"));
            MakeButton(HasAffix("affix_boss_rush") ? "词缀：万妖来朝 ✓" : "词缀：万妖来朝",
                pageRoot, new Vector2(0.5f, 0f), new Vector2(350, 322), new Vector2(316, 56), () => ToggleAffix("affix_boss_rush"), !HasAffix("affix_boss_rush"));

            // 核心多人与商业化入口按钮
            MakeButton("单人秒开镇妖", pageRoot, new Vector2(0.5f, 0f), new Vector2(-580, 232), new Vector2(276, 68), () => StartQuickMatch("solo"), false);
            MakeButton("创建开黑房间", pageRoot, new Vector2(0.5f, 0f), new Vector2(-290, 232), new Vector2(276, 68), () => StartQuickMatch("coop"), false);
            MakeButton("公开开黑房", pageRoot, new Vector2(0.5f, 0f), new Vector2(0, 232), new Vector2(276, 68), OpenRoomListPage, true);
            MakeButton("良心外观商城", pageRoot, new Vector2(0.5f, 0f), new Vector2(290, 232), new Vector2(276, 68), OpenShopPage, true);
            MakeButton("永不过期战令", pageRoot, new Vector2(0.5f, 0f), new Vector2(580, 232), new Vector2(276, 68), OpenTravelPassPage, true);

            // 房码输入直连开黑条
            var codeField = MakeInputField("输入好友6位房码…", joinRoomCodeInput, pageRoot, new Vector2(0.5f, 0f), new Vector2(-150, 152), new Vector2(340, 56));
            codeField.onValueChanged.AddListener(v => joinRoomCodeInput = (v ?? "").Trim().ToUpperInvariant());
            MakeButton("房码加入开黑", pageRoot, new Vector2(0.5f, 0f), new Vector2(180, 152), new Vector2(280, 60), () => JoinRoomByCode(joinRoomCodeInput), false);

            // 若当前已创建/加入房间，展示房码、队员名单、全队共享主题横幅与一键发车
            if (activeRoom != null)
            {
                var roomBar = MakeImage("preserved-ui__section_plate", pageRoot, new Vector2(0.5f, 0f), new Vector2(0, 64), new Vector2(1380, 92), true);
                string membersDesc = "";
                if (activeRoom.members != null)
                {
                    for (int m = 0; m < activeRoom.members.Length; m++)
                    {
                        if (m > 0) membersDesc += "、";
                        membersDesc += activeRoom.members[m].nickname;
                    }
                }
                string themeDesc = string.IsNullOrEmpty(activeRoom.sharedByPlayerId)
                    ? ("队员：" + membersDesc)
                    : ("共享主题：" + activeRoom.sharedRoomThemeId + " · 队员：" + membersDesc);
                MakeLabel("房间码：" + activeRoom.roomCode + "  |  人数：" + (activeRoom.members != null ? activeRoom.members.Length : 1) + "/" + activeRoom.maxPlayers + "\n" + themeDesc,
                    roomBar.transform, new Vector2(0.5f, 0.5f), new Vector2(-240, 0), new Vector2(760, 82), 18);
                MakeButton("刷新队伍", roomBar.transform, new Vector2(1f, 0.5f), new Vector2(-430, 0), new Vector2(140, 58), RefreshActiveRoom);
                MakeButton("邀请好友", roomBar.transform, new Vector2(1f, 0.5f), new Vector2(-270, 0), new Vector2(150, 58), () =>
                {
                    platform.InviteFriend(activeRoom.roomCode, "来《一符镇万妖》一起开黑镇妖！", (_, msg) => { SetBanner(msg); ShowLobbyPage(); });
                });
                bool isHost = loginState == null || string.IsNullOrEmpty(activeRoom.hostPlayerId) || activeRoom.hostPlayerId == loginState.profile.playerId;
                string startLabel = activeRoom.status == "in_battle" ? "进入战斗" : (isHost ? "立即开战" : "等待房主开战");
                MakeButton(startLabel, roomBar.transform, new Vector2(1f, 0.5f), new Vector2(-95, 0), new Vector2(165, 58), LaunchRoomIntoBattle, !isHost && activeRoom.status != "in_battle");
            }
            else if (loginState != null && YifuMonetizationGuard.ShouldShowVoluntaryRewardEntry(
                loginState.monetizationPolicy, platform.SupportsVoluntaryRewardedAds, loginState.profile.hasPermanentAdFree))
            {
                string adLabel = loginState.profile.hasPermanentAdFree ? "免广告特权 · 直领招财礼袋" : "自愿观影 · 领招财灵币（纯外观）";
                MakeButton(adLabel, pageRoot, new Vector2(0.5f, 0f), new Vector2(0, 66), new Vector2(460, 64), ClaimVoluntaryReward);
            }

            UnifiedInputController.FocusFirstSelectable(pageRoot);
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
                maxPlayers = mode == "solo" ? 1 : 5,
                heroId = selectedHeroId,
                affixes = selectedAffixes.ToArray()
            }, (resp, err) =>
            {
                if (resp == null || !resp.ok)
                {
                    SetBanner("建房失败：" + err);
                    ShowLobbyPage();
                    return;
                }
                activeRoom = resp.room;
                if (mode == "solo")
                {
                    LaunchRoomIntoBattle();
                }
                else
                {
                    SetBanner("开黑房创建成功！房码：" + activeRoom.roomCode);
                    ShowLobbyPage();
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
            if (loginState == null) return;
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

        private bool IsOwned(string itemId)
        {
            if (shopState == null || shopState.ownedItemIds == null) return false;
            for (int i = 0; i < shopState.ownedItemIds.Length; i++)
                if (shopState.ownedItemIds[i] == itemId) return true;
            return false;
        }

        private void RenderShopPage()
        {
            ResetPage(false);
            var panel = MakeImage("preserved-ui__panel_main", pageRoot, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1600, 940), true);
            MakeLabel("良心纯外观直购商城（严守 0 数值 / 0 抽卡 / 透明标价） · 招财灵币：" + shopState.festiveCoins,
                panel.transform, new Vector2(0.5f, 1f), new Vector2(0, -52), new Vector2(1260, 52), 26);
            MakeButton("返回大厅", panel.transform, new Vector2(0f, 1f), new Vector2(130, -52), new Vector2(180, 56), ShowLobbyPage);

            int shown = 0;
            if (shopState.items != null)
            {
                for (int i = 0; i < shopState.items.Length && shown < 8; i++)
                {
                    var item = shopState.items[i];
                    if (!YifuMonetizationGuard.ValidateCatalogItem(item, out _)) continue;
                    int col = shown % 4;
                    int row = shown / 4;
                    var card = MakeImage("preserved-ui__card_paper", panel.transform, new Vector2(0.5f, 0.5f),
                        new Vector2((col - 1.5f) * 365f, (0.5f - row) * 370f - 18f), new Vector2(342, 344), true);

                    if (!string.IsNullOrEmpty(item.previewSpriteId))
                    {
                        MakeImage(item.previewSpriteId, card.transform, new Vector2(0.5f, 1f), new Vector2(0, -58), new Vector2(84, 84), false);
                    }
                    MakeLabel(item.title, card.transform, new Vector2(0.5f, 1f), new Vector2(0, -124), new Vector2(310, 48), 20);
                    MakeLabel(item.description + "\n[战斗数值加成：0]", card.transform, new Vector2(0.5f, 0.5f), new Vector2(0, -24), new Vector2(304, 108), 15);

                    var captured = item;
                    bool owned = IsOwned(item.itemId);
                    bool equippable = owned && (item.category == "hero_skin" || item.category == "vfx_skin" || item.category == "room_theme");
                    if (equippable)
                    {
                        MakeButton("已拥有 · 装备", card.transform, new Vector2(0.5f, 0f), new Vector2(-68, 42), new Vector2(168, 50), () => EquipCatalogItem(captured));
                    }
                    else if (owned)
                    {
                        MakeLabel("已永久拥有", card.transform, new Vector2(0.5f, 0f), new Vector2(-68, 42), new Vector2(168, 46), 19);
                    }
                    else
                    {
                        string priceText = item.priceCoins > 0 ? (item.priceCoins + " 灵币") : ("¥" + (item.priceCentsCny / 100f).ToString("0") + " 直购");
                        bool payCoins = item.priceCoins > 0 && shopState.festiveCoins >= item.priceCoins;
                        MakeButton(priceText, card.transform, new Vector2(0.5f, 0f), new Vector2(item.supportsGifting ? -68 : 0, 42),
                            new Vector2(item.supportsGifting ? 168 : 250, 50), () => BuyCatalogItem(captured, payCoins));
                    }

                    if (item.supportsGifting)
                    {
                        MakeButton("赠好友", card.transform, new Vector2(0.5f, 0f), new Vector2(96, 42), new Vector2(118, 50), () => ShowGiftModal(captured));
                    }
                    shown++;
                }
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
            ClearModal();
            modalLayer = MakeRect("GiftModal", pageRoot, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(780, 360));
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
            Action<string> submitPurchase = receipt =>
            {
                StartCoroutine(api.Purchase(new PurchaseRequestDto
                {
                    playerId = loginState.profile.playerId,
                    itemId = item.itemId,
                    payWithCoins = payWithCoins,
                    platformReceipt = receipt
                }, (resp, err) =>
                {
                    if (resp == null || !resp.ok)
                    {
                        SetBanner("购买失败：" + err);
                        OpenShopPage();
                        return;
                    }
                    loginState.profile = resp.profile;
                    SetBanner("已获得【" + item.title + "】（0 战斗数值加成）");
                    OpenShopPage();
                }));
            };

            if (payWithCoins) submitPurchase("coins");
            else platform.PurchaseProduct(item.itemId, item.priceCentsCny, res => { if (res.success) submitPurchase(res.receipt); });
        }

        private void OpenTravelPassPage()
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
            }));
        }

        private void RenderTravelPassPage()
        {
            ResetPage(false);
            var panel = MakeImage("preserved-ui__panel_main", pageRoot, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1520, 880), true);
            MakeLabel(passState.title + " · 永不过期（绝不赛季清零） · 当前经验：" + passState.currentXp,
                panel.transform, new Vector2(0.5f, 1f), new Vector2(0, -56), new Vector2(1020, 56), 25);
            MakeButton("返回大厅", panel.transform, new Vector2(0f, 1f), new Vector2(130, -56), new Vector2(180, 58), ShowLobbyPage);

            if (!passState.unlocked)
            {
                MakeButton("解锁典藏（¥18 永不过期）", panel.transform, new Vector2(1f, 1f), new Vector2(-180, -56), new Vector2(290, 58), () =>
                {
                    platform.PurchaseProduct("travel_pass_spring_v1", 1800, res =>
                    {
                        if (!res.success) return;
                        StartCoroutine(api.Purchase(new PurchaseRequestDto
                        {
                            playerId = loginState.profile.playerId,
                            itemId = "travel_pass_spring_v1",
                            payWithCoins = false,
                            platformReceipt = res.receipt
                        }, (resp, err) =>
                        {
                            if (resp != null && resp.ok) loginState.profile = resp.profile;
                            SetBanner(string.IsNullOrEmpty(err) ? "已永久解锁新春游历通行证（永不过期）" : ("解锁失败：" + err));
                            OpenTravelPassPage();
                        }));
                    });
                });
            }

            if (passState.tiers != null)
            {
                for (int i = 0; i < passState.tiers.Length; i++)
                {
                    var tier = passState.tiers[i];
                    var row = MakeImage("preserved-ui__list_row", panel.transform, new Vector2(0.5f, 1f),
                        new Vector2(0, -160 - i * 126), new Vector2(1360, 108), true);
                    MakeLabel("Lv." + tier.level + " (需 " + tier.requiredXp + " 经验)\n免费：" + tier.freeRewardTitle + "  |  典藏：" + tier.paidRewardTitle,
                        row.transform, new Vector2(0f, 0.5f), new Vector2(460, 0), new Vector2(860, 92), 20);
                    int lvl = tier.level;
                    MakeButton("领免费", row.transform, new Vector2(1f, 0.5f), new Vector2(-280, 0), new Vector2(160, 60), () => ClaimPassLevel(lvl, false));
                    MakeButton("领典藏", row.transform, new Vector2(1f, 0.5f), new Vector2(-100, 0), new Vector2(160, 60), () => ClaimPassLevel(lvl, true));
                }
            }
            UnifiedInputController.FocusFirstSelectable(pageRoot);
        }

        private void ClaimPassLevel(int level, bool paidTrack)
        {
            if (loginState == null) return;
            StartCoroutine(api.ClaimTravelPass(new ClaimPassRequestDto
            {
                playerId = loginState.profile.playerId,
                level = level,
                paidTrack = paidTrack
            }, (_, err) =>
            {
                SetBanner(string.IsNullOrEmpty(err) ? ("已领取游历通行证 Lv." + level + " 奖励") : ("领取提示：" + err));
                OpenTravelPassPage();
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
                            loginState.profile.festiveCoins = resp.totalFestiveCoins;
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

            // 1. 明亮日光道家春节庭院石板无缝地面（Yifu/GroundUnlit 跨 D3D12/D3D11/WebGL/移动端零粉屏）
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "BattleGround";
            quad.transform.SetParent(battleWorld.transform, false);
            quad.transform.position = new Vector3(0, 0, 5);
            quad.transform.localScale = new Vector3(220, 220, 1);
            repeatedGround = quad.transform;
            if (groundMat == null)
            {
                var groundTex = ArtCatalog.Texture("env_battle_ground_01");
                groundMat = ArtCatalog.CreateGroundMaterial(groundTex, new Vector2(44, 44));
            }
            quad.GetComponent<MeshRenderer>().sharedMaterial = groundMat;
            Destroy(quad.GetComponent<Collider>());

            // 2. 庭院中央太极八卦招财石阵（原点视觉地标）
            SpawnWorldSprite("ArenaCenterPlaza", "env_battle_arena_center_plaza", new Vector3(0f, 0f, 4.5f), 1.05f, -500, Color.white);

            // 3. 庭院石灯笼柱（内圈 4 座对称环绕太极阵 + 外圈 8 座形成清晰空间参照与走位景深）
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
                SpawnWorldSprite("PillarShadow_" + i, "soft_shadow", new Vector3(pos.x, pos.y - 0.1f, 0.2f), 0.72f, -400, new Color(0.28f, 0.22f, 0.14f, 0.36f));
                int order = 1000 - Mathf.RoundToInt(pos.y * 100f);
                SpawnWorldSprite("LanternPillar_" + i, "env_battle_prop_lantern_pillar", new Vector3(pos.x, pos.y, 0f), 0.30f, order, Color.white);
            }
        }

        private SpriteRenderer SpawnWorldSprite(string name, string spriteId, Vector3 pos, float scale, int sortingOrder, Color tint)
        {
            var go = new GameObject(name, typeof(SpriteRenderer));
            go.transform.SetParent(battleWorld.transform, false);
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * scale;
            var sr = go.GetComponent<SpriteRenderer>();
            ArtCatalog.ApplySprite(sr, spriteId);
            sr.color = tint;
            sr.sortingOrder = sortingOrder;
            return sr;
        }

        private void BuildBattleHud()
        {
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

            // B. 顶部居中：波次 / 时间 / 击破 / 灵币横幅 + 奇遇/队友副提示
            var wavePill = MakeImage("preserved-ui__panel_main", pageRoot, new Vector2(0.5f, 1f), new Vector2(0, -52), new Vector2(560, 74), true);
            battleWaveText = MakeLabel("第 1 波 · 00:00 · 击破 0 · 灵币 0", wavePill.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520, 46), 22);

            battleSquadStatusText = MakeLabel("", pageRoot, new Vector2(0.5f, 1f), new Vector2(0, -108), new Vector2(780, 32), 18);
            battleThemeBannerText = MakeLabel("", pageRoot, new Vector2(0.5f, 1f), new Vector2(0, -138), new Vector2(780, 30), 17);

            // C. 右上：断线重连 & 随时撤离结算（充足宽幅，文字不与两侧灯笼/中国结重叠）
            MakeButton("断线重连", pageRoot, new Vector2(1f, 1f), new Vector2(-380, -54), new Vector2(188, 62), ReconnectBattle, true);
            MakeButton("撤离结算", pageRoot, new Vector2(1f, 1f), new Vector2(-148, -54), new Vector2(252, 68), () =>
            {
                wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "extract_now", seq = ++inputSeq }));
            }, false);

            // D. 左下：太极虚拟摇杆视觉指示（实时响应 WASD / 鼠标触控拖动）
            var joyRing = MakeImage("preserved-ui__portrait_ring", pageRoot, new Vector2(0f, 0f), new Vector2(118, 122), new Vector2(154, 154), false);
            joyRing.color = new Color(1f, 1f, 1f, 0.88f);
            var thumb = MakeImage("preserved-ui__badge_taiji", joyRing.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(74, 74), false);
            joystickThumb = thumb.rectTransform;
            var joyHint = MakeLabel("WASD / 拖动移动", pageRoot, new Vector2(0f, 0f), new Vector2(118, 28), new Vector2(210, 30), 18);
            joyHint.color = new Color(0.16f, 0.24f, 0.18f);

            // E. 右下：道法技能栏（1 个可点击/空格施放的本命符法大招 + 4 个自动施放道法槽 + 6 个被动心法徽章）
            var skillDock = MakeRect("BattleSkillDock", pageRoot, new Vector2(1f, 0f), new Vector2(-318, 114), new Vector2(604, 210));

            // 联机快捷表情放在技能栏右上角外侧，避免遮挡技能位
            MakeButton("发元宝表情", skillDock, new Vector2(1f, 1f), new Vector2(-92, 18), new Vector2(184, 52), () =>
            {
                wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "emote", seq = ++inputSeq, emoteId = "emote_spring_lantern" }));
            }, true);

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
                        battleThemeBannerText.text = env.emoteEvent.nickname + " 发送联机表情：" + env.emoteEvent.emoteId;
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

            // 顶部居中：波次 / 时长 / 击破 / 招财灵币
            if (battleWaveText != null)
            {
                int sec = Mathf.Max(0, Mathf.FloorToInt(snap.elapsedSec));
                string mmss = (sec / 60).ToString("00") + ":" + (sec % 60).ToString("00");
                int coins = myPlayer != null ? myPlayer.coinsCollected : 0;
                battleWaveText.text = "第 " + snap.wave + " 波" + (snap.endlessMode ? " [无尽]" : "") +
                    "  ·  " + mmss + "  ·  击破 " + snap.totalKills + "  ·  灵币 " + coins;
            }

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
                    battleHeroNameText.text = hRow.name + " · Lv." + snap.teamLevel;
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
                float xpRatio = snap.nextLevelXp > 0 ? Mathf.Clamp01((float)snap.teamXp / snap.nextLevelXp) : 0f;
                if (battleXpFill != null) battleXpFill.fillAmount = xpRatio;
                if (battleXpText != null) battleXpText.text = "修为 " + snap.teamXp + " / " + snap.nextLevelXp;

                UpdateSkillBarFromPlayer(myPlayer);
            }

            // 共享春节主题视觉氛围（0 数值加成）：任一队友拥有时在两侧点亮道家红灯笼与流苏
            if (snap.roomThemeId == "theme_spring_golden_courtyard" && springLanternDecorRoot == null)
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
            if (battleThemeBannerText != null && !string.IsNullOrEmpty(snap.sharedByPlayerId))
            {
                battleThemeBannerText.text = "全队共享节日氛围：" + snap.roomThemeId + "（0 数值加成 · 由 " + snap.sharedByPlayerId + " 共享）";
            }

            // 1. 同步 1~4 名玩家真实 44 帧 ArtActor + 脚底柔影 + 倒地互救圈
            var squadSummary = "";
            if (snap.players != null)
            {
                for (int i = 0; i < snap.players.Length; i++)
                {
                    var p = snap.players[i];
                    if (!playerActors.TryGetValue(p.playerId, out var actor))
                    {
                        actor = SpawnArtActor(p.heroId, new Vector2(p.x, p.y));
                        AttachGroundShadow(actor.transform, 0.55f);
                        playerActors[p.playerId] = actor;
                    }
                    actor.transform.position = new Vector3(p.x, p.y, 0);
                    actor.walking = p.moving && !p.downed;
                    var sr = actor.GetComponent<SpriteRenderer>();
                    if (sr != null)
                    {
                        sr.flipX = p.facingLeft;
                        sr.color = p.downed ? new Color(1f, 0.55f, 0.55f, 0.72f) : Color.white;
                    }

                    if (p.downed)
                    {
                        if (!reviveRings.TryGetValue(p.playerId, out var ring))
                        {
                            ring = SpawnWorldSprite("ReviveRing_" + p.playerId, "fx_gravity_well", new Vector3(p.x, p.y, 0), 1.4f, 800, new Color(0.35f, 0.95f, 0.55f, 0.65f));
                            reviveRings[p.playerId] = ring;
                        }
                        ring.transform.position = new Vector3(p.x, p.y, 0);
                        squadSummary += p.nickname + "[倒地·靠近复活 " + Mathf.RoundToInt(p.reviveProgress * 100f) + "%]  ";
                    }
                    else
                    {
                        if (reviveRings.TryGetValue(p.playerId, out var ring))
                        {
                            if (ring != null) Destroy(ring.gameObject);
                            reviveRings.Remove(p.playerId);
                        }
                        if (snap.players.Length > 1)
                            squadSummary += p.nickname + " HP:" + p.hp + "/" + p.maxHp + "  ";
                    }

                    if (myPlayer != null && p.playerId == myPlayer.playerId)
                    {
                        mainCam.transform.position = new Vector3(p.x, p.y, -10);
                        if (repeatedGround != null)
                            repeatedGround.position = new Vector3(Mathf.Floor(p.x / 5f) * 5f, Mathf.Floor(p.y / 5f) * 5f, 5);
                    }
                }
            }

            // 2. 同步联机奇遇祭坛（Co-op Shrines）
            var seenShrines = new HashSet<string>();
            if (snap.shrines != null)
            {
                for (int i = 0; i < snap.shrines.Length; i++)
                {
                    var sh = snap.shrines[i];
                    seenShrines.Add(sh.shrineId);
                    if (!shrineViews.TryGetValue(sh.shrineId, out var sr))
                    {
                        sr = SpawnWorldSprite("Shrine_" + sh.shrineId, "fx_gravity_well", new Vector3(sh.x, sh.y, 0), 1.25f, 820, new Color(0.95f, 0.72f, 0.25f, 0.85f));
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
            var staleShrines = new List<string>();
            foreach (var kv in shrineViews) if (!seenShrines.Contains(kv.Key)) staleShrines.Add(kv.Key);
            for (int i = 0; i < staleShrines.Count; i++)
            {
                if (shrineViews[staleShrines[i]] != null) Destroy(shrineViews[staleShrines[i]].gameObject);
                shrineViews.Remove(staleShrines[i]);
            }
            if (battleSquadStatusText != null) battleSquadStatusText.text = squadSummary;

            // 3. 同步妖魔与首领实体（含脚底柔影与受伤血条）
            var seenMonsters = new HashSet<long>();
            if (snap.monsters != null)
            {
                for (int i = 0; i < snap.monsters.Length; i++)
                {
                    var m = snap.monsters[i];
                    seenMonsters.Add(m.entityId);
                    if (!monsterActors.TryGetValue(m.entityId, out var actor))
                    {
                        actor = SpawnArtActor(m.actorId, new Vector2(m.x, m.y));
                        AttachGroundShadow(actor.transform, m.isBoss ? 0.95f : 0.45f);
                        monsterActors[m.entityId] = actor;
                    }
                    actor.transform.position = new Vector3(m.x, m.y, 0);
                    actor.walking = true;
                    var sr = actor.GetComponent<SpriteRenderer>();
                    if (sr != null) sr.flipX = m.facingLeft;
                    SyncMonsterHpBar(m, actor.transform);
                }
            }
            RemoveMissingActors(monsterActors, seenMonsters);
            RemoveMissingTransforms(monsterHpBars, seenMonsters);

            // 4. 同步符法弹体（带方向旋转）与掉落物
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
            var weapons = new List<PlayerAbilityViewDto>();
            var passives = new List<PlayerAbilityViewDto>();
            if (p.activeAbilities != null)
            {
                for (int i = 0; i < p.activeAbilities.Length; i++)
                {
                    var ab = p.activeAbilities[i];
                    if (ab == null || string.IsNullOrEmpty(ab.abilityId)) continue;
                    if (ab.category == "passive") passives.Add(ab);
                    else weapons.Add(ab);
                }
            }

            if (weapons.Count > 0)
            {
                for (int i = 0; i < weaponSlots.Count; i++)
                {
                    if (i < weapons.Count)
                    {
                        var w = weapons[i];
                        ApplySkillSlot(weaponSlots[i], w.iconId, "Lv." + w.level, w.title, w.cooldownRatio, true);
                    }
                    else
                    {
                        ApplySkillSlot(weaponSlots[i], null, "", "待领悟", 0f, false);
                    }
                }
            }

            for (int i = 0; i < passiveSlots.Count; i++)
            {
                if (i < passives.Count)
                {
                    var pa = passives[i];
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

        private void AttachGroundShadow(Transform actorTransform, float scale)
        {
            var shadow = new GameObject("GroundShadow", typeof(SpriteRenderer));
            shadow.transform.SetParent(actorTransform, false);
            shadow.transform.localPosition = new Vector3(0f, -0.02f, 0.05f);
            shadow.transform.localScale = Vector3.one * scale;
            var sr = shadow.GetComponent<SpriteRenderer>();
            ArtCatalog.ApplySprite(sr, "soft_shadow");
            sr.color = new Color(0.24f, 0.20f, 0.14f, 0.40f);
            sr.sortingOrder = 100;
        }

        private void SyncMonsterHpBar(BattleMonsterViewDto m, Transform actorTransform)
        {
            if (m.maxHp <= 0 || (!m.isBoss && m.hp >= m.maxHp))
            {
                if (monsterHpBars.TryGetValue(m.entityId, out var existing) && existing != null)
                    existing.gameObject.SetActive(false);
                return;
            }
            if (!monsterHpBars.TryGetValue(m.entityId, out var barRoot) || barRoot == null)
            {
                var go = new GameObject("HpBar_" + m.entityId);
                go.transform.SetParent(battleWorld.transform, false);
                var bg = new GameObject("Bg", typeof(SpriteRenderer));
                bg.transform.SetParent(go.transform, false);
                var bgSr = bg.GetComponent<SpriteRenderer>();
                ArtCatalog.ApplySprite(bgSr, "flash_white");
                bgSr.color = new Color(0.15f, 0.12f, 0.10f, 0.78f);
                bgSr.sortingOrder = 1900;
                bg.transform.localScale = new Vector3(m.isBoss ? 1.55f : 0.85f, m.isBoss ? 0.15f : 0.10f, 1f);

                var fill = new GameObject("Fill", typeof(SpriteRenderer));
                fill.transform.SetParent(go.transform, false);
                var fillSr = fill.GetComponent<SpriteRenderer>();
                ArtCatalog.ApplySprite(fillSr, "flash_white");
                fillSr.color = m.isBoss ? new Color(0.95f, 0.62f, 0.16f, 0.96f) : new Color(0.88f, 0.25f, 0.20f, 0.95f);
                fillSr.sortingOrder = 1901;
                barRoot = go.transform;
                monsterHpBars[m.entityId] = barRoot;
            }
            barRoot.gameObject.SetActive(true);
            barRoot.position = new Vector3(m.x, m.y + (m.isBoss ? 2.15f : 1.18f), 0f);
            float ratio = Mathf.Clamp01((float)m.hp / m.maxHp);
            float fullW = m.isBoss ? 1.48f : 0.80f;
            var fillTf = barRoot.Find("Fill");
            if (fillTf != null)
            {
                fillTf.localScale = new Vector3(fullW * ratio, m.isBoss ? 0.11f : 0.07f, 1f);
                fillTf.localPosition = new Vector3(-(fullW * (1f - ratio)) * 0.5f, 0f, 0f);
            }
        }

        private ArtActor SpawnArtActor(string actorId, Vector2 pos)
        {
            var prefab = Resources.Load<GameObject>("DaoActors/" + actorId);
            GameObject go = prefab != null ? Instantiate(prefab) : new GameObject(actorId, typeof(SpriteRenderer), typeof(ArtActor));
            go.transform.SetParent(battleWorld.transform, false);
            go.transform.position = pos;
            var actor = go.GetComponent<ArtActor>();
            actor.actorId = actorId;
            return actor;
        }

        private void SyncSimpleSprites(BattleProjectileViewDto[] items, Dictionary<long, SpriteRenderer> pool)
        {
            var seen = new HashSet<long>();
            if (items != null)
            {
                for (int i = 0; i < items.Length; i++)
                {
                    var it = items[i];
                    seen.Add(it.entityId);
                    if (!pool.TryGetValue(it.entityId, out var sr))
                    {
                        sr = SpawnWorldSprite("Proj_" + it.entityId, it.spriteId, new Vector3(it.x, it.y, 0), 0.52f, 1500, Color.white);
                        pool[it.entityId] = sr;
                    }
                    sr.transform.position = new Vector3(it.x, it.y, 0);
                    if (Mathf.Abs(it.vx) > 0.01f || Mathf.Abs(it.vy) > 0.01f)
                    {
                        float deg = Mathf.Atan2(it.vy, it.vx) * Mathf.Rad2Deg - 45f;
                        sr.transform.rotation = Quaternion.Euler(0f, 0f, deg);
                    }
                }
            }
            RemoveMissingRenderers(pool, seen);
        }

        private void SyncPickupSprites(BattlePickupViewDto[] items, Dictionary<long, SpriteRenderer> pool)
        {
            var seen = new HashSet<long>();
            if (items != null)
            {
                for (int i = 0; i < items.Length; i++)
                {
                    var it = items[i];
                    seen.Add(it.entityId);
                    if (!pool.TryGetValue(it.entityId, out var sr))
                    {
                        sr = SpawnWorldSprite("Pickup_" + it.entityId, it.spriteId, new Vector3(it.x, it.y, 0), 0.42f, 900, Color.white);
                        pool[it.entityId] = sr;
                    }
                    sr.transform.position = new Vector3(it.x, it.y, 0);
                }
            }
            RemoveMissingRenderers(pool, seen);
        }

        private static void RemoveMissingActors(Dictionary<long, ArtActor> pool, HashSet<long> seen)
        {
            var stale = new List<long>();
            foreach (var kv in pool) if (!seen.Contains(kv.Key)) stale.Add(kv.Key);
            for (int i = 0; i < stale.Count; i++)
            {
                if (pool[stale[i]] != null) Destroy(pool[stale[i]].gameObject);
                pool.Remove(stale[i]);
            }
        }

        private static void RemoveMissingTransforms(Dictionary<long, Transform> pool, HashSet<long> seen)
        {
            var stale = new List<long>();
            foreach (var kv in pool) if (!seen.Contains(kv.Key)) stale.Add(kv.Key);
            for (int i = 0; i < stale.Count; i++)
            {
                if (pool[stale[i]] != null) Destroy(pool[stale[i]].gameObject);
                pool.Remove(stale[i]);
            }
        }

        private static void RemoveMissingRenderers(Dictionary<long, SpriteRenderer> pool, HashSet<long> seen)
        {
            var stale = new List<long>();
            foreach (var kv in pool) if (!seen.Contains(kv.Key)) stale.Add(kv.Key);
            for (int i = 0; i < stale.Count; i++)
            {
                if (pool[stale[i]] != null) Destroy(pool[stale[i]].gameObject);
                pool.Remove(stale[i]);
            }
        }

        private void ShowUpgradeModal(UpgradeOfferViewDto offer)
        {
            if (!HasValidUpgradeOffer(offer)) return;
            ClearModal();
            activeModalKind = "upgrade";
            modalLayer = MakeRect("UpgradeModal", pageRoot, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1320, 680));
            var bg = MakeImage("preserved-ui__panel_main", modalLayer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1320, 680), true);
            var titlePlate = MakeImage("preserved-ui__title_plate", bg.transform, new Vector2(0.5f, 1f), new Vector2(0, 6), new Vector2(420, 82), true);
            var titleTxt = MakeLabel("道法精进", titlePlate.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(260, 48), 28);
            titleTxt.color = new Color(0.99f, 0.96f, 0.85f);
            MakeLabel("团队修为突破 Lv." + offer.teamLevel + " · 请选择一道符法（选卡期间已暂停妖魔进攻）",
                bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -76), new Vector2(1020, 44), 22);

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
            ClearModal();
            activeModalKind = "boss";
            modalLayer = MakeRect("BossChoiceModal", pageRoot, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960, 420));
            var bg = MakeImage("preserved-ui__panel_main", modalLayer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960, 420), true);
            MakeLabel("玄坛石尊已镇伏！是否继续挑战无尽镇妖模式？", bg.transform, new Vector2(0.5f, 0.5f), new Vector2(0, 70), new Vector2(860, 90), 28);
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
            ClearModal();
            activeModalKind = "settlement";
            modalLayer = MakeRect("SettlementModal", pageRoot, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1180, 640));
            var bg = MakeImage("preserved-ui__panel_main", modalLayer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1180, 640), true);

            string titleLabel = summary.result == "victory" ? "镇妖告捷" : (summary.result == "extracted" ? "平安撤离" : "暂退休整");
            var titlePlate = MakeImage("preserved-ui__title_plate", bg.transform, new Vector2(0.5f, 1f), new Vector2(0, 6), new Vector2(420, 82), true);
            var plateTxt = MakeLabel(titleLabel, titlePlate.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(260, 48), 28);
            plateTxt.color = new Color(0.99f, 0.96f, 0.85f);

            MakeLabel("波次 " + summary.wavesCleared + "  ·  击破妖魔 " + summary.totalKills + "  ·  用时 " + summary.durationSec + " 秒",
                bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -82), new Vector2(1020, 52), 25);

            var hRow = ArtCatalog.Actor(selectedHeroId);
            MakeImage(hRow.staticArt, bg.transform, new Vector2(0f, 0.5f), new Vector2(180, -8), new Vector2(230, 230), false);

            string detail = "";
            bool compact = summary.players != null && summary.players.Length >= 3;
            if (summary.players != null)
            {
                for (int i = 0; i < summary.players.Length; i++)
                {
                    var r = summary.players[i];
                    if (compact)
                    {
                        detail += (r.isMvp ? "[MVP] " : "") + r.nickname +
                                  " · 击杀 " + r.kills + " · 互救 " + r.revivesAssisted +
                                  " · 战令+" + r.passXpEarned + " · 灵币+" + r.festiveCoins + "\n";
                    }
                    else
                    {
                        detail += (r.isMvp ? "[MVP] " : "") + r.nickname + "\n" +
                                  "击杀 " + r.kills + "  ·  互救 " + r.revivesAssisted + "  ·  奇遇 " + r.shrinesCompleted + "\n" +
                                  "永不过期战令经验 +" + r.passXpEarned + "  ·  招财灵币 +" + r.festiveCoins + "\n\n";
                    }
                }
            }
            var statPlate = MakeImage("preserved-ui__card_paper", bg.transform, new Vector2(1f, 0.5f), new Vector2(-415, -8), new Vector2(730, 290), true);
            var statLbl = MakeLabel(detail.TrimEnd(), statPlate.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(680, 250), compact ? 18 : 21);
            statLbl.resizeTextForBestFit = true;
            statLbl.resizeTextMinSize = 13;
            statLbl.resizeTextMaxSize = compact ? 19 : 21;

            MakeButton("返回大厅", bg.transform, new Vector2(0.5f, 0f), new Vector2(0, 74), new Vector2(340, 74), () =>
            {
                wsClient.Disconnect();
                activeRoom = null;
                RefreshProfileAndShowLobby();
            }, false);
            UnifiedInputController.FocusFirstSelectable(modalLayer);
        }

        private void ClearModal()
        {
            if (modalLayer != null) Destroy(modalLayer.gameObject);
            modalLayer = null;
            activeModalKind = "";
        }

        private bool HasAffix(string id) => selectedAffixes.Contains(id);
        private void ToggleAffix(string id)
        {
            if (selectedAffixes.Contains(id)) selectedAffixes.Remove(id);
            else if (selectedAffixes.Count < 2) selectedAffixes.Add(id);
            ShowLobbyPage();
        }
        private void SetBanner(string msg) { statusBanner = msg; }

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
            btn.onClick.AddListener(onClick);
            float padX = useSecondary ? 56f : 112f;
            var txt = MakeLabel(label, img.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(Mathf.Max(64f, size.x - padX), size.y - 10f), size.x < 190f ? 18 : 20);
            txt.resizeTextForBestFit = true;
            txt.resizeTextMinSize = 14;
            txt.resizeTextMaxSize = size.x < 190f ? 18 : 21;
            txt.color = useSecondary ? new Color(0.11f, 0.24f, 0.19f) : new Color(0.99f, 0.96f, 0.86f);
            return btn;
        }

        private void OnDestroy()
        {
            if (wsClient != null) wsClient.Disconnect();
            if (groundMat != null) Destroy(groundMat);
        }
    }
}
