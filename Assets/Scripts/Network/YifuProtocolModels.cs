using System;

namespace YifuGame.Protocol
{
    // 所有客户端/服务端交互 DTO 严格采用扁平字段与强类型数组（禁用 Dictionary/map），
    // 确保 Unity JsonUtility 在 PC / Android / iOS / HarmonyOS / WebGL / 小游戏 / 主机 IL2CPP 下 100% 原生可用。

    [Serializable]
    public sealed class AntiWorkPolicyDto
    {
        public int staminaCap;
        public int dailyMandatoryQuests;
        public bool loginStreakPenalty;
        public bool fixedHourForcedEvents;
        public bool combatPowerLeaderboard;
        public bool zeroPayToWinEnforced;
    }

    [Serializable]
    public sealed class PlatformMonetizationPolicyDto
    {
        public string platformId;
        public string tier;
        public bool buyToPlayBase;
        public bool contentDlcEnabled;
        public bool interstitialAdsAllowed;
        public bool rewardedAdsVoluntaryOnly;
        public bool rewardedAdSlotEnabled;
        public bool permanentAdFreeCardAvailable;
        public bool directCosmeticShopAvailable;
        public bool gachaLootboxAllowed;
        public bool neverExpiringPassAvailable;
    }

    [Serializable]
    public sealed class TravelPassProgressDto
    {
        public string passId;
        public bool unlocked;
        public int xp;
        public int[] claimedFreeLevels;
        public int[] claimedPaidLevels;
    }

    [Serializable]
    public sealed class ActiveTrialDto
    {
        public string itemId;
        public string category;
        public long expiresAtUnix;
    }

    [Serializable]
    public sealed class LoadoutPresetDto
    {
        public string presetId;
        public string name;
        public string mode;
        public string heroId;
        public string formationId;
        public string[] affixes;
    }

    [Serializable]
    public sealed class MatchHighlightDto
    {
        public string matchId;
        public string mode;
        public string result;
        public int wavesCleared;
        public int durationSec;
        public int kills;
        public bool isMvp;
        public string heroId;
        public long recordedAtUnix;
    }

    [Serializable]
    public sealed class PlayerProfileDto
    {
        public string playerId;
        public string nickname;
        public string platformId;
        public string selectedHeroId;
        public string equippedSkinId;
        public string equippedVfxId;
        public string equippedRoomThemeId;
        public string equippedFormationSkinId;
        public string equippedCardFrameId;
        public string equippedDamageStyleId;
        public string equippedSealId;
        public string equippedPetId;
        public string equippedTauntId;
        public int festiveCoins;
        public bool hasPermanentAdFree;
        public long lightCardExpiresAtUnix;
        public int lightCardTrialWeekKey;
        public int lightCardWeeklyTrialsUsed;
        public int adRewardWeekKey;
        public int adBagWeeklyUsed;
        public int adTrialExtendWeeklyUsed;
        public bool travelPassUnlocked;
        public int travelPassXp;
        public int[] claimedFreeLevels;
        public int[] claimedPaidLevels;
        public string activePassId;
        public TravelPassProgressDto[] passProgresses;
        public string[] ownedItemIds;
        public string[] trialUsedItemIds;
        public ActiveTrialDto[] activeTrials;
        public int matchesPlayed;
        public int totalKills;
        public int totalRevives;
        public int bestWave;
        public int[] forgeTiers;
        public int forgePity;
        public int forgeEssence;
        public int weeklyCelebrationWeek;
        public int weeklyCelebrationCoins;
        public int presetSlotCap;
        public LoadoutPresetDto[] loadoutPresets;
        public int highlightSlotCap;
        public MatchHighlightDto[] recentMatches;
        public MatchHighlightDto[] pinnedHighlights;
    }

    [Serializable]
    public sealed class LoginRequestDto
    {
        public string platformId;
        public string platformToken;
        public string deviceId;
        public string nickname;
    }

    [Serializable]
    public sealed class LoginResponseDto
    {
        public bool ok;
        public string sessionToken;
        public PlayerProfileDto profile;
        public AntiWorkPolicyDto antiWorkPolicy;
        public PlatformMonetizationPolicyDto monetizationPolicy;
        public string battleWsBaseUrl;
        public string errorMessage;
    }

    [Serializable]
    public sealed class CatalogItemDto
    {
        public string itemId;
        public string title;
        public string description;
        public string category;
        public string previewSpriteId;
        public int priceCoins;
        public int priceCentsCny;
        public string[] bundleItemIds;
        public int bundleDiscountBps;
        public int ownedInBundleCount;
        public int effectivePriceCoins;
        public int effectivePriceCentsCny;
        public string[] missingItemIds;
        public bool supportsGifting;
        public bool sharesWithSquad;
        public bool supportsTrial;
        public bool consumable;
        public int combatBonus;
        public int attackBonus;
        public int hpBonus;
        public int speedBonus;
        public bool isGacha;
        public bool neverExpires;
    }

    [Serializable]
    public sealed class ShopCatalogResponseDto
    {
        public bool ok;
        public PlatformMonetizationPolicyDto platformPolicy;
        public AntiWorkPolicyDto antiWorkPolicy;
        public int festiveCoins;
        public bool hasPermanentAdFree;
        public string[] ownedItemIds;
        public CatalogItemDto[] items;
        public string errorMessage;
    }

    [Serializable]
    public sealed class PurchaseRequestDto
    {
        public string playerId;
        public string itemId;
        public bool payWithCoins;
        public string platformReceipt;
        public int expectedPriceCoins;
        public int expectedPriceCentsCny;
    }

    [Serializable]
    public sealed class PurchaseResponseDto
    {
        public bool ok;
        public string purchasedItemId;
        public string[] grantedItemIds;
        public int paidAmountCoins;
        public int paidAmountCentsCny;
        public int combatBonusGranted;
        public PlayerProfileDto profile;
        public string errorMessage;
    }

    [Serializable]
    public sealed class ProfileResponseDto
    {
        public bool ok;
        public PlayerProfileDto profile;
        public string errorMessage;
    }

    [Serializable]
    public sealed class EquipRequestDto
    {
        public string playerId;
        public string heroId;
        public string itemId;
    }

    [Serializable]
    public sealed class GiftRequestDto
    {
        public string fromPlayerId;
        public string toPlayerId;
        public string itemId;
        public bool payWithCoins;
    }

    [Serializable]
    public sealed class GiftResponseDto
    {
        public bool ok;
        public string fromPlayerId;
        public string toPlayerId;
        public string[] giftedItemIds;
        public int combatBonus;
        public int senderCoinsLeft;
        public string errorMessage;
    }

    [Serializable]
    public sealed class RoomListResponseDto
    {
        public bool ok;
        public RoomViewDto[] rooms;
        public string errorMessage;
    }

    [Serializable]
    public sealed class ReconnectTicketRequestDto
    {
        public string playerId;
        public string roomId;
    }

    [Serializable]
    public sealed class ReconnectTicketResponseDto
    {
        public bool ok;
        public string matchId;
        public string roomId;
        public string battleTicket;
        public string battleWsUrl;
        public string errorMessage;
    }

    [Serializable]
    public sealed class PassTierDto
    {
        public int level;
        public int requiredXp;
        public string freeRewardTitle;
        public int freeRewardCoins;
        public string freeRewardItemId;
        public string paidRewardTitle;
        public int paidRewardCoins;
        public string paidRewardItemId;
        public int combatBonus;
    }

    [Serializable]
    public sealed class TravelPassBookViewDto
    {
        public string passId;
        public string title;
        public string subtitle;
        public int priceCentsCny;
        public int maxXp;
        public int currentXp;
        public bool unlocked;
        public bool active;
        public bool neverExpires;
        public int claimableCount;
    }

    [Serializable]
    public sealed class TravelPassStatusResponseDto
    {
        public bool ok;
        public string passId;
        public string activePassId;
        public string title;
        public int priceCentsCny;
        public int maxXp;
        public bool neverExpires;
        public long expiresAtUnix;
        public bool unlocked;
        public int currentXp;
        public int[] claimedFreeLevels;
        public int[] claimedPaidLevels;
        public PassTierDto[] tiers;
        public TravelPassBookViewDto[] books;
        public string errorMessage;
    }

    [Serializable]
    public sealed class SelectPassRequestDto
    {
        public string playerId;
        public string passId;
    }

    [Serializable]
    public sealed class ClaimPassRequestDto
    {
        public string playerId;
        public string passId;
        public int level;
        public bool paidTrack;
    }

    [Serializable]
    public sealed class StartTrialRequestDto
    {
        public string playerId;
        public string itemId;
    }

    [Serializable]
    public sealed class StartTrialResponseDto
    {
        public bool ok;
        public string itemId;
        public string category;
        public int durationSec;
        public long expiresAtUnix;
        public int combatBonusGranted;
        public string message;
        public PlayerProfileDto profile;
        public string errorMessage;
    }

    [Serializable]
    public sealed class ClaimRewardedAdRequestDto
    {
        public string playerId;
        public string platformId;
        public string slotId;
        public string targetItemId;
        public bool userInitiated;
    }

    [Serializable]
    public sealed class ClaimRewardedAdResponseDto
    {
        public bool ok;
        public string slotId;
        public bool skippedViaAdFree;
        public int rewardCoinsGranted;
        public int combatBonusGranted;
        public int totalFestiveCoins;
        public int weeklyUsed;
        public int weeklyCap;
        public string trialExtendedItemId;
        public long trialExpiresAtUnix;
        public string message;
        public PlayerProfileDto profile;
        public string errorMessage;
    }

    [Serializable]
    public sealed class SavePresetRequestDto
    {
        public string playerId;
        public string presetId;
        public string name;
        public string mode;
        public string heroId;
        public string formationId;
        public string[] affixes;
    }

    [Serializable]
    public sealed class DeletePresetRequestDto
    {
        public string playerId;
        public string presetId;
    }

    [Serializable]
    public sealed class PresetResponseDto
    {
        public bool ok;
        public int presetSlotCap;
        public LoadoutPresetDto[] loadoutPresets;
        public string message;
        public PlayerProfileDto profile;
        public string errorMessage;
    }

    [Serializable]
    public sealed class PinHighlightRequestDto
    {
        public string playerId;
        public string matchId;
    }

    [Serializable]
    public sealed class UnpinHighlightRequestDto
    {
        public string playerId;
        public string matchId;
    }

    [Serializable]
    public sealed class HighlightResponseDto
    {
        public bool ok;
        public int highlightSlotCap;
        public MatchHighlightDto[] recentMatches;
        public MatchHighlightDto[] pinnedHighlights;
        public string message;
        public PlayerProfileDto profile;
        public string errorMessage;
    }

    [Serializable]
    public sealed class RoomMemberDto
    {
        public string playerId;
        public string nickname;
        public string heroId;
        public string skinId;
        public string equippedVfxId;
        public string equippedPetId;
        public string equippedTauntId;
        public string ownsRoomThemeId;
        public string ownsDlcId;
        public bool ready;
    }

    [Serializable]
    public sealed class RoomCelebrationDto
    {
        public string celebrationId;
        public string itemId;
        public string title;
        public string casterPlayerId;
        public string casterNickname;
        public int rewardCoins;
        public int combatBonus;
        public long createdAtUnix;
        public long expiresAtUnix;
        public string[] claimedPlayerIds;
    }

    [Serializable]
    public sealed class RoomCelebrateRequestDto
    {
        public string playerId;
        public string roomId;
        public string itemId;
        public bool payWithCoins;
        public string platformReceipt;
    }

    [Serializable]
    public sealed class RoomCelebrateResponseDto
    {
        public bool ok;
        public RoomCelebrationDto celebration;
        public RoomViewDto room;
        public int combatBonusGranted;
        public string message;
        public PlayerProfileDto profile;
        public string errorMessage;
    }

    [Serializable]
    public sealed class ClaimCelebrationRequestDto
    {
        public string playerId;
        public string roomId;
        public string celebrationId;
    }

    [Serializable]
    public sealed class ClaimCelebrationResponseDto
    {
        public bool ok;
        public string celebrationId;
        public int coinsGranted;
        public int weeklyCoinsUsed;
        public int weeklyCoinsCap;
        public int combatBonusGranted;
        public string message;
        public PlayerProfileDto profile;
        public string errorMessage;
    }

    [Serializable]
    public sealed class RoomViewDto
    {
        public string roomId;
        public string roomCode;
        public string hostPlayerId;
        public string mode;
        public int maxPlayers;
        public string status;
        public string matchId;
        public string[] affixes;
        public string formationId;
        public string weeklyAffixId;
        public string cloneWeaponId;
        public string sharedRoomThemeId;
        public string sharedByPlayerId;
        public string sharedByNickname;
        public string sharedDlcId;
        public string sharedDlcByPlayerId;
        public string sharedDlcByNickname;
        public int sharedThemeCombatBonus;
        public RoomMemberDto[] members;
        public RoomCelebrationDto[] celebrations;
    }

    [Serializable]
    public sealed class CreateRoomRequestDto
    {
        public string playerId;
        public string mode;
        public int maxPlayers;
        public string heroId;
        public string[] affixes;
        public string formationId;
        public string cloneWeaponId;
    }

    [Serializable]
    public sealed class JoinRoomRequestDto
    {
        public string playerId;
        public string roomId;
        public string roomCode;
        public string heroId;
    }

    [Serializable]
    public sealed class StartRoomRequestDto
    {
        public string playerId;
        public string roomId;
    }

    [Serializable]
    public sealed class RoomResponseDto
    {
        public bool ok;
        public RoomViewDto room;
        public string errorMessage;
    }

    [Serializable]
    public sealed class PlayerBattleGrantDto
    {
        public string playerId;
        public string battleTicket;
        public string battleWsUrl;
    }

    [Serializable]
    public sealed class StartRoomResponseDto
    {
        public bool ok;
        public string matchId;
        public RoomViewDto room;
        public PlayerBattleGrantDto[] playerGrants;
        public string errorMessage;
    }

    // --- 战斗服 WebSocket 实时协议 DTO ---

    [Serializable]
    public sealed class BattleClientMessageDto
    {
        public string type;
        public long seq;
        public float moveX;
        public float moveY;
        public string upgradeId;
        public string emoteId;
        public bool enterEndless;
    }

    [Serializable]
    public sealed class PlayerAbilityViewDto
    {
        public string abilityId;
        public string title;
        public string iconId;
        public string category;
        public int level;
        public int maxLevel;
        public float cooldownRatio;
        public bool evolved;
    }

    [Serializable]
    public sealed class BattlePlayerViewDto
    {
        public string playerId;
        public string nickname;
        public string heroId;
        public string skinId;
        public string equippedVfxId;
        public string equippedPetId;
        public string equippedTauntId;
        public float x;
        public float y;
        public bool facingLeft;
        public bool moving;
        public int hp;
        public int maxHp;
        public bool downed;
        public float reviveProgress;
        public bool connected;
        public int kills;
        public int coinsCollected;
        public int rerollsRemaining;
        public bool pendingUpgrade;
        public string[] activeAbilityIds;
        public PlayerAbilityViewDto[] activeAbilities;
        public float ultimateCooldown;
        public float ultimateMaxCd;
        public string ultimateTitle;
        public string ultimateIconId;
        public int team;
        public RelicViewDto[] relics;
        public int daoxinStacks;
        public int pveForgeLevel;
    }

    [Serializable]
    public sealed class RelicViewDto
    {
        public string slot;
        public string relicId;
        public string title;
        public string description;
        public string iconId;
        public int tier;
        public string tierName;
        public int upgradeCost;
    }

    [Serializable]
    public sealed class ZoneViewDto
    {
        public long entityId;
        public string kind;
        public string ownerId;
        public int team;
        public bool hostile;
        public float x;
        public float y;
        public float radius;
        public float warnRemaining;
        public float ttlRemaining;
    }

    [Serializable]
    public sealed class BattleMonsterViewDto
    {
        public long entityId;
        public string actorId;
        public string name;
        public bool isBoss;
        public float x;
        public float y;
        public bool facingLeft;
        public int hp;
        public int maxHp;
        public string behavior;
        public bool windingUp;
        public bool elite;
    }

    [Serializable]
    public sealed class BattleProjectileViewDto
    {
        public long entityId;
        public string spriteId;
        public string vfxSkinId;
        public string ownerId;
        public float x;
        public float y;
        public float vx;
        public float vy;
        public bool hostile;
    }

    [Serializable]
    public sealed class BattlePickupViewDto
    {
        public long entityId;
        public string kind;
        public string spriteId;
        public float x;
        public float y;
    }

    [Serializable]
    public sealed class BattleShrineViewDto
    {
        public string shrineId;
        public string kind;
        public string title;
        public float x;
        public float y;
        public float radius;
        public float progress;
        public bool completed;
    }

    [Serializable]
    public sealed class BattleSnapshotDto
    {
        public long tick;
        public float elapsedSec;
        public int wave;
        public string phase;
        public bool endlessMode;
        public string roomThemeId;
        public string sharedByPlayerId;
        public int teamThemeCombatBonus;
        public string[] affixes;
        public int teamLevel;
        public int teamXp;
        public int nextLevelXp;
        public int totalKills;
        public BattlePlayerViewDto[] players;
        public BattleMonsterViewDto[] monsters;
        public BattleProjectileViewDto[] projectiles;
        public BattlePickupViewDto[] pickups;
        public BattleShrineViewDto[] shrines;
        public string mode;
        public float timeLimitSec;
        public int[] teamLevels;
        public int[] teamXps;
        public int[] teamNextXps;
        public int[] teamScores;
        public int[] teamGauges;
        public ZoneViewDto[] zones;
        public string formationId;
        public string formationTitle;
        public string weeklyAffixId;
        public string weeklyAffixTitle;
        public string cloneWeaponId;
        public int furnaceHp;
        public int furnaceMaxHp;
        public string polarity;
        public float polarityLeftSec;
        public bool useFreePreset;
    }

    [Serializable]
    public sealed class UpgradeCardViewDto
    {
        public string upgradeId;
        public string title;
        public string description;
        public string iconId;
        public string category;
        public int nextLevel;
    }

    [Serializable]
    public sealed class UpgradeOfferViewDto
    {
        public long offerId;
        public int teamLevel;
        public int rerollsRemaining;
        public bool canSkip;
        public string skipRewardText;
        public UpgradeCardViewDto[] choices;
    }

    [Serializable]
    public sealed class EmoteBroadcastViewDto
    {
        public string playerId;
        public string nickname;
        public string emoteId;
    }

    [Serializable]
    public sealed class PlayerSettlementRowDto
    {
        public string playerId;
        public string nickname;
        public string heroId;
        public int kills;
        public int revivesAssisted;
        public int shrinesCompleted;
        public int passXpEarned;
        public int festiveCoins;
        public bool isMvp;
        public int team;
        public bool won;
    }

    [Serializable]
    public sealed class SettlementSummaryDto
    {
        public string matchId;
        public string roomId;
        public string result;
        public string mode;
        public int winnerTeam;
        public int wavesCleared;
        public int durationSec;
        public bool endlessModeReached;
        public string[] affixes;
        public string roomThemeId;
        public int totalKills;
        public PlayerSettlementRowDto[] players;
    }

    [Serializable]
    public sealed class BattleServerEnvelopeDto
    {
        public string type;
        public long serverTimeMs;
        public string matchId;
        public string roomId;
        public string playerId;
        public string reconnectToken;
        public string errorMessage;
        public BattleSnapshotDto snapshot;
        public UpgradeOfferViewDto upgradeOffer;
        public EmoteBroadcastViewDto emoteEvent;
        public SettlementSummaryDto settlement;
    }

    [Serializable]
    public sealed class OrderRecordDto
    {
        public string orderId;
        public string playerId;
        public string platformId;
        public string itemId;
        public bool payWithCoins;
        public int amountCoins;
        public int amountCentsCny;
        public string receiptId;
        public string verifiedChannel;
        public string status;
        public long createdAtUnix;
    }

    [Serializable]
    public sealed class VerifyPaymentRequestDto
    {
        public string playerId;
        public string platformId;
        public string itemId;
        public string receiptId;
        public string signature;
        public int amountCentsCny;
    }

    [Serializable]
    public sealed class VerifyPaymentResponseDto
    {
        public bool ok;
        public bool duplicate;
        public OrderRecordDto order;
        public string[] grantedItemIds;
        public int combatBonusGranted;
        public PlayerProfileDto profile;
        public string errorMessage;
    }

    [Serializable]
    public sealed class OrderListResponseDto
    {
        public bool ok;
        public OrderRecordDto[] orders;
        public string errorMessage;
    }

    [Serializable]
    public sealed class AnalyticsEventRequestDto
    {
        public string playerId;
        public string platformId;
        public string eventName;
        public string itemId;
        public int value;
    }

    [Serializable]
    public sealed class AnalyticsCountRowDto
    {
        public string eventName;
        public int count;
    }

    [Serializable]
    public sealed class AnalyticsSummaryResponseDto
    {
        public bool ok;
        public int totalPlayers;
        public int totalOrders;
        public int totalRevenueCentsCny;
        public int adFreeCardOwners;
        public int travelPassOwners;
        public AnalyticsCountRowDto[] events;
    }

    [Serializable]
    public sealed class ForgeEnhanceRequestDto
    {
        public string playerId;
        public int slotIndex;
    }

    [Serializable]
    public sealed class ForgeEnhanceResponseDto
    {
        public bool ok;
        public int slotIndex;
        public bool succeeded;
        public bool pityTriggered;
        public int newTier;
        public string newTierName;
        public int forgePity;
        public int essenceSpent;
        public int essenceLeft;
        public string pveOnlyNotice;
        public PlayerProfileDto profile;
        public string errorMessage;
    }

    [Serializable]
    public sealed class RotationInfoResponseDto
    {
        public bool ok;
        public int weekIndex;
        public string weeklyAffixId;
        public string weeklyAffixTitle;
        public string weeklyAffixDesc;
        public string featuredMode;
        public string featuredModeTitle;
        public string featuredModeDesc;
        public string cloneWeaponId;
        public string cloneWeaponTitle;
    }

    [Serializable]
    public sealed class MatchmakingEnqueueRequestDto
    {
        public string playerId;
        public string mode;
        public string heroId;
        public string formationId;
        public string roomId;
    }

    [Serializable]
    public sealed class MatchmakingCancelRequestDto
    {
        public string playerId;
    }

    [Serializable]
    public sealed class MatchmakingStatusResponseDto
    {
        public bool ok;
        public string status;
        public string mode;
        public int waitedSec;
        public int queuedPlayers;
        public int targetPlayers;
        public string roomId;
        public string matchId;
        public string battleTicket;
        public string battleWsUrl;
        public string message;
        public string errorMessage;
    }
}
