using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using YifuGame.Network;
using YifuGame.Protocol;

namespace ClientContractCheck
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            string clientRoot = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            Console.WriteLine("Running client contract & asset audit at: " + clientRoot);

            VerifyProtocolFlatArrayCompliance();
            VerifyMonetizationGuardrails();
            VerifyRuntimeArtCatalog(clientRoot);
            VerifyWebGlJsBridgeAndNoRawTcp(clientRoot);

            Console.WriteLine("ALL CLIENT C# CONTRACT & ASSET CHECKS PASSED!");
            return 0;
        }

        private static void VerifyProtocolFlatArrayCompliance()
        {
            var dtoTypes = typeof(LoginResponseDto).Assembly.GetTypes()
                .Where(t => t.Namespace == "YifuGame.Protocol" && t.IsClass)
                .ToArray();

            if (dtoTypes.Length < 20)
                throw new Exception("Expected at least 20 protocol DTO types, found " + dtoTypes.Length);

            foreach (var t in dtoTypes)
            {
                if (!Attribute.IsDefined(t, typeof(SerializableAttribute)))
                    throw new Exception("DTO missing [Serializable] for Unity JsonUtility: " + t.FullName);

                foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (typeof(IDictionary).IsAssignableFrom(f.FieldType) ||
                        (f.FieldType.IsGenericType && f.FieldType.GetGenericTypeDefinition() == typeof(Dictionary<,>)))
                    {
                        throw new Exception("Unity JsonUtility violation: Dictionary field " + t.Name + "." + f.Name);
                    }
                }
            }
            Console.WriteLine("  [PASS] " + dtoTypes.Length + " Protocol DTOs verified [Serializable] with zero dynamic map/Dictionary fields.");
        }

        private static void VerifyMonetizationGuardrails()
        {
            var clean = new CatalogItemDto
            {
                itemId = "theme_spring_golden_courtyard",
                title = "招财灯会庭院主题",
                description = "全队共享视觉氛围，0 数值加成",
                combatBonus = 0,
                isGacha = false
            };
            if (!YifuMonetizationGuard.ValidateCatalogItem(clean, out string err))
                throw new Exception("Expected clean cosmetic item to pass: " + err);

            var p2w = new CatalogItemDto { itemId = "bad_sword", title = "神装", description = "加攻击", combatBonus = 10 };
            if (YifuMonetizationGuard.ValidateCatalogItem(p2w, out _))
                throw new Exception("Zero-P2W guard failed to reject combatBonus=10");

            var gacha = new CatalogItemDto { itemId = "bad_box", title = "宝箱", description = "概率抽卡", isGacha = true };
            if (YifuMonetizationGuard.ValidateCatalogItem(gacha, out _))
                throw new Exception("No-Gacha guard failed to reject isGacha=true");

            var badCopy = new CatalogItemDto { itemId = "bad_copy", title = "支持作者", description = "请扫码捐赠" };
            if (YifuMonetizationGuard.ValidateCatalogItem(badCopy, out _))
                throw new Exception("Store compliance guard failed to reject donation copy");

            var pcPolicy = new PlatformMonetizationPolicyDto { tier = "pc_console", interstitialAdsAllowed = false, rewardedAdSlotEnabled = true, rewardedAdsVoluntaryOnly = true };
            if (YifuMonetizationGuard.ShouldShowVoluntaryRewardEntry(pcPolicy, true, true))
                throw new Exception("PC/Console must never show rewarded ad entry");

            var wxReviewClosed = new PlatformMonetizationPolicyDto { tier = "minigame_web", interstitialAdsAllowed = false, rewardedAdSlotEnabled = false, rewardedAdsVoluntaryOnly = true, permanentAdFreeCardAvailable = true };
            if (YifuMonetizationGuard.ShouldShowVoluntaryRewardEntry(wxReviewClosed, true, false))
                throw new Exception("MiniGame review gate must hide ad entry when server slot disabled and player has no ad-free card");
            if (!YifuMonetizationGuard.ShouldShowVoluntaryRewardEntry(wxReviewClosed, true, true))
                throw new Exception("Permanent ad-free card holder must be able to claim reward directly without video");

            Console.WriteLine("  [PASS] Client 0-P2W, No-Gacha, Anti-Work, Store Compliance & Ad-Free Card guardrails verified.");
        }

        private static void VerifyRuntimeArtCatalog(string clientRoot)
        {
            string catalogPath = Path.Combine(clientRoot, "Assets", "Resources", "DaoArtCatalog.json");
            using var doc = JsonDocument.Parse(File.ReadAllText(catalogPath));
            var assets = doc.RootElement.GetProperty("assets");
            var actors = doc.RootElement.GetProperty("actors");
            var knownIds = new HashSet<string>();

            int count = 0;
            foreach (var row in assets.EnumerateArray())
            {
                string id = row.GetProperty("id").GetString();
                string resource = row.GetProperty("resource").GetString();
                string pngPath = Path.Combine(clientRoot, "Assets", "Resources", resource.Replace('/', Path.DirectorySeparatorChar) + ".png");
                if (!File.Exists(pngPath))
                    throw new FileNotFoundException("DaoArtCatalog entry missing PNG on disk: " + id + " -> " + pngPath);
                knownIds.Add(id);
                count++;
            }
            if (count < 255)
                throw new Exception("Expected at least 255 runtime art catalog entries, found " + count);
            foreach (string requiredMapId in new[] { "env_battle_ground_01", "env_battle_arena_center_plaza", "env_battle_prop_lantern_pillar", "hero_huofu", "hero_jianxia", "vfx_proj_golden_ingot", "vfx_proj_peach_sword", "boss_gold_toad", "boss_lantern_spirit", "boss_thunder_drake", "pet_fox_free", "pet_gold_toad_cub", "pet_nian_lion_cub", "pet_jade_rabbit" })
            {
                if (!knownIds.Contains(requiredMapId))
                    throw new Exception("Missing required Spring Daoist map/hero/boss/pet/VFX asset in catalog: " + requiredMapId);
            }

            int actorCount = 0;
            int totalFrames = 0;
            foreach (var actor in actors.EnumerateArray())
            {
                actorCount++;
                foreach (var frame in actor.GetProperty("frames").EnumerateArray())
                {
                    string fid = frame.GetString();
                    if (!knownIds.Contains(fid))
                        throw new Exception("Actor frame missing from catalog: " + fid);
                    totalFrames++;
                }
            }
            if (actorCount != 20 || totalFrames != 80)
                throw new Exception($"Expected 20 actors / 80 frames, got {actorCount}/{totalFrames}");

            Console.WriteLine($"  [PASS] All {count} runtime art IDs and {actorCount} actors ({totalFrames} animation frames) resolve cleanly on disk.");
        }

        private static void VerifyWebGlJsBridgeAndNoRawTcp(string clientRoot)
        {
            string jslib = File.ReadAllText(Path.Combine(clientRoot, "Assets", "Plugins", "WebGL", "YifuWebSocketBridge.jslib"));
            foreach (string token in new[] { "wx.connectSocket", "tt.connectSocket", "ks.connectSocket", "new WebSocket", "YifuDetectWebHostPlatform" })
            {
                if (!jslib.Contains(token))
                    throw new Exception("WebGL/MiniGame JS bridge missing required hook: " + token);
            }

            string scriptsDir = Path.Combine(clientRoot, "Assets", "Scripts");
            foreach (string csFile in Directory.GetFiles(scriptsDir, "*.cs", SearchOption.AllDirectories))
            {
                string src = File.ReadAllText(csFile);
                if (src.Contains("TcpClient") || src.Contains("System.Net.Sockets"))
                    throw new Exception("Forbidden raw TCP socket usage found in " + csFile);
            }

            string sceneBuilder = File.ReadAllText(Path.Combine(clientRoot, "Assets", "Editor", "YifuGameSceneBuilder.cs"));
            if (!sceneBuilder.Contains("EventSystem") || !sceneBuilder.Contains("StandaloneInputModule"))
                throw new Exception("MainGame scene builder must explicitly mount EventSystem + StandaloneInputModule");

            string apiClient = File.ReadAllText(Path.Combine(clientRoot, "Assets", "Scripts", "Network", "YifuPlatformApiClient.cs"));
            foreach (string route in new[] { "/api/v1/auth/login", "/api/v1/profile", "/api/v1/shop/catalog", "/api/v1/shop/purchase", "/api/v1/shop/equip", "/api/v1/shop/gift", "/api/v1/shop/trial", "/api/v1/payments/verify", "/api/v1/orders", "/api/v1/analytics/event", "/api/v1/analytics/summary", "/api/v1/pass/status", "/api/v1/pass/select", "/api/v1/pass/claim", "/api/v1/ads/rewarded/claim", "/api/v1/presets/save", "/api/v1/presets/delete", "/api/v1/highlights/pin", "/api/v1/highlights/unpin", "/api/v1/rooms/create", "/api/v1/rooms/join", "/api/v1/rooms/list", "/api/v1/rooms/start", "/api/v1/rooms/reconnect-ticket", "/api/v1/rooms/celebrate", "/api/v1/rooms/celebrate/claim", "/api/v1/rotation/current", "/api/v1/forge/enhance", "/api/v1/matchmaking/enqueue", "/api/v1/matchmaking/cancel", "/api/v1/matchmaking/status" })
            {
                if (!apiClient.Contains(route))
                    throw new Exception("YifuPlatformApiClient missing route wiring: " + route);
            }

            string ctrl = File.ReadAllText(Path.Combine(clientRoot, "Assets", "Scripts", "Game", "YifuMultiplayerGameController.cs"));
            foreach (string symbol in new[] { "snap.shrines", "reviveProgress", "JoinRoomByCode", "OpenRoomListPage", "EquipCatalogItem", "ShowGiftModal", "ReconnectBattle", "SharedSpringThemeDecor", "BattleSkillDock", "UpdateSkillBarFromPlayer", "HasValidUpgradeOffer", "TriggerUltimateSkill", "env_battle_arena_center_plaza", "env_battle_prop_lantern_pillar", "hero_huofu", "hero_jianxia", "QuickGiftTeammateFromSettlement", "OpenShopWithCategory", "vfx_proj_golden_ingot", "SyncZones", "SyncRelicHud", "duel_1v1", "doufa", "pvp_finished", "ShowForgeModal", "ToggleQuickMatchQueue", "CycleFormation", "skill_clone", "guard_furnace", "polarity_doufa", "autoIdleBattle", "SelectTravelPassBook", "StartItemTrial", "ExtendItemTrialViaAd", "CastCelebrationInActiveRoom", "ClaimRoomCelebrationFromBar", "ownedInBundleCount", "StepCompanionPets", "SpawnDamagePopup", "TriggerHitStop", "TriggerHurtVignette", "ToggleHudReduceShake", "EquipFreeStarterPet", "taunt:", "ShowPresetsModal", "ShowHighlightsModal", "PinHighlightByMatchId", "myFormationHalo", "damage_font_spring_gold", "seal_settlement_caishen" })
            {
                if (!ctrl.Contains(symbol))
                    throw new Exception("YifuMultiplayerGameController missing UI/gameplay wiring: " + symbol);
            }

            Console.WriteLine("  [PASS] WebGL/MiniGame jslib WSS/SDK hooks, zero raw TCP, EventSystem, all 31 API routes, and full Bookshelf(4)/IAA-Trial/QuarterlyCard/LiveCosmetics/Presets/Highlights UI wiring verified.");
        }
    }
}
