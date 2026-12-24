using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 묘기카페 스테이지, 기믹 생성 및 제거,
/// 클리어, 해금 상태를 관리합니다.
/// </summary>
public sealed class CTrickCafeManager : MonoBehaviour, ITrickCafeIntegration
{
    [Header("스테이지 SO 목록")]

    [SerializeField]
    private List<CTrickCafeStageSO> _stages = new();

    [Header("씬 참조")]

    // WaterArea 중심에 설치할 TrickCafeRoot입니다.
    [SerializeField]
    private Transform _poolRoot;

    // 기존 ShootingManager입니다.
    [SerializeField]
    private CShootingManager _shootingManager;

    // 스테이지 ID로 SO를 찾기 위한 Dictionary입니다.
    private readonly Dictionary<string, CTrickCafeStageSO>
        _stageMap = new(StringComparer.Ordinal);

    // 이번 영업에서 생성한 기믹만 보관합니다.
    private readonly List<CTrickCafeGimmick>
        _activeGimmicks = new();

    private readonly List<CTrickCafeMirror>
        _activeMirrors = new();

    // 조준 한 번에 사용하는 임시 내구도 목록입니다.
    private readonly Dictionary<string, int>
        _previewDurability = new(StringComparer.Ordinal);

    private CGameManager _registeredOwner;
    private CTrickCafeStageSO _currentStage;

    private bool _started;
    private bool _isRegistered;
    private bool _catalogReady;
    private bool _isDayActive;
    private bool _closeProcessed;

    // 배치 또는 내구도가 변경될 때 증가합니다.
    // 기존 조준선 캐시가 오래된 상태를 사용하지 않도록 합니다.
    public int GimmickRevision { get; private set; }

    public bool IsDayActive => _isDayActive;

    public CTrickCafeStageSO CurrentStage => _currentStage;

    // ==============================================
    // 1. 전체 묘기카페 해금 여부
    // ==============================================

    public bool IsUnlocked
    {
        get
        {
            // 여기서는 기존 GameManager.IsTrickCafeUnlocked를
            // 호출하지 않습니다. 순환 호출을 막기 위해서입니다.
            if (!_isRegistered ||
                !_catalogReady ||
                _registeredOwner == null ||
                !isActiveAndEnabled)
                return false;

            foreach (CTrickCafeStageSO stage in _stages)
            {
                if (stage.IsReady &&
                    ArePrerequisitesCleared(stage))
                    return true;
            }

            return false;
        }
    }

    // ==============================================
    // 2. 기존 UI에 전달할 읽기 전용 데이터
    // ==============================================

    public IReadOnlyList<CTrickCafeStageView> Stages
    {
        get
        {
            // UI가 목록을 요청할 때 현재 언어와 기록을 사용합니다.
            var result = new List<CTrickCafeStageView>();

            if (!_catalogReady)
                return result.AsReadOnly();

            foreach (CTrickCafeStageSO stage in _stages)
            {
                string name = CLocale.Get(
                    stage.NameKey,
                    stage.FallbackName);

                string description = CLocale.Get(
                    stage.DescriptionKey,
                    stage.FallbackDescription);

                string goal = string.Format(
                    CLocale.Get(
                        "trickcafe.goal.servings",
                        "음료 {0}잔 서빙"),
                    stage.RequiredServings);

                string unlockDescription = null;

                if (!stage.IsReady)
                {
                    unlockDescription = CLocale.Get(
                        "trickcafe.stage.not_ready",
                        "준비 중인 스테이지");
                }
                else if (!ArePrerequisitesCleared(stage))
                {
                    unlockDescription = CLocale.Get(
                        "trickcafe.unlock.previous",
                        "선행 스테이지 클리어 시 해금");
                }
                else if (!PassesTutorialGate())
                {
                    unlockDescription = CLocale.Get(
                        "trickcafe.unlock.tutorial",
                        "튜토리얼 완료 후 해금");
                }

                // 기존 프로젝트에 정의된 생성자를 사용합니다.
                result.Add(new CTrickCafeStageView(
                    id: stage.StageId,
                    name: name,
                    description: description,
                    isUnlocked: CanSelectStage(stage.StageId),
                    icon: stage.Icon,
                    preview: stage.Preview,
                    isCleared:
                        _registeredOwner != null
                        && _registeredOwner.IsTrickStageCleared(
                            stage.StageId),
                    goalDescription: goal,
                    unlockDescription: unlockDescription));
            }

            return result.AsReadOnly();
        }
    }

    // ==============================================
    // 3. Unity 생명 주기와 기존 매니저 등록
    // ==============================================

    private void Start()
    {
        // 씬의 Awake 초기화가 끝난 뒤 기존 GameManager에 등록합니다.
        _started = true;

        _catalogReady = ValidateCatalog();

        if (_catalogReady)
        {
            RegisterIntegration();
        }
    }

    private void OnEnable()
    {
        // 최초 활성화에서는 Start에서 등록합니다.
        // 이후 다시 활성화될 경우 재등록합니다.
        if (_started && _catalogReady)
        {
            RegisterIntegration();
        }
    }

    private void RegisterIntegration()
    {
        if (_isRegistered || !_catalogReady)
            return;

        CGameManager owner = CGameManager.Instance;

        if (owner == null)
        {
            Debug.LogError(
                "[TrickCafe] GameManager가 없습니다.", this);
            return;
        }

        if (!owner.RegisterTrickCafe(this))
        {
            Debug.LogError(
                "[TrickCafe] 등록에 실패했습니다.", this);
            return;
        }

        _registeredOwner = owner;
        _isRegistered = true;

        Debug.Log("[TrickCafe] 등록 성공", this);
    }

    private void OnDisable()
    {
        UnregisterIntegration();
    }

    private void OnDestroy()
    {
        UnregisterIntegration();
    }

    private void UnregisterIntegration()
    {
        CGameManager owner = _registeredOwner;

        _registeredOwner = null;
        _isRegistered = false;

        if (owner != null)
        {
            owner.UnregisterTrickCafe(this);
        }

        // 등록 해제에서 이미 호출된 경우에도 안전합니다.
        EndDay();
    }

    // ==============================================
    // 4. 스테이지 원본 데이터 검사
    // ==============================================

    private bool ValidateCatalog()
    {
        _stageMap.Clear();

        if (_poolRoot == null ||
            _shootingManager == null ||
            _stages == null ||
            _stages.Count == 0)
        {
            return CatalogError(
                "PoolRoot, ShootingManager, StageSO를 확인하세요.");
        }

        foreach (CTrickCafeStageSO stage in _stages)
        {
            if (stage == null)
                return CatalogError("비어 있는 StageSO가 있습니다.");

            string id = stage.StageId;

            if (string.IsNullOrWhiteSpace(id) ||
                id != id.Trim())
                return CatalogError("잘못된 스테이지 ID입니다.");

            if (_stageMap.ContainsKey(id))
                return CatalogError($"중복 스테이지 ID: {id}");

            if (stage.RequiredServings < 1 ||
                stage.RequiredStageIds == null ||
                stage.Placements == null)
                return CatalogError($"잘못된 스테이지 설정: {id}");

            _stageMap.Add(id, stage);

            // 미완성 스테이지는 목록에 남기되 선택할 수 없습니다.
            if (!stage.IsReady)
                continue;

            if (stage.Placements.Count == 0)
                return CatalogError($"기믹 배치 없음: {id}");

            var placementIds = new HashSet<string>(
                StringComparer.Ordinal);

            foreach (TrickCafePlacement placement
                     in stage.Placements)
            {
                if (placement == null || !placement.IsValid())
                    return CatalogError($"배치 설정 오류: {id}");

                if (!placementIds.Add(placement.PlacementId))
                    return CatalogError($"중복 배치 ID: {id}");

                // 12/23에 실제로 구현된 기믹은 거울입니다.
                // 포탈이나 벽은 후속 작업에서 지원합니다.
                if (!(placement.Prefab is CTrickCafeMirror mirror)
                    || !mirror.HasValidSize)
                {
                    return CatalogError(
                        $"현재 지원하지 않는 기믹: {id}");
                }
            }
        }

        // 선행 스테이지 참조 및 순환 관계를 검사합니다.
        var visiting = new HashSet<string>();
        var visited = new HashSet<string>();

        foreach (CTrickCafeStageSO stage in _stages)
        {
            if (!ValidatePrerequisiteGraph(
                stage, visiting, visited))
            {
                return CatalogError(
                    $"선행 스테이지 오류: {stage.StageId}");
            }
        }

        return true;
    }

    private bool ValidatePrerequisiteGraph(
        CTrickCafeStageSO stage,
        HashSet<string> visiting,
        HashSet<string> visited)
    {
        string id = stage.StageId;

        if (visited.Contains(id))
            return true;

        // 이미 검사 중인 스테이지를 다시 만나면 순환 관계입니다.
        if (!visiting.Add(id))
            return false;

        foreach (string requiredId in stage.RequiredStageIds)
        {
            if (string.IsNullOrWhiteSpace(requiredId) ||
                !_stageMap.TryGetValue(
                    requiredId, out CTrickCafeStageSO required))
                return false;

            if (!ValidatePrerequisiteGraph(
                required, visiting, visited))
                return false;
        }

        visiting.Remove(id);
        visited.Add(id);

        return true;
    }

    private bool CatalogError(string message)
    {
        _stageMap.Clear();

        Debug.LogError(
            $"[TrickCafe] {message}", this);

        return false;
    }

    // ==============================================
    // 5. 해금 조건 및 선택 가능 여부
    // ==============================================

    private bool PassesTutorialGate()
    {
        if (_registeredOwner == null)
            return false;

        // 기존 코어의 튜토리얼 조건을 그대로 이용합니다.
        return !_registeredOwner.UsesStoryProgression
            || _registeredOwner.CompletedStoryDays
                >= CGameManager.OpeningTutorialLastDay;
    }

    private bool ArePrerequisitesCleared(
        CTrickCafeStageSO stage)
    {
        if (_registeredOwner == null)
            return false;

        foreach (string requiredId in stage.RequiredStageIds)
        {
            if (!_registeredOwner.IsTrickStageCleared(requiredId))
                return false;
        }

        return true;
    }

    public bool CanSelectStage(string stageId)
    {
        if (!IsUnlocked || !PassesTutorialGate())
            return false;

        if (string.IsNullOrWhiteSpace(stageId))
            return false;

        if (!_stageMap.TryGetValue(
            stageId, out CTrickCafeStageSO stage))
            return false;

        return stage.IsReady
            && ArePrerequisitesCleared(stage);
    }

    // ==============================================
    // 6. 영업 시작
    // ==============================================

    public void BeginDay(string stageId)
    {
        if (_isDayActive)
        {
            if (_currentStage != null &&
                _currentStage.StageId == stageId)
                return;

            throw new InvalidOperationException(
                "이미 다른 묘기카페 스테이지가 실행 중입니다.");
        }

        // 기존 StartBusinessPreparation에서는
        // BeginDay의 예외를 처리하여 영업 시작을 되돌립니다.
        if (!CanSelectStage(stageId))
        {
            throw new InvalidOperationException(
                $"선택할 수 없는 스테이지: {stageId}");
        }

        _currentStage = _stageMap[stageId];
        _closeProcessed = false;

        try
        {
            foreach (TrickCafePlacement placement
                     in _currentStage.Placements)
            {
                SpawnGimmick(placement);
            }

            _isDayActive = true;

            GimmickRevision++;

            Debug.Log(
                $"[TrickCafe] 영업 시작: {stageId}", this);
        }
        catch
        {
            // 일부 생성 후 오류가 발생해도 모두 제거합니다.
            EndDay();

            // 기존 코어가 영업 시작 실패를 처리하도록 전달합니다.
            throw;
        }
    }

    // ==============================================
    // 7. 기믹 생성 및 배치 검사
    // ==============================================

    private void SpawnGimmick(TrickCafePlacement placement)
    {
        CTrickCafeGimmick gimmick = Instantiate(
            placement.Prefab,
            _poolRoot,
            false);

        // 배치나 초기화 중 예외가 발생해도 제거할 수 있도록
        // 생성 직후 목록에 추가합니다.
        _activeGimmicks.Add(gimmick);

        gimmick.name = placement.PlacementId;

        gimmick.transform.localPosition = new Vector3(
            placement.LocalXZ.x,
            0f,
            placement.LocalXZ.y);

        gimmick.transform.localRotation = Quaternion.Euler(
            0f,
            placement.RotationY,
            0f);

        if (!(gimmick is CTrickCafeMirror mirror))
        {
            throw new InvalidOperationException(
                "오늘 구현하지 않은 기믹입니다.");
        }

        // 기존 풀, 레일, 기계, 발사 위치와 겹치는지 검사합니다.
        if (!_shootingManager.IsTrickMirrorPlacementValid(mirror))
        {
            throw new InvalidOperationException(
                $"잘못된 기믹 배치: {placement.PlacementId}");
        }

        // 두 기믹이 서로 겹치는지도 검사합니다.
        if (!TrickCafePathSolver.TryGetWorldBounds(
            mirror, out Rect newBounds))
        {
            throw new InvalidOperationException(
                "거울의 월드 충돌 범위를 계산할 수 없습니다.");
        }

        foreach (CTrickCafeMirror other in _activeMirrors)
        {
            if (TrickCafePathSolver.TryGetWorldBounds(
                other, out Rect oldBounds)
                && oldBounds.Overlaps(newBounds))
            {
                throw new InvalidOperationException(
                    "거울끼리의 배치가 겹칩니다.");
            }
        }

        gimmick.Initialize(placement);

        _activeMirrors.Add(mirror);
    }

    // ==============================================
    // 8. 조준 시작 시 임시 내구도 복사
    // ==============================================

    public void BeginPreview()
    {
        _previewDurability.Clear();

        if (!_isDayActive)
            return;

        foreach (CTrickCafeMirror mirror in _activeMirrors)
        {
            if (mirror == null || !mirror.IsActive)
                continue;

            _previewDurability[mirror.PlacementId] =
                mirror.RemainingDurability;
        }
    }

    // ==============================================
    // 9. 가장 가까운 벽 또는 거울 접촉 찾기
    // ==============================================

    public TrickCafeContact FindFirstContact(
        Rect centerBounds,
        Vector2 origin,
        Vector2 direction,
        float cupRadius)
    {
        TrickCafeContact nearest =
            TrickCafePathSolver.GetWallContact(
                centerBounds, origin, direction);

        // 일반 영업에서는 추가적인 기믹 검색을 하지 않습니다.
        if (!_isDayActive || !nearest.HasContact)
            return nearest;

        foreach (CTrickCafeMirror mirror in _activeMirrors)
        {
            if (mirror == null || !mirror.IsActive)
                continue;

            if (!_previewDurability.TryGetValue(
                mirror.PlacementId, out int remaining)
                || remaining <= 0)
                continue;

            if (TrickCafePathSolver.TryGetMirrorContact(
                origin,
                direction,
                nearest.Distance,
                cupRadius,
                mirror,
                out TrickCafeContact candidate))
            {
                nearest = TrickCafePathSolver.SelectNearest(
                    nearest, candidate);
            }
        }

        return nearest;
    }

    /// <summary>
    /// 조준 계산용 내구도만 감소시킵니다.
    /// 실제 거울은 변경하지 않습니다.
    /// </summary>
    public void ConsumePreviewHit(CTrickCafeMirror mirror)
    {
        if (mirror == null)
            return;

        string id = mirror.PlacementId;

        if (_previewDurability.TryGetValue(id, out int value))
        {
            _previewDurability[id] =
                Mathf.Max(0, value - 1);
        }
    }

    /// <summary>
    /// 실제 컵이 거울에 도착할 때 호출합니다.
    /// </summary>
    public void ApplyMirrorHit(CTrickCafeMirror mirror)
    {
        if (!_isDayActive ||
            mirror == null ||
            !mirror.IsActive ||
            !_activeMirrors.Contains(mirror))
            return;

        if (mirror.ApplyActualHit())
        {
            // 다음 조준에서 새로운 상태를 사용하도록 합니다.
            GimmickRevision++;
        }
    }

    // ==============================================
    // 10. 정상 영업 마감 시 클리어 처리
    // ==============================================

    public void OnBusinessClosing(int servedOrders)
    {
        if (!_isDayActive ||
            _currentStage == null ||
            _registeredOwner == null ||
            _closeProcessed)
            return;

        _closeProcessed = true;

        int goal = _currentStage.RequiredServings;

        if (servedOrders < goal)
        {
            Debug.Log(
                $"[TrickCafe] 목표 미달: {servedOrders}/{goal}",
                this);

            return;
        }

        // 저장 슬롯의 영구 기록은 기존 GameManager가 관리합니다.
        bool firstClear =
            _registeredOwner.TryRecordTrickStageClear(
                _currentStage.StageId);

        string message = firstClear
            ? "최초 클리어"
            : "재도전 성공";

        Debug.Log(
            $"[TrickCafe] {message}: {_currentStage.StageId}",
            this);
    }

    // ==============================================
    // 11. 영업 종료 및 정리
    // ==============================================

    public void EndDay()
    {
        bool hadDayState =
            _isDayActive || _activeGimmicks.Count > 0;

        _isDayActive = false;

        // 기존 경로 배열에 파괴된 거울 참조가 남지 않도록 합니다.
        if (hadDayState && _shootingManager != null)
        {
            _shootingManager.ResetTrickCafePath();
        }

        foreach (CTrickCafeGimmick gimmick in _activeGimmicks)
        {
            if (gimmick == null)
                continue;

            try
            {
                gimmick.Cleanup();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }

            gimmick.gameObject.SetActive(false);

            Destroy(gimmick.gameObject);
        }

        _activeGimmicks.Clear();
        _activeMirrors.Clear();
        _previewDurability.Clear();

        _currentStage = null;
        _closeProcessed = false;

        if (hadDayState)
        {
            GimmickRevision++;
        }

        // 저장된 클리어 기록은 여기서 삭제하지 않습니다.
        // EndDay는 하루 동안 생성된 임시 상태만 정리합니다.
    }
}