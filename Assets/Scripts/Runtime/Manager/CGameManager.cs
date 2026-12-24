using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum EBusinessState
{
    Closed,
    Open,
    Preparing,
}

public enum ECafeUpgrade
{
    Tray,
    Customers,
    Fever,
    PathGuide,
    DrinkPrice,
}

public class CGameManager : MonoBehaviour
{
    public const float OpeningPreparationDuration = 10f;
    private double _preparationDeadline;

    public const float DefaultOrderInterval = 3f;
    // 1% = 100 단위. 18.75% 같은 강화 적용값도 오차 없이 누적한다.
    private const int FullFeverCharge = 10000;
    private const int ServeFeverCharge = 1000;
    private const int MinimumBounceCharge = 500;
    public const int OpeningEspressoId = 1;
    public const int OpeningAmericanoId = 3;
    public const int OpeningLatteId = 4;
    public const int OpeningConPannaId = 8;
    public const int WhippedCreamUnlockNight = 4;
    public const int OpeningTutorialLastDay = 5;
    internal const int FurnitureUnlockNight = 3;
    public const int ShopUnlockNight = 5;
    public const int ChocolateUnlockNight = 6;
    public const int MatchaAndSteamUnlockNight = 7;
    public const int SparklingModeUnlockNight = 8;
    public const int IcedTeaUnlockNight = 9;
    public const int FruitJuicerUnlockNight = 11;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private const int DebugDayTwelvePreviousNight = 11;
    private bool _debugUnlockAllMachines;
#endif
    public const EMachineAvailable OpeningMachines = EMachineAvailable.Coffee | EMachineAvailable.Water;
    public const int ExtraMachinePrice = 100;
    public const int MachineUpgradePrice = 50;
    public const int MachinePurchaseLimit = 5;
    public const int StartingBalance = 10_000; // 테스트용 시작 자금

    [SerializeField] private EMachineAvailable _availableMachine = EMachineAvailable.None;
    [SerializeField] private bool _useOpeningTutorial;
    [Header("영업 시간")]
    [SerializeField, Min(1f)] private float _firstDayDuration = 30f;
    [SerializeField, Min(1f)] private float _secondDayDuration = 40f;
    [SerializeField, Min(1f)] private float _thirdDayDuration = 50f;
    [SerializeField, Min(1f)] private float _fourthDayDuration = 60f;
    [SerializeField, Min(1f)] private float _fifthDayDuration = 75f;
    [SerializeField, Min(1f)] private float _sixthDayDuration = 90f;
    [SerializeField, Min(1f)] private float _seventhDayDuration = 105f;
    [SerializeField, Min(1f)] private float _eighthDayDuration = 120f;
    [SerializeField, Min(1f)] private float _ninthDayDuration = 150f;
    [SerializeField, Min(1f)] private float _businessDuration = 180f;
    [SerializeField, Min(0f)] private float _closingDuration = 15f;

    private CCafeUpgradeCatalogSO _upgradeCatalog;

    private IReadOnlyList<CMachineSlot> _saveSlots;
    private readonly List<CFurnitureSaveData> _furniture = new List<CFurnitureSaveData>();
    internal IReadOnlyList<CFurnitureSaveData> Furniture => _furniture;
    internal CAchievementStore Achievements { get; } = new CAchievementStore();
    private CCustomerSO[] _friendContentSources;
    private readonly HashSet<EFriendUnlockContent> _friendContents = new HashSet<EFriendUnlockContent>();
    public bool IsFriendNotebookUnlocked => IsFriendContentUnlocked(EFriendUnlockContent.FriendNotebook);
    public bool IsAchievementBoardUnlocked => IsFriendContentUnlocked(EFriendUnlockContent.AchievementBoard);
    public bool IsBgmChangeUnlocked => IsFriendContentUnlocked(EFriendUnlockContent.ChangeBgm);

    public bool IsFriendContentUnlocked(EFriendUnlockContent content)
        => content != EFriendUnlockContent.None && _friendContents.Contains(content);

    // A completed regular-first dialogue is already persisted per customer.
    // Derive the contents from the SO so a saved unlock is sticky even if furniture is removed.
    internal void RefreshFriendContentUnlocks(bool resetInstruments = false)
    {
        if (_friendContentSources == null)
            _friendContentSources = Resources.LoadAll<CCustomerSO>("SODatas/CustomerSO");

        _friendContents.Clear();
        foreach (CCustomerSO friend in _friendContentSources)
            if (friend.IsSpecialCustomer && friend.CustomerID > 0 && friend.UnlockContent != EFriendUnlockContent.None
                && CCustomerProgressStore.HasSeenRegularFirstDialogue(friend.CustomerID))
                _friendContents.Add(friend.UnlockContent);

        CSoundManager.Instance?.RefreshFriendInstrumentUnlocks(resetInstruments);
    }
    internal int FurnitureRevision { get; private set; }
    private string _cafeOpenTrackId, _cafeClosedTrackId;
    private readonly HashSet<string> _purchasedCafeTrackIds = new HashSet<string>();
    internal bool AreFurnitureUnlocked => !UsesStoryProgression
        || CompletedStoryDays > FurnitureUnlockNight
        || (CompletedStoryDays == FurnitureUnlockNight && AcknowledgedUnlockDay >= FurnitureUnlockNight);
    internal bool CanManageFurniture => BusinessState == EBusinessState.Closed && AreFurnitureUnlocked;
    private readonly List<MachineSaveData> _storedMachines = new List<MachineSaveData>();
    private string _savePath;
    private bool _canSave;
    private int? _startedSceneHandle;
    public bool SupportsSaveSlots => _useOpeningTutorial;
    private readonly int[] _upgradeLevels = new int[CCafeUpgradeCatalogSO.UpgradeCount];

    private HashSet<CDrinkSO> _dailyMenu;
    private ITrickCafeIntegration _activeTrickCafe;

    private TrickCafeProgressData _trickCafeProgress = new();       // [추가] 현재 저장 슬롯의 묘기카페 영구 진행 기록입니다.
    public ITrickCafeIntegration TrickCafe { get; private set; }
    public string ActiveTrickCafeStageId { get; private set; }
    public bool IsTrickCafeUnlocked => (!UsesStoryProgression || CompletedStoryDays >= OpeningTutorialLastDay)
        && TrickCafe?.IsUnlocked == true;

    // 씬의 묘기카페 시스템이 등록될 때만 실제 도전을 허용합니다.
    public bool RegisterTrickCafe(ITrickCafeIntegration integration)
    {
        if (integration == null || (TrickCafe != null && !ReferenceEquals(TrickCafe, integration))) return false;
        TrickCafe = integration;
        return true;
    }

    public void UnregisterTrickCafe(ITrickCafeIntegration integration)
    {
        if (integration == null || !ReferenceEquals(TrickCafe, integration)) return;
        EndTrickCafeDay();
        TrickCafe = null;
    }

    // null은 일반 영업입니다. 상세 해금 규칙 및 유효한 ID 판단은 등록된 시스템이 담당합니다.
    public bool CanSelectTrickCafeStage(string stageId) => stageId == null
        || (!string.IsNullOrEmpty(stageId) && IsTrickCafeUnlocked && TrickCafe.CanSelectStage(stageId));

    /// <summary>
    /// [추가] 저장된 묘기카페 클리어를 확인합니다.
    /// </summary>
    internal bool IsTrickStageCleared(string stageId)
    {
        return _trickCafeProgress != null
            && _trickCafeProgress.IsCleared(stageId);
    }

    /// <summary>
    /// [추가] 최초 클리어 스테이지를 현재 슬롯에 기록합니다.
    /// 실제 정상 마감 판정에서만 호출합니다.
    /// </summary>
    internal bool TryRecordTrickStageClear(string stageId)
    {
        _trickCafeProgress ??= new TrickCafeProgressData();

        return _trickCafeProgress.TryMarkCleared(stageId);
    }

    private void EndTrickCafeDay()
    {
        ITrickCafeIntegration integration = _activeTrickCafe;
        _activeTrickCafe = null;
        ActiveTrickCafeStageId = null;
        if (integration == null) return;
        try { integration.EndDay(); }
        catch (System.Exception exception) { Debug.LogException(exception, this); }
    }
    private double _orderDeadline;
    private double _closeDeadline;
    private double _feverDeadline;
    private int _feverCharge;
    private bool _openingWaterPlaced;
    private bool _openingMilkPlaced;

    public static CGameManager Instance { get; private set; }
    public EBusinessState BusinessState { get; private set; }
    public int CurrentDay { get; private set; }
    public int AcknowledgedUnlockDay { get; private set; }
    public bool IsOpeningNight => _useOpeningTutorial && CurrentDay == 0 && BusinessState == EBusinessState.Closed;
    public bool IsOpeningDay => _useOpeningTutorial && CurrentDay == 1 && BusinessState != EBusinessState.Closed;
    public bool IsPreparingSecondDay => _useOpeningTutorial && CurrentDay == 1 && BusinessState == EBusinessState.Closed;
    public bool NeedsOpeningWaterSetup => IsPreparingSecondDay && !_openingWaterPlaced;
    public bool IsPreparingThirdDay => _useOpeningTutorial && CurrentDay == 2 && BusinessState == EBusinessState.Closed;
    public bool NeedsOpeningMilkSetup => IsPreparingThirdDay && !_openingMilkPlaced;
    public bool IsSecondDay => _useOpeningTutorial && CurrentDay == 2 && BusinessState != EBusinessState.Closed;
    public bool IsThirdDay => _useOpeningTutorial && CurrentDay == 3 && BusinessState != EBusinessState.Closed;
    public bool IsPreparingFifthDay => _useOpeningTutorial && CurrentDay == WhippedCreamUnlockNight
        && BusinessState == EBusinessState.Closed;
    public bool IsFifthDay => _useOpeningTutorial && CurrentDay == OpeningTutorialLastDay
        && BusinessState != EBusinessState.Closed;
    public bool IsWaitingForTutorialServe => TutorialDrinkId >= 0;
    public bool UsesStoryProgression => _useOpeningTutorial;
    public int CompletedStoryDays => Mathf.Max(0, CurrentDay - (BusinessState == EBusinessState.Closed ? 0 : 1));
    public bool AreUpgradesUnlocked => !_useOpeningTutorial || CompletedStoryDays >= ShopUnlockNight;
    public bool IsWhippedCreamUnlocked => !_useOpeningTutorial || CompletedStoryDays >= WhippedCreamUnlockNight;
    public EMachineAvailable AvailableMachines => GetAvailableMachines(CompletedStoryDays);
    private EMachineAvailable GetAvailableMachines(int days)
    {
        if (!_useOpeningTutorial) return _availableMachine & ~EMachineAvailable.WhippedCream;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (_debugUnlockAllMachines) days = Mathf.Max(days, FruitJuicerUnlockNight);
#endif
        EMachineAvailable available = EMachineAvailable.Coffee;
        if (days >= 1) available |= EMachineAvailable.Water;
        if (days >= 2) available |= EMachineAvailable.Milk;
        if (days >= ChocolateUnlockNight) available |= EMachineAvailable.Chocolate;
        if (days >= MatchaAndSteamUnlockNight)
            available |= EMachineAvailable.Matcha | EMachineAvailable.SteamedMilk;
        if (days >= SparklingModeUnlockNight) available |= EMachineAvailable.SparklingWater | EMachineAvailable.Tea;
        if (days >= IcedTeaUnlockNight) available |= EMachineAvailable.IcedTea;
        if (days >= FruitJuicerUnlockNight) available |= EMachineAvailable.FruitJuicer;
        return available;
    }
    private float ActiveBusinessDuration => Mathf.Max(1f, CurrentDay switch
    {
        1 when IsOpeningDay => _firstDayDuration,
        2 => _secondDayDuration,
        3 => _thirdDayDuration,
        4 => _fourthDayDuration,
        5 => _fifthDayDuration,
        6 => _sixthDayDuration,
        7 => _seventhDayDuration,
        8 => _eighthDayDuration,
        9 => _ninthDayDuration,
        _ => _businessDuration
    });
    public int ServedOrders { get; private set; }
    public int DailyRevenue { get; private set; }
    public int Balance { get; private set; } = StartingBalance;

    public int TrayCapacity => GetUpgradeValue(ECafeUpgrade.Tray, GetUpgradeLevel(ECafeUpgrade.Tray));
    public int CustomerCapacity => GetUpgradeValue(ECafeUpgrade.Customers, GetUpgradeLevel(ECafeUpgrade.Customers));
    public int PreviewBounces => GetUpgradeValue(ECafeUpgrade.PathGuide, GetUpgradeLevel(ECafeUpgrade.PathGuide));
    public CCafeFeverSettings GetFeverSettings(int level)
        => GetUpgradeDefinition(ECafeUpgrade.Fever)?.FeverAtLevel(level) ?? default;

    private CCafeFeverSettings FeverSettings => GetFeverSettings(GetUpgradeLevel(ECafeUpgrade.Fever));
    public bool IsFeverUnlocked => FeverSettings.Duration > 0f;
    public bool IsFeverActive => BusinessState == EBusinessState.Open && Time.timeAsDouble < _feverDeadline;
    public bool CanActivateFever => IsFeverUnlocked && IsTakingOrders && !IsFeverActive
        && _feverCharge >= FullFeverCharge;
    public float CustomerOrderInterval => IsFeverActive ? Mathf.Max(0.1f, FeverSettings.OrderInterval) : DefaultOrderInterval;
    public float CupLaunchSpeedMultiplier => IsFeverActive ? 1f + FeverSettings.CupSpeedBonusPercent / 100f : 1f;

    public float PreparationTimeLeft => BusinessState == EBusinessState.Preparing ? TimeLeft(_preparationDeadline) : 0f;

    public bool IsTakingOrders => BusinessState == EBusinessState.Open && (IsWaitingForTutorialServe || Time.timeAsDouble < _orderDeadline);
    public bool CanServeOrders => BusinessState == EBusinessState.Open && (IsWaitingForTutorialServe || Time.timeAsDouble < _closeDeadline);
    public bool CanMakeDrinks => BusinessState == EBusinessState.Preparing || CanServeOrders;
    public bool IsClosing => BusinessState == EBusinessState.Open && !IsTakingOrders;
    public float BusinessTimeLeft => IsWaitingForTutorialServe ? ActiveBusinessDuration
        : TimeLeft(IsClosing ? _closeDeadline : _orderDeadline);
    public float FeverTimeLeft => TimeLeft(_feverDeadline);
    public double FeverStartedAt { get; private set; }
    public float BusinessProgress => Mathf.Clamp01(BusinessTimeLeft /
        (IsClosing ? Mathf.Max(0.01f, _closingDuration) : ActiveBusinessDuration));
    public float FeverProgress => IsFeverActive
        ? Mathf.Clamp01(FeverTimeLeft / FeverSettings.Duration)
        : _feverCharge / (float)FullFeverCharge;
    public int FeverTip => GetUpgradeValue(ECafeUpgrade.Fever, GetUpgradeLevel(ECafeUpgrade.Fever));

    private static float TimeLeft(double deadline) => Mathf.Max(0f, (float)(deadline - Time.timeAsDouble));

    private void Awake()
    {
        if (Instance == null)
        {
            _upgradeCatalog = Resources.Load<CCafeUpgradeCatalogSO>(CCafeUpgradeCatalogSO.ResourcePath);
            if (_upgradeCatalog == null) Debug.LogError("업그레이드 설정을 찾을 수 없습니다.", this);
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }
    private void Start()
    {
        // 업그레이드 상점이 붙기 전까지 기계와 강화 조건을 모두 열어둠.
        _availableMachine = EMachineAvailable.Coffee | EMachineAvailable.Water | EMachineAvailable.Milk
            | EMachineAvailable.Chocolate | EMachineAvailable.Matcha
            | EMachineAvailable.Tea | EMachineAvailable.Syrup
            | EMachineAvailable.SparklingWater | EMachineAvailable.SteamedMilk | EMachineAvailable.SparklingWaterMachine
            | EMachineAvailable.IcedTea | EMachineAvailable.FruitJuicer;
        RefreshFriendContentUnlocks(true);
    }

    public bool TryReadSlot(int slot, IReadOnlyList<CMachineSlot> slots, out CSaveData data)
    {
        data = null;
        return CSaveManager.IsValidSlot(slot)
            && CSaveManager.TryLoad(CSaveManager.GetSavePath(slot), out data, false)
            && (data == null || ValidateCheckpoint(data, slots, out _));
    }

    public enum SlotStartResult
    {
        Started,
        Unavailable,
        ReadFailed,
        InitialWriteFailed,
    }

    public SlotStartResult TryStartSlot(int slot, IReadOnlyList<CMachineSlot> slots, int sceneHandle)
    {
        // 슬롯 이동은 타이틀에서 새로 열린 씬에서만 한다.
        if (!SupportsSaveSlots || _startedSceneHandle == sceneHandle || !CSaveManager.IsValidSlot(slot)) return SlotStartResult.Unavailable;

        var slotIds = new HashSet<string>();
        foreach (CMachineSlot machineSlot in slots)
        {
            if (machineSlot == null || string.IsNullOrEmpty(machineSlot.SlotId) || !slotIds.Add(machineSlot.SlotId))
                return SlotStartResult.Unavailable;
        }

        SlotStartResult result = StartSlotFromPath(CSaveManager.GetSavePath(slot), slots, sceneHandle);
        if (result == SlotStartResult.Started) CSaveManager.RememberStartedSlot(slot);
        return result;
    }

    private SlotStartResult StartSlotFromPath(string path, IReadOnlyList<CMachineSlot> slots, int sceneHandle)
    {
        if (!CSaveManager.TryLoad(path, out CSaveData data)) return SlotStartResult.ReadFailed;
        Dictionary<string, MachineSaveData> machines = null;
        if (data != null && !ValidateCheckpoint(data, slots, out machines)) return SlotStartResult.ReadFailed;
        if (data == null)
        {
            data = new CSaveData
            {
                version = CSaveManager.Version,
                balance = StartingBalance,
                upgrades = new Dictionary<ECafeUpgrade, int>(),
                machines = new List<MachineSaveData>(),
                storedMachines = new List<MachineSaveData>(),
                customers = new List<CustomerSaveData>()
            };
            for (int i = 0; i < _upgradeLevels.Length; i++) data.upgrades.Add((ECafeUpgrade)i, 0);
            foreach (CMachineSlot machineSlot in slots) data.machines.Add(machineSlot.Capture());
            if (!CSaveManager.TrySave(path, data, replaceExisting: false)) return SlotStartResult.InitialWriteFailed;
        }

        _canSave = false;
#if UNITY_EDITOR
        _debugNextDayVisitors.Clear();
#endif
        EndTrickCafeDay();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        _debugUnlockAllMachines = false;
#endif
        BusinessState = EBusinessState.Closed;
        _dailyMenu = null;
        ServedOrders = 0;
        DailyRevenue = 0;
        _orderDeadline = _closeDeadline = 0d;
        ResetFever();
        ApplyCheckpoint(data, slots, machines);
        _savePath = path;
        _saveSlots = slots;
        _startedSceneHandle = sceneHandle;
        _canSave = true;
        CheckpointSaveFailed = false;
        CSoundManager.Instance?.TryRecordBandEnsemble();
        return SlotStartResult.Started;
    }

    private bool ValidateCheckpoint(CSaveData data, IReadOnlyList<CMachineSlot> slots,
        out Dictionary<string, MachineSaveData> bySlot)
    {
        bySlot = null;
        if (data.completedDays < 0 || data.completedDays == int.MaxValue || data.balance < 0
            || data.acknowledgedUnlockDay < 0 || data.acknowledgedUnlockDay > Mathf.Min(FruitJuicerUnlockNight, data.completedDays)
            || data.upgrades == null || data.machines == null || data.customers == null
            || data.upgrades.Count != _upgradeLevels.Length || data.machines.Count != slots.Count
            || !CCafeFurnitureRules.Validate(data.furniture))
            return false;

        // 최초 설치 후 팔았을 수 있으니 수조에 남은 기계와 설치 이력은 따로 확인한다.
        if (data.waterPlaced && data.completedDays < 1 || !data.waterPlaced && data.completedDays >= 2) return false;
        if (data.milkPlaced && data.completedDays < 2 || !data.milkPlaced && data.completedDays >= 3) return false;

        for (int i = 0; i < _upgradeLevels.Length; i++)
        {
            ECafeUpgrade kind = (ECafeUpgrade)i;
            if (!data.upgrades.TryGetValue(kind, out int level) || level < 0
                || (data.completedDays < 3 && level > 0)
                || level > (GetUpgradeDefinition(kind)?.MaxLevel ?? 0)) return false;
        }

        var customerIds = new HashSet<int>();
        foreach (CustomerSaveData customer in data.customers)
        {
            if (customer == null || customer.customerId <= 0 || customer.affinity < 0
                || !customerIds.Add(customer.customerId)) return false;
        }

        bySlot = new Dictionary<string, MachineSaveData>();
        foreach (MachineSaveData machine in data.machines)
        {
            if (machine == null || string.IsNullOrEmpty(machine.slotId)
                || !bySlot.TryAdd(machine.slotId, machine)) return false;
        }

        // 이전 빌드에서 3일차 마감 뒤 설치한 기계와 강화도 불러오되, 실제 출력은 현재 해금 규칙을 따른다.
        EMachineAvailable available = data.completedDays >= 3
            ? _availableMachine | EMachineAvailable.WhippedCream
            : GetAvailableMachines(data.completedDays);
        foreach (CMachineSlot slot in slots)
        {
            if (slot == null || string.IsNullOrEmpty(slot.SlotId)
                || !bySlot.TryGetValue(slot.SlotId, out MachineSaveData saved) || !slot.CanRestore(saved, available))
                return false;
        }

        if (data.storedMachines != null)
        {
            foreach (MachineSaveData saved in data.storedMachines)
            {
                if (saved == null || saved.slotId != string.Empty) return false;
                CMachineSO machine = CMachineSO.FindById(saved.machineId);
                if (machine == null || machine.Id <= 0 || machine.BasicModeling == null || machine.BasicOutput == null
                    || machine.InstallationCondition == EMachineAvailable.WhippedCream
                    || !available.HasFlag(machine.InstallationCondition)
                    || !machine.IsValidOutputVariant(saved.outputVariant)
                    || (saved.enhancedOutput && !saved.upgraded)
                    || (saved.upgraded && (!machine.UpgradeAvailable || machine.EnhancedOutput == null))) return false;
            }
        }

        if (data.completedDays == 0 && (data.storedMachines?.Count ?? 0) == 0
            && !data.machines.Exists(machine => machine.machineId > 0
                && CMachineSO.FindById(machine.machineId).InstallationCondition == EMachineAvailable.Coffee)) return false;

        return true;
    }

    private void ApplyCheckpoint(CSaveData data, IReadOnlyList<CMachineSlot> slots,
        Dictionary<string, MachineSaveData> machines)
    {
        // [추가] 현재 저장 슬롯의 진행 기록을 복원합니다.
        // 구버전 세이브에 필드가 없다면 빈 진행 기록으로 처리합니다.
        _trickCafeProgress =
            data.trickCafeProgress ?? new TrickCafeProgressData();

        _trickCafeProgress.Normalize();     // [추가]null, 중복 및 빈 ID를 정리합니다.

        if (machines != null)
        {
            foreach (CMachineSlot slot in slots) slot.Restore(machines[slot.SlotId]);
        }
        CurrentDay = data.completedDays;
        Balance = data.balance;
        _openingWaterPlaced = data.waterPlaced;
        _openingMilkPlaced = data.milkPlaced;
        AcknowledgedUnlockDay = data.acknowledgedUnlockDay;
        foreach (var entry in data.upgrades) _upgradeLevels[(int)entry.Key] = entry.Value;
        _storedMachines.Clear();
        if (data.storedMachines != null) _storedMachines.AddRange(data.storedMachines);
        CCustomerProgressStore.Restore(data.customers);
        RefreshFriendContentUnlocks(true);
        _furniture.Clear();
        foreach (CFurnitureSaveData owned in data.furniture)
        {
            bool blocksEntrance = owned.placed && CCafeFurnitureRules.BlocksEntrance(CCafeFurnitureRules.Find(owned.id), owned);
            _furniture.Add(blocksEntrance ? new CFurnitureSaveData { id = owned.id } : owned);
        }
        RestoreGramophoneCollection(data);
        Achievements.Restore(data.achievements, CurrentDay, _furniture.Exists(item => item.placed));
        GrantAchievementRewards();
        FurnitureRevision++;
    }

    private void RestoreGramophoneCollection(CSaveData data)
    {
        _purchasedCafeTrackIds.Clear();
        if (data.purchasedCafeTrackIds != null)
            _purchasedCafeTrackIds.UnionWith(data.purchasedCafeTrackIds);

        CSoundManager audio = CSoundManager.Instance;
        _cafeOpenTrackId = OwnsCafeTrack(audio?.FindCafeTrack(data.cafeOpenTrackId)) ? data.cafeOpenTrackId : null;
        _cafeClosedTrackId = OwnsCafeTrack(audio?.FindCafeTrack(data.cafeClosedTrackId)) ? data.cafeClosedTrackId : null;
        audio?.RestoreCafeMusic(_cafeOpenTrackId, _cafeClosedTrackId);
    }

    internal bool OwnsCafeTrack(CBusinessTrack track)
        => track != null && track.IsValid && (track.Price == 0 || _purchasedCafeTrackIds.Contains(track.Id));

    internal bool TryBuyCafeTrack(string trackId)
    {
        CBusinessTrack track = CSoundManager.Instance?.FindCafeTrack(trackId);
        if (!IsBgmChangeUnlocked || FindFurniture(CCafeFurnitureRules.GramophoneId)?.placed != true || track == null
            || !track.IsValid || track.Price <= 0 || Balance < track.Price
            || !_purchasedCafeTrackIds.Add(track.Id)) return false;

        Balance -= track.Price;
        SaveCheckpoint();
        return true;
    }

    internal bool TrySelectGramophoneTrack(EBackgroundSound phase, string trackId)
    {
        CSoundManager audio = CSoundManager.Instance;
        if (!IsBgmChangeUnlocked || FindFurniture(CCafeFurnitureRules.GramophoneId)?.placed != true
            || !OwnsCafeTrack(audio?.FindCafeTrack(trackId))
            || audio?.TrySelectCafeTrack(phase, trackId) != true) return false;
        if (phase == EBackgroundSound.CafeOpen) _cafeOpenTrackId = trackId;
        else _cafeClosedTrackId = trackId;
        SaveCheckpoint(); // During business this defers to the normal closing checkpoint.
        return true;
    }

    internal CFurnitureSaveData FindFurniture(string id) => _furniture.Find(item => item.id == id);

    internal bool TryBuyFurniture(CCafeFurnitureItem item)
    {
        if (!CanManageFurniture || item == null || item.RewardOnly || FindFurniture(item.Id) != null || Balance < item.Price)
            return false;
        _furniture.Add(new CFurnitureSaveData { id = item.Id });
        Balance -= item.Price;
        SaveFurnitureChange();
        return true;
    }

    internal bool TryPlaceFurniture(CCafeFurnitureItem item, CFurnitureSaveData placement)
    {
        if (!CanManageFurniture || item == null || placement?.id != item.Id || !placement.placed
            || !CCafeFurnitureRules.Fits(item, placement, _furniture)) return false;
        int index = _furniture.FindIndex(candidate => candidate.id == item.Id);
        if (index < 0) return false;
        _furniture[index] = placement;
        Achievements.RecordFurniture();
        GrantAchievementRewards();
        SaveFurnitureChange();
        return true;
    }

    internal bool TryStoreFurniture(string id)
    {
        CFurnitureSaveData owned = FindFurniture(id);
        if (!CanManageFurniture || owned == null || !owned.placed) return false;
        _furniture[_furniture.IndexOf(owned)] = new CFurnitureSaveData { id = id };
        SaveFurnitureChange();
        return true;
    }

    // Reward ownership itself is persisted in the same furniture list, so repeated
    // checks and restored saves cannot duplicate a completion reward.
    private void GrantAchievementRewards()
    {
        if (Achievements.ManufactureComplete) GrantAchievementFurniture("reward-golden-cup");
        if (Achievements.BusinessComplete) GrantAchievementFurniture("reward-honor-sign");
        if (Achievements.MemoriesComplete) GrantAchievementFurniture("reward-friend-photo");
        // The future challenge tab will grant reward-challenge-trophy.
    }

    internal bool GrantAchievementFurniture(string id)
    {
        if (CCafeFurnitureRules.Find(id)?.RewardOnly != true || FindFurniture(id) != null) return false;
        _furniture.Add(new CFurnitureSaveData { id = id });
        FurnitureRevision++;
        return true;
    }

    internal void RecordManufacturedDrink(CDrinkSO drink, int bounceCount, bool firstFinishOfShot)
    {
        if (!CanMakeDrinks) return;
        Achievements.RecordManufacture(drink, bounceCount, firstFinishOfShot);
        GrantAchievementRewards();
    }

    internal void RefreshFriendAchievements()
    {
        Achievements.RefreshFriends();
        GrantAchievementRewards();
    }

    internal void RecordFriendTalk()
    {
        Achievements.RecordTalk();
        RefreshFriendAchievements();
        SaveCheckpoint();
    }

    internal void RecordBandEnsemble()
    {
        if (Achievements.EnsembleComplete) return;
        Achievements.RecordEnsemble();
        GrantAchievementRewards();
        SaveCheckpoint();
    }

    private void SaveFurnitureChange()
    {
        FurnitureRevision++;
        SaveCheckpoint();
    }

    public bool CheckpointSaveFailed { get; private set; }

    public void SaveCheckpoint()
    {
        // 영업 중에는 직전 준비 상태를 유지하고, 마감된 뒤에만 매출과 호감도를 반영한다.
        if (!_canSave || BusinessState != EBusinessState.Closed
            || _startedSceneHandle != UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle) return;

        var data = new CSaveData
        {
            version = CSaveManager.Version,
            completedDays = CompletedStoryDays,
            balance = Balance,
            trickCafeProgress = _trickCafeProgress, // [추가] 묘기카페 클리어 기록을 기존 세이브에 포함합니다.
            waterPlaced = _openingWaterPlaced,
            milkPlaced = _openingMilkPlaced,
            acknowledgedUnlockDay = AcknowledgedUnlockDay,
            upgrades = new Dictionary<ECafeUpgrade, int>(),
            machines = new List<MachineSaveData>(),
            storedMachines = new List<MachineSaveData>(_storedMachines),
            customers = CCustomerProgressStore.Capture(),
            furniture = new List<CFurnitureSaveData>(_furniture),
            achievements = Achievements.Capture(),
            cafeOpenTrackId = _cafeOpenTrackId,
            cafeClosedTrackId = _cafeClosedTrackId,
            purchasedCafeTrackIds = new List<string>(_purchasedCafeTrackIds)
        };
        for (int i = 0; i < _upgradeLevels.Length; i++)
            data.upgrades.Add((ECafeUpgrade)i, _upgradeLevels[i]);

        foreach (CMachineSlot slot in _saveSlots) data.machines.Add(slot.Capture());
        CheckpointSaveFailed = !CSaveManager.TrySave(_savePath, data);
    }

#if UNITY_EDITOR
    private readonly HashSet<int> _debugNextDayVisitors = new HashSet<int>();
    internal bool IsDebugVisitPending(int customerId) => _debugNextDayVisitors.Contains(customerId);
    internal void CompleteDebugVisit(int customerId) => _debugNextDayVisitors.Remove(customerId);

    public bool CanAdjustFriendAffinityForDebug => Application.isPlaying
        && (!SupportsSaveSlots || _startedSceneHandle.HasValue);

    public double GetFriendAffinityForDebug(int customerId)
        => CCustomerProgressStore.GetAffinity(customerId);

    public bool TryMaxFriendAffinityForDebug(CCustomerSO friend)
    {
        if (!CanAdjustFriendAffinityForDebug || friend == null || !friend.IsSpecialCustomer || friend.CustomerID <= 0)
            return false;

        double current = CCustomerProgressStore.GetAffinity(friend.CustomerID);
        _debugNextDayVisitors.Add(friend.CustomerID);

        // A modified test run must not overwrite the player's saved progress.
        _canSave = false;
        CheckpointSaveFailed = false;
        CCustomerProgressStore.IncreaseAffinity(friend.CustomerID, friend.RequiredAffinity - current, friend.RequiredAffinity);
        RefreshFriendAchievements();
        return true;
    }
#endif

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    internal bool CanSkipTutorialForDebug =>
        UsesStoryProgression && BusinessState == EBusinessState.Closed && CurrentDay < DebugDayTwelvePreviousNight;

    internal bool TrySkipTutorialForDebug()
    {
        if (!CanSkipTutorialForDebug) return false;

        // 건너뛴 진행은 이번 실행에서만 사용한다.
        _canSave = false;
        CheckpointSaveFailed = false;
        _debugUnlockAllMachines = true;
        CurrentDay = DebugDayTwelvePreviousNight;
        AcknowledgedUnlockDay = CurrentDay;
        _openingWaterPlaced = true;
        _openingMilkPlaced = true;
        return true;
    }
#endif

    public static bool IsTutorialUnlockNight(int day)
        => day == 1 || day == 2 || day == WhippedCreamUnlockNight
            || day == ShopUnlockNight || day == ChocolateUnlockNight || day == MatchaAndSteamUnlockNight
            || day == SparklingModeUnlockNight || day == IcedTeaUnlockNight
            || day == FruitJuicerUnlockNight || day == FurnitureUnlockNight;

    public void AcknowledgeUnlock(int day)
    {
        if (day != CompletedStoryDays || day <= AcknowledgedUnlockDay || !IsTutorialUnlockNight(day)) return;
        AcknowledgedUnlockDay = day;
        SaveCheckpoint();
    }

    public bool IsMachineAvailable(EMachineAvailable machine)
    {
        return (AvailableMachines & machine) == machine;
    }

    public bool IsInstallableMachine(CMachineSO machine)
        => machine != null && machine.Id > 0 && machine.BasicModeling != null && machine.BasicOutput != null
            && machine.InstallationCondition != EMachineAvailable.WhippedCream
            && machine.InstallationCondition != EMachineAvailable.Tea
            && machine.InstallationCondition != EMachineAvailable.SparklingWaterMachine
            && IsMachineAvailable(machine.InstallationCondition);

    private int CountInstalledMachines(CMachineSO machine, IReadOnlyList<CMachineSlot> slots)
    {
        int count = 0;
        slots = slots ?? _saveSlots;
        if (slots != null)
            foreach (CMachineSlot slot in slots)
                if (slot != null && slot.HasMachine && slot.MachineData?.Id == machine.Id) count++;
        return count;
    }

    private int CountStoredMachines(CMachineSO machine, bool? upgraded = null)
    {
        int count = 0;
        foreach (MachineSaveData stored in _storedMachines)
            if (stored.machineId == machine.Id && (!upgraded.HasValue || stored.upgraded == upgraded.Value)) count++;
        return count;
    }

    public int GetAvailableMachineCount(CMachineSO machine, IReadOnlyList<CMachineSlot> slots = null,
        bool upgraded = false)
    {
        if (!IsInstallableMachine(machine)) return 0;
        int stored = CountStoredMachines(machine, upgraded);
        // The free unlock copy is always basic, and only exists if no copy is owned.
        return !upgraded && stored == 0 && CountStoredMachines(machine, true) == 0
            && CountInstalledMachines(machine, slots) == 0 ? 1 : stored;
    }

    public int GetOwnedMachineCount(CMachineSO machine)
        => !IsInstallableMachine(machine) ? 0
            : Mathf.Max(1, CountInstalledMachines(machine, null) + CountStoredMachines(machine));

    public bool CanBuyMachine(CMachineSO machine)
        => BusinessState == EBusinessState.Closed && AreUpgradesUnlocked && IsInstallableMachine(machine)
            && Balance >= ExtraMachinePrice && GetOwnedMachineCount(machine) < MachinePurchaseLimit;

    public bool TryBuyMachine(CMachineSO machine)
    {
        if (!CanBuyMachine(machine)) return false;

        // If the free copy has not been placed yet, store both copies explicitly.
        if (CountInstalledMachines(machine, null) + CountStoredMachines(machine) == 0)
            _storedMachines.Add(new MachineSaveData { slotId = string.Empty, machineId = machine.Id });

        _storedMachines.Add(new MachineSaveData { slotId = string.Empty, machineId = machine.Id });
        Balance -= ExtraMachinePrice;
        SaveCheckpoint();
        return true;
    }

    public bool TryPlaceOwnedMachine(CMachineSO machine, CMachineSlot slot, CShootingManager shooting, bool upgraded = false)
    {
        if (slot == null || slot.HasMachine || shooting == null || !shooting.CanPlaceMachine
            || GetAvailableMachineCount(machine, shooting.MachineSlots, upgraded) == 0) return false;

        int storedIndex = _storedMachines.FindIndex(saved => saved.machineId == machine.Id && saved.upgraded == upgraded);
        if (storedIndex < 0) return slot.TryInstall(machine.BasicModeling, machine);

        MachineSaveData saved = _storedMachines[storedIndex];
        saved.slotId = slot.SlotId;
        if (!slot.CanRestore(saved, AvailableMachines))
        {
            saved.slotId = string.Empty;
            return false;
        }

        slot.Restore(saved, machine);
        _storedMachines.RemoveAt(storedIndex);
        return true;
    }

    public bool TryUpgradeMachine(CMachineSlot slot, CShootingManager shooting)
    {
        if (shooting == null || shooting.InFlight || slot == null || Balance < MachineUpgradePrice
            || !slot.TryUpgrade()) return false;

        Balance -= MachineUpgradePrice;
        SaveCheckpoint();
        return true;
    }

    public bool TryRecoverMachine(CMachineSlot slot, CShootingManager shooting)
    {
        if (shooting == null || shooting.InFlight || slot == null || !slot.HasMachine
            || slot.MachineData == null || slot.MachineData.Id <= 0) return false;

        MachineSaveData saved = slot.Capture();
        saved.slotId = string.Empty;
        if (!slot.TryRemove()) return false;
        _storedMachines.Add(saved);
        SaveCheckpoint();
        return true;
    }

    public int GetUpgradeLevel(ECafeUpgrade type)
    {
        int index = (int)type;
        return AreUpgradesUnlocked && index >= 0 && index < _upgradeLevels.Length ? _upgradeLevels[index] : 0;
    }

    public CCafeUpgradeDefinition GetUpgradeDefinition(ECafeUpgrade type)
        => _upgradeCatalog != null ? _upgradeCatalog.Find(type) : null;

    public int GetUpgradeValue(ECafeUpgrade type, int level)
    {
        CCafeUpgradeDefinition definition = GetUpgradeDefinition(type);
        int value = definition?.ValueAtLevel(level) ?? 0;
        switch (type)
        {
            case ECafeUpgrade.Tray: return Mathf.Clamp(definition == null ? 3 : value, 1, CFinishedDrinkTray.MaxSlots);
            case ECafeUpgrade.Customers: return Mathf.Clamp(definition == null ? 3 : value, 1, CCustomerOrderManager.MaxOrders);
            case ECafeUpgrade.PathGuide: return Mathf.Clamp(definition == null ? 1 : value, 0, CShootingManager.MaxWallContacts);
            case ECafeUpgrade.Fever: return level <= 0 ? 0 : value;
            default: return value;
        }
    }

    public int GetUpgradePrice(ECafeUpgrade type)
        => GetUpgradeDefinition(type)?.PriceForNextLevel(GetUpgradeLevel(type)) ?? 0;

    public bool TryBuyUpgrade(ECafeUpgrade type)
    {
        if (BusinessState != EBusinessState.Closed || !AreUpgradesUnlocked) return false;

        int price = GetUpgradePrice(type);
        if (price <= 0 || Balance < price) return false;

        Balance -= price;
        _upgradeLevels[(int)type]++;
        SaveCheckpoint();
        return true;
    }

    public static bool IsOpeningDrink(CDrinkSO drink)
        => drink != null && (drink.Id == OpeningEspressoId || drink.Id == OpeningAmericanoId);

    public bool IsDrinkOnDailyMenu(CDrinkSO drink) => _dailyMenu == null || _dailyMenu.Contains(drink);

    public int TutorialDrinkId => IsOpeningDay && ServedOrders == 0 ? OpeningEspressoId
        : IsSecondDay && ServedOrders == 0 ? OpeningAmericanoId
        : IsThirdDay && ServedOrders == 0 ? OpeningLatteId
        : IsThirdDay && ServedOrders == 1 ? OpeningAmericanoId
        : IsFifthDay && ServedOrders == 0 ? OpeningConPannaId : -1;

    public void CompleteOpeningWaterPlacement()
    {
        if (NeedsOpeningWaterSetup) _openingWaterPlaced = true;
    }

    public void CompleteOpeningMilkPlacement()
    {
        if (NeedsOpeningMilkSetup) _openingMilkPlaced = true;
    }

    internal bool TryPrepareBusiness(IReadOnlyCollection<CDrinkSO> menu, bool openingRecipesReady,
        bool thirdDayRecipesReady, out HashSet<CDrinkSO> nextMenu)
    {
        nextMenu = null;
        if (BusinessState != EBusinessState.Closed || (IsPreparingThirdDay && (NeedsOpeningMilkSetup || !thirdDayRecipesReady)))
            return false;

        if (IsOpeningNight || IsPreparingSecondDay)
        {
            bool first = IsOpeningNight;
            if (!first && (!_openingWaterPlaced || !openingRecipesReady)) return false;
            nextMenu = new HashSet<CDrinkSO>();
            foreach (CDrinkSO drink in Resources.LoadAll<CDrinkSO>("SODatas/DrinkSO"))
            {
                if (drink.Id == OpeningEspressoId || (!first && drink.Id == OpeningAmericanoId))
                    nextMenu.Add(drink);
            }
            if (nextMenu.Count != (first ? 1 : 2)) return false;
        }
        else
        {
            if (menu != null && menu.Count == 0) return false;
            nextMenu = menu != null ? new HashSet<CDrinkSO>(menu) : null;
        }

        SaveCheckpoint();
        return !CheckpointSaveFailed;
    }

    internal bool StartBusinessPreparation(HashSet<CDrinkSO> nextMenu, string stageId = null)
    {
        if (BusinessState != EBusinessState.Closed || !CanSelectTrickCafeStage(stageId)) return false;

        HashSet<CDrinkSO> previousMenu = _dailyMenu;
        int previousOrders = ServedOrders;
        int previousRevenue = DailyRevenue;
        _dailyMenu = nextMenu;
        CurrentDay++;

        ServedOrders = 0;
        DailyRevenue = 0;
        ResetFever();
        _preparationDeadline = Time.timeAsDouble + OpeningPreparationDuration;
        BusinessState = EBusinessState.Preparing;

        // 전환과 기존 영업 준비가 모두 성공한 경우에만 선택한 도전을 적용합니다.
        if (stageId != null)
        {
            _activeTrickCafe = TrickCafe;
            ActiveTrickCafeStageId = stageId;
            try
            {
                _activeTrickCafe.BeginDay(stageId);
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception, this);
                EndTrickCafeDay();
                BusinessState = EBusinessState.Closed;
                _preparationDeadline = 0d;
                CurrentDay--;
                _dailyMenu = previousMenu;
                ServedOrders = previousOrders;
                DailyRevenue = previousRevenue;
                return false;
            }
        }
        return true;
    }

    private void StartBusinessClock()
    {
        _orderDeadline = Time.timeAsDouble + ActiveBusinessDuration;
        _closeDeadline = _orderDeadline + Mathf.Max(0f, _closingDuration);
    }

    private void Update()
    {
        if (BusinessState == EBusinessState.Preparing && Time.timeAsDouble >= _preparationDeadline)
        {
            BusinessState = EBusinessState.Open;
            if (!IsWaitingForTutorialServe) StartBusinessClock();
        }

        if (BusinessState == EBusinessState.Open && !CanServeOrders) CloseBusiness();
    }

    public int GetEffectiveSellPrice(int basePrice)
    {
        basePrice = Mathf.Max(0, basePrice);
        int increasePercent = GetUpgradeValue(ECafeUpgrade.DrinkPrice, GetUpgradeLevel(ECafeUpgrade.DrinkPrice));
        // 판매가는 정수 G라서, 소수점이 있는 경우 올림합니다.
        long increasedPrice = basePrice + ((long)basePrice * increasePercent + 99L) / 100L;
        return (int)System.Math.Min(int.MaxValue, increasedPrice);
    }

    public void RecordServedOrder(int sellPrice, int drinkId, bool minimumBounce = false)
    {
        if (!CanServeOrders || (IsWaitingForTutorialServe && drinkId != TutorialDrinkId)) return;
        bool tutorialServe = IsWaitingForTutorialServe;
        bool feverActive = IsFeverActive;
        int reward = GetEffectiveSellPrice(sellPrice) + (feverActive ? FeverTip : 0);
        DailyRevenue += reward;
        Balance += reward;
        ServedOrders++;
        Achievements.RecordServe(reward, ServedOrders);
        GrantAchievementRewards();
        if (tutorialServe && !IsWaitingForTutorialServe) StartBusinessClock();

        if (!IsFeverUnlocked || feverActive || !IsTakingOrders) return;
        int charge = ServeFeverCharge + (minimumBounce ? MinimumBounceCharge : 0);
        charge = charge * (100 + FeverSettings.ChargeBonusPercent) / 100;
        _feverCharge = Mathf.Min(FullFeverCharge, _feverCharge + charge);
    }

    public bool TryActivateFever()
    {
        if (!CanActivateFever) return false;
        _feverCharge = 0;
        FeverStartedAt = Time.timeAsDouble;
        _feverDeadline = FeverStartedAt + FeverSettings.Duration;
        Achievements.RecordFever();
        GrantAchievementRewards();
        CSoundManager.Instance?.PlaySE(EEffectSound.FeverStart);
        return true;
    }

    private void ResetFever()
    {
        _feverCharge = 0;
        _feverDeadline = FeverStartedAt = 0d;
    }
    // [추가] 기존 정상 마감 호출 유지
    public void CloseBusiness()
    {
        CloseBusiness(true);
    }

    public void CloseBusiness(bool countTrickClear)
    {
        if (BusinessState == EBusinessState.Closed) return;

        bool wasOpen = BusinessState == EBusinessState.Open;        // [추가] 실제 영업 중이었는지 먼저 기억합니다.
        BusinessState = EBusinessState.Closed;
        _preparationDeadline = 0d;
        _orderDeadline = 0d;
        _closeDeadline = 0d;
        ResetFever();
        // [추가] 실제 정상 영업 마감에서만 클리어를 판정합니다.
        // EndTrickCafeDay 이전이어야 현재 StageSO가 유효합니다.
        if (countTrickClear && wasOpen && _activeTrickCafe is CTrickCafeManager trickCafe)
        {
            // 서빙 수를 전달하여 10잔 목표를 확인합니다.
            trickCafe.OnBusinessClosing(ServedOrders);
        }
        EndTrickCafeDay();
        _dailyMenu = null;
        Achievements.RecordDay(CompletedStoryDays);
        GrantAchievementRewards();
        SaveCheckpoint();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            EndTrickCafeDay();
            TrickCafe = null;
            Instance = null;
        }
    }
}
