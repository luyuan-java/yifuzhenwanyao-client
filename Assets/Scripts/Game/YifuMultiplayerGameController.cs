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
        private bool inBattle;
        private readonly Dictionary<string, ArtActor> playerActors = new Dictionary<string, ArtActor>();
        private readonly Dictionary<string, SpriteRenderer> reviveRings = new Dictionary<string, SpriteRenderer>();
        private readonly Dictionary<long, ArtActor> monsterActors = new Dictionary<long, ArtActor>();
        private readonly Dictionary<long, SpriteRenderer> projectileViews = new Dictionary<long, SpriteRenderer>();
        private readonly Dictionary<long, SpriteRenderer> pickupViews = new Dictionary<long, SpriteRenderer>();
        private readonly Dictionary<string, SpriteRenderer> shrineViews = new Dictionary<string, SpriteRenderer>();
        private Text battleHudText;
        private Text battleThemeBannerText;
        private Text battleSquadStatusText;
        private GameObject springLanternDecorRoot;
        private RectTransform modalLayer;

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
            mainCam.backgroundColor = new Color(0.92f, 0.89f, 0.79f);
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
            if (inBattle && wsClient != null && wsClient.IsConnected && Time.unscaledTime >= nextInputSendTime)
            {
                nextInputSendTime = Time.unscaledTime + 0.05f;
                Vector2 move = dragInput != null ? dragInput.ReadMoveVector() : Vector2.zero;
                inputSeq++;
                wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto
                {
                    type = "input",
                    seq = inputSeq,
                    moveX = move.x,
                    moveY = move.y
                }));
            }

            if (Input.GetKeyDown(KeyCode.Escape) && !inBattle)
            {
                ShowLobbyPage();
            }
        }

        private void ResetPage(bool keepBattleWorld)
        {
            if (pageRoot != null) Destroy(pageRoot.gameObject);
            if (!keepBattleWorld) ClearBattleWorld();
            pageRoot = MakeRect("PageRoot", safeRoot, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            pageRoot.anchorMin = Vector2.zero;
            pageRoot.anchorMax = Vector2.one;
            pageRoot.offsetMin = Vector2.zero;
            pageRoot.offsetMax = Vector2.zero;
            modalLayer = null;
            springLanternDecorRoot = null;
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
                MakeLabel(row.name + (selectedHeroId == hid ? " · 出战" : ""), card.transform, new Vector2(0.5f, 0.5f), new Vector2(0, -118), new Vector2(260, 46), 25);
            }

            // 房间词缀选择（克制扩展，增加复玩策略）
            MakeButton(HasAffix("affix_festive_bounty") ? "词缀：招财灯会 ✓" : "词缀：招财灯会",
                pageRoot, new Vector2(0.5f, 0f), new Vector2(-340, 320), new Vector2(296, 56), () => ToggleAffix("affix_festive_bounty"));
            MakeButton(HasAffix("affix_swift_wind") ? "词缀：乘风御剑 ✓" : "词缀：乘风御剑",
                pageRoot, new Vector2(0.5f, 0f), new Vector2(0, 320), new Vector2(296, 56), () => ToggleAffix("affix_swift_wind"));
            MakeButton(HasAffix("affix_boss_rush") ? "词缀：万妖来朝 ✓" : "词缀：万妖来朝",
                pageRoot, new Vector2(0.5f, 0f), new Vector2(340, 320), new Vector2(296, 56), () => ToggleAffix("affix_boss_rush"));

            // 核心多人与商业化入口按钮
            MakeButton("单人秒开镇妖", pageRoot, new Vector2(0.5f, 0f), new Vector2(-500, 232), new Vector2(236, 68), () => StartQuickMatch("solo"));
            MakeButton("创建开黑房间", pageRoot, new Vector2(0.5f, 0f), new Vector2(-250, 232), new Vector2(236, 68), () => StartQuickMatch("coop"));
            MakeButton("公开开黑房列表", pageRoot, new Vector2(0.5f, 0f), new Vector2(0, 232), new Vector2(236, 68), OpenRoomListPage);
            MakeButton("良心外观商城", pageRoot, new Vector2(0.5f, 0f), new Vector2(250, 232), new Vector2(236, 68), OpenShopPage);
            MakeButton("永不过期战令", pageRoot, new Vector2(0.5f, 0f), new Vector2(500, 232), new Vector2(236, 68), OpenTravelPassPage);

            // 房码输入直连开黑条
            var codeField = MakeInputField("输入好友6位房码…", joinRoomCodeInput, pageRoot, new Vector2(0.5f, 0f), new Vector2(-130, 152), new Vector2(340, 56));
            codeField.onValueChanged.AddListener(v => joinRoomCodeInput = (v ?? "").Trim().ToUpperInvariant());
            MakeButton("房码加入开黑", pageRoot, new Vector2(0.5f, 0f), new Vector2(180, 152), new Vector2(240, 58), () => JoinRoomByCode(joinRoomCodeInput));

            // 若当前已创建/加入房间，展示房码、刷新、全队共享主题横幅与一键发车
            if (activeRoom != null)
            {
                var roomBar = MakeImage("preserved-ui__section_plate", pageRoot, new Vector2(0.5f, 0f), new Vector2(0, 64), new Vector2(1380, 92), true);
                string themeDesc = string.IsNullOrEmpty(activeRoom.sharedByPlayerId)
                    ? "默认道家庭院"
                    : ("全队共享春节主题：" + activeRoom.sharedRoomThemeId + "（0 数值 · 分享者 " + activeRoom.sharedByPlayerId + "）");
                MakeLabel("房间码：" + activeRoom.roomCode + "  |  人数：" + (activeRoom.members != null ? activeRoom.members.Length : 1) + "/" + activeRoom.maxPlayers + "\n" + themeDesc,
                    roomBar.transform, new Vector2(0.5f, 0.5f), new Vector2(-240, 0), new Vector2(760, 82), 19);
                MakeButton("刷新队伍", roomBar.transform, new Vector2(1f, 0.5f), new Vector2(-430, 0), new Vector2(140, 58), RefreshActiveRoom);
                MakeButton("邀请好友", roomBar.transform, new Vector2(1f, 0.5f), new Vector2(-270, 0), new Vector2(150, 58), () =>
                {
                    platform.InviteFriend(activeRoom.roomCode, "来《一符镇万妖》一起开黑镇妖！", (_, msg) => { SetBanner(msg); ShowLobbyPage(); });
                });
                MakeButton("立即开战", roomBar.transform, new Vector2(1f, 0.5f), new Vector2(-95, 0), new Vector2(165, 58), LaunchRoomIntoBattle);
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
                maxPlayers = mode == "solo" ? 1 : 4,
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
            if (loginState == null || activeRoom == null) return;
            StartCoroutine(api.StartRoom(new StartRoomRequestDto
            {
                playerId = loginState.profile.playerId,
                roomId = activeRoom.roomId
            }, (resp, err) =>
            {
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
            battleWorld = new GameObject("YifuBattleWorld");

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "BattleGround";
            quad.transform.SetParent(battleWorld.transform, false);
            quad.transform.position = new Vector3(0, 0, 5);
            quad.transform.localScale = new Vector3(200, 200, 1);
            repeatedGround = quad.transform;
            if (groundMat == null)
            {
                var groundShader = Shader.Find("Universal Render Pipeline/Unlit")
                    ?? Shader.Find("Sprites/Default")
                    ?? Shader.Find("Unlit/Texture");
                groundMat = new Material(groundShader);
                var groundTex = ArtCatalog.Texture("env_battle_ground_01");
                groundMat.mainTexture = groundTex;
                groundMat.mainTextureScale = new Vector2(50, 50);
                if (groundMat.HasProperty("_BaseMap"))
                {
                    groundMat.SetTexture("_BaseMap", groundTex);
                    groundMat.SetTextureScale("_BaseMap", new Vector2(50, 50));
                }
            }
            quad.GetComponent<MeshRenderer>().sharedMaterial = groundMat;
            Destroy(quad.GetComponent<Collider>());

            var inputOverlay = MakeRect("TouchDragArea", pageRoot, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            inputOverlay.anchorMin = Vector2.zero;
            inputOverlay.anchorMax = Vector2.one;
            inputOverlay.offsetMin = Vector2.zero;
            inputOverlay.offsetMax = Vector2.zero;
            var hitImg = inputOverlay.gameObject.AddComponent<Image>();
            hitImg.color = Color.clear;
            hitImg.raycastTarget = true;
            dragInput = inputOverlay.gameObject.AddComponent<UnifiedInputController>();

            var hudPanel = MakeImage("preserved-ui__panel_main", pageRoot, new Vector2(0.5f, 1f), new Vector2(0, -72), new Vector2(1580, 132), true);
            battleHudText = MakeLabel("正在接入独立多人实时战斗服…", hudPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(-190, 28), new Vector2(1060, 44), 23);
            battleSquadStatusText = MakeLabel("", hudPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(-190, -6), new Vector2(1060, 34), 18);
            battleThemeBannerText = MakeLabel("", hudPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(-190, -38), new Vector2(1060, 32), 17);

            // 断线重连 & 随时撤离结算按钮
            MakeButton("断线重连", hudPanel.transform, new Vector2(1f, 0.5f), new Vector2(-335, 0), new Vector2(156, 62), ReconnectBattle);
            MakeButton("随时撤离结算", hudPanel.transform, new Vector2(1f, 0.5f), new Vector2(-140, 0), new Vector2(210, 62), () =>
            {
                wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "extract_now", seq = ++inputSeq }));
            });

            // 联机快捷表情
            MakeButton("发元宝表情", pageRoot, new Vector2(1f, 0f), new Vector2(-140, 68), new Vector2(210, 58), () =>
            {
                wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "emote", seq = ++inputSeq, emoteId = "emote_spring_lantern" }));
            });

            wsClient.Connect(wsUrl);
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
                    if (env.snapshot != null)
                    {
                        latestSnapshot = env.snapshot;
                        SyncBattleWorld(env.snapshot);
                    }
                    if (env.upgradeOffer != null)
                    {
                        pendingUpgrade = env.upgradeOffer;
                        ShowUpgradeModal(env.upgradeOffer);
                    }
                    break;
                case "upgrade_offer":
                    if (env.upgradeOffer != null)
                    {
                        pendingUpgrade = env.upgradeOffer;
                        ShowUpgradeModal(env.upgradeOffer);
                    }
                    break;
                case "emote_broadcast":
                    if (env.emoteEvent != null && battleThemeBannerText != null)
                    {
                        battleThemeBannerText.text = env.emoteEvent.nickname + " 发送联机表情：" + env.emoteEvent.emoteId;
                    }
                    break;
                case "settlement":
                    if (env.settlement != null)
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
            if (battleHudText != null)
            {
                battleHudText.text = "第 " + snap.wave + " 波" + (snap.endlessMode ? " [无尽]" : "") +
                    "  |  团队等级 Lv." + snap.teamLevel + " (" + snap.teamXp + "/" + snap.nextLevelXp + ")" +
                    "  |  击破妖魔：" + snap.totalKills + "  |  在线队友：" + (snap.players != null ? snap.players.Length : 0);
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
                MakeImage("preserved-ui__lantern", rt, new Vector2(0f, 1f), new Vector2(72, -160), new Vector2(96, 132), false);
                MakeImage("preserved-ui__lantern", rt, new Vector2(1f, 1f), new Vector2(-72, -160), new Vector2(96, 132), false);
                MakeImage("preserved-ui__tassel", rt, new Vector2(0f, 1f), new Vector2(72, -265), new Vector2(46, 92), false);
                MakeImage("preserved-ui__tassel", rt, new Vector2(1f, 1f), new Vector2(-72, -265), new Vector2(46, 92), false);
            }
            if (battleThemeBannerText != null && !string.IsNullOrEmpty(snap.sharedByPlayerId))
            {
                battleThemeBannerText.text = "全队共享节日氛围：" + snap.roomThemeId + "（0 数值加成 · 由 " + snap.sharedByPlayerId + " 共享）";
            }

            // 1. 同步 1~4 名玩家真实 44 帧 ArtActor + 倒地互救圈与血量摘要
            var squadSummary = "";
            if (snap.players != null)
            {
                for (int i = 0; i < snap.players.Length; i++)
                {
                    var p = snap.players[i];
                    if (!playerActors.TryGetValue(p.playerId, out var actor))
                    {
                        actor = SpawnArtActor(p.heroId, new Vector2(p.x, p.y));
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

                    // 倒地复活光圈
                    if (p.downed)
                    {
                        if (!reviveRings.TryGetValue(p.playerId, out var ring))
                        {
                            var go = new GameObject("ReviveRing_" + p.playerId, typeof(SpriteRenderer));
                            go.transform.SetParent(battleWorld.transform, false);
                            ring = go.GetComponent<SpriteRenderer>();
                            try { ring.sprite = ArtCatalog.Sprite("fx_gravity_well"); } catch { }
                            ring.color = new Color(0.35f, 0.95f, 0.55f, 0.65f);
                            ring.sortingOrder = 800;
                            go.transform.localScale = Vector3.one * 1.4f;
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
                        squadSummary += p.nickname + " HP:" + p.hp + "/" + p.maxHp + "  ";
                    }

                    if (loginState != null && p.playerId == loginState.profile.playerId)
                    {
                        mainCam.transform.position = new Vector3(p.x, p.y, -10);
                        if (repeatedGround != null)
                            repeatedGround.position = new Vector3(Mathf.Floor(p.x / 4f) * 4f, Mathf.Floor(p.y / 4f) * 4f, 5);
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
                        var go = new GameObject("Shrine_" + sh.shrineId, typeof(SpriteRenderer));
                        go.transform.SetParent(battleWorld.transform, false);
                        sr = go.GetComponent<SpriteRenderer>();
                        sr.sortingOrder = 820;
                        go.transform.localScale = Vector3.one * 1.25f;
                        shrineViews[sh.shrineId] = sr;
                    }
                    try { sr.sprite = ArtCatalog.Sprite(sh.completed ? "original-base__chest_open" : "fx_gravity_well"); } catch { }
                    sr.color = sh.completed ? new Color(1f, 0.92f, 0.55f, 0.9f) : new Color(0.95f, 0.72f, 0.25f, 0.85f);
                    sr.transform.position = new Vector3(sh.x, sh.y, 0);
                    if (!sh.completed)
                    {
                        squadSummary += " | 奇遇【" + sh.title + "】" + Mathf.RoundToInt(sh.progress * 100f) + "%";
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

            // 3. 同步妖魔与首领实体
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
                        monsterActors[m.entityId] = actor;
                    }
                    actor.transform.position = new Vector3(m.x, m.y, 0);
                    actor.walking = true;
                    var sr = actor.GetComponent<SpriteRenderer>();
                    if (sr != null) sr.flipX = m.facingLeft;
                }
            }
            RemoveMissingActors(monsterActors, seenMonsters);

            // 4. 同步符法弹体与掉落物
            SyncSimpleSprites(snap.projectiles, projectileViews);
            SyncPickupSprites(snap.pickups, pickupViews);

            if (snap.phase == "boss_clear_choice" && modalLayer == null)
            {
                ShowBossChoiceModal();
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
                        var go = new GameObject("Proj_" + it.entityId, typeof(SpriteRenderer));
                        go.transform.SetParent(battleWorld.transform, false);
                        sr = go.GetComponent<SpriteRenderer>();
                        try { sr.sprite = ArtCatalog.Sprite(it.spriteId); } catch { }
                        sr.sortingOrder = 1500;
                        go.transform.localScale = Vector3.one * 0.45f;
                        pool[it.entityId] = sr;
                    }
                    sr.transform.position = new Vector3(it.x, it.y, 0);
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
                        var go = new GameObject("Pickup_" + it.entityId, typeof(SpriteRenderer));
                        go.transform.SetParent(battleWorld.transform, false);
                        sr = go.GetComponent<SpriteRenderer>();
                        try { sr.sprite = ArtCatalog.Sprite(it.spriteId); } catch { }
                        sr.sortingOrder = 900;
                        go.transform.localScale = Vector3.one * 0.35f;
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
            ClearModal();
            modalLayer = MakeRect("UpgradeModal", pageRoot, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1260, 640));
            var bg = MakeImage("preserved-ui__panel_main", modalLayer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1260, 640), true);
            MakeLabel("团队升级 Lv." + offer.teamLevel + " · 请选择一道符法", bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -52), new Vector2(900, 52), 28);

            if (offer.choices != null)
            {
                for (int i = 0; i < offer.choices.Length; i++)
                {
                    var card = offer.choices[i];
                    var panel = MakeImage("preserved-ui__card_paper", bg.transform, new Vector2(0.5f, 0.5f),
                        new Vector2((i - 1) * 380, 12), new Vector2(345, 370), true);
                    if (!string.IsNullOrEmpty(card.iconId))
                    {
                        MakeImage(card.iconId, panel.transform, new Vector2(0.5f, 1f), new Vector2(0, -64), new Vector2(88, 88), false);
                    }
                    MakeLabel(card.title + " Lv." + card.nextLevel, panel.transform, new Vector2(0.5f, 1f), new Vector2(0, -130), new Vector2(310, 48), 23);
                    MakeLabel(card.description, panel.transform, new Vector2(0.5f, 0.5f), new Vector2(0, -24), new Vector2(300, 118), 18);
                    string uid = card.upgradeId;
                    MakeButton("选择", panel.transform, new Vector2(0.5f, 0f), new Vector2(0, 46), new Vector2(220, 56), () =>
                    {
                        wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "choose_upgrade", seq = ++inputSeq, upgradeId = uid }));
                        ClearModal();
                    });
                }
            }

            if (offer.rerollsRemaining > 0)
            {
                MakeButton("免费重随（剩 " + offer.rerollsRemaining + " 次）", bg.transform, new Vector2(0.5f, 0f), new Vector2(-210, 58), new Vector2(320, 58), () =>
                {
                    wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "reroll_upgrade", seq = ++inputSeq }));
                });
            }
            if (offer.canSkip)
            {
                MakeButton("跳过（回血 + 经验）", bg.transform, new Vector2(0.5f, 0f), new Vector2(210, 58), new Vector2(320, 58), () =>
                {
                    wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "skip_upgrade", seq = ++inputSeq }));
                    ClearModal();
                });
            }
            UnifiedInputController.FocusFirstSelectable(modalLayer);
        }

        private void ShowBossChoiceModal()
        {
            ClearModal();
            modalLayer = MakeRect("BossChoiceModal", pageRoot, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960, 420));
            var bg = MakeImage("preserved-ui__panel_main", modalLayer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960, 420), true);
            MakeLabel("玄坛石尊已镇伏！是否继续挑战无尽镇妖模式？", bg.transform, new Vector2(0.5f, 0.5f), new Vector2(0, 70), new Vector2(860, 90), 28);
            MakeButton("圆满收官结算", bg.transform, new Vector2(0.5f, 0f), new Vector2(-200, 95), new Vector2(300, 72), () =>
            {
                wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "choose_endless", seq = ++inputSeq, enterEndless = false }));
                ClearModal();
            });
            MakeButton("进入无尽镇妖", bg.transform, new Vector2(0.5f, 0f), new Vector2(200, 95), new Vector2(300, 72), () =>
            {
                wsClient.SendText(JsonUtility.ToJson(new BattleClientMessageDto { type = "choose_endless", seq = ++inputSeq, enterEndless = true }));
                ClearModal();
            });
            UnifiedInputController.FocusFirstSelectable(modalLayer);
        }

        private void ShowSettlementModal(SettlementSummaryDto summary)
        {
            ClearModal();
            modalLayer = MakeRect("SettlementModal", pageRoot, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1140, 620));
            var bg = MakeImage("preserved-ui__panel_main", modalLayer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1140, 620), true);
            MakeLabel("镇妖结算 · " + summary.result.ToUpperInvariant() + " · 波次 " + summary.wavesCleared + " · 击破 " + summary.totalKills,
                bg.transform, new Vector2(0.5f, 1f), new Vector2(0, -64), new Vector2(1020, 64), 30);

            string detail = "";
            if (summary.players != null)
            {
                for (int i = 0; i < summary.players.Length; i++)
                {
                    var r = summary.players[i];
                    detail += (r.isMvp ? "[MVP] " : "") + r.nickname + " · 击杀 " + r.kills +
                              " · 互救 " + r.revivesAssisted + " · 奇遇 " + r.shrinesCompleted +
                              " · 永不过期战令经验 +" + r.passXpEarned + " · 招财灵币 +" + r.festiveCoins + "\n";
                }
            }
            MakeLabel(detail, bg.transform, new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(1000, 280), 21);
            MakeButton("返回大厅", bg.transform, new Vector2(0.5f, 0f), new Vector2(0, 82), new Vector2(320, 74), () =>
            {
                wsClient.Disconnect();
                activeRoom = null;
                RefreshProfileAndShowLobby();
            });
            UnifiedInputController.FocusFirstSelectable(modalLayer);
        }

        private void ClearModal()
        {
            if (modalLayer != null) Destroy(modalLayer.gameObject);
            modalLayer = null;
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

        private Button MakeButton(string label, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            var img = MakeImage("preserved-ui__button_primary", parent, anchor, pos, size, true);
            img.raycastTarget = true;
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);
            var txt = MakeLabel(label, img.transform, new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(20, 8), 21);
            txt.color = new Color(0.99f, 0.96f, 0.86f);
            return btn;
        }

        private void OnDestroy()
        {
            if (wsClient != null) wsClient.Disconnect();
            if (groundMat != null) Destroy(groundMat);
        }
    }
}
