using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

public class CShootingManager : MonoBehaviour
{
    private enum DragMode
    {
        None,
        Aim,
        PlaceOnRail,
    }

    private enum ContactResult
    {
        Continue,
        BlueRail,
        BounceLimit,
    }

    internal const int MaxWallContacts = 20;
    private const float ReflectionSpeedMultiplier = 0.98f;
    private const float SinkDuration = 0.32f;
    private const float SinkClearance = 0.03f;
    private const int CupRingSegments = 40;
    private const float CupRingPadding = 0.075f;
    private const float CupRingHeight = 0.08f;
    private const float MaxLaunchSpeedMultiplier = 2f;

    [SerializeField] private Camera _viewCamera;
    [SerializeField] private MeshCollider _cupCollider;
    [SerializeField] private BoxCollider _railCollider;
    [Tooltip("모바일에서 조준을 시작할 수 있도록 컵 둘레를 넓히는 픽셀값 (화면 짧은 변 1080 기준).")]
    [Min(0f)] [SerializeField] private float _mobileAimPadding = 24f;
    [Header("물 경계")]
    [SerializeField] private BoxCollider _waterArea;

    [Min(0.01f)] [SerializeField] private float _launchSpeed = 3f;
    [Min(0.01f)] [SerializeField] private float _cupRadius = 0.12f;
    [Min(0.001f)] [SerializeField] private float _minimumDragDistance = 0.12f;
    // 이 거리까지 당기면 최대 속도로 발사
    [Min(0.001f)] [SerializeField] private float _fullPowerDragDistance = 1f;

    [Header("재료 수집")]
    [SerializeField] private CDrinkMaker _drinkMaker;
    [SerializeField] private CMachineSlot[] _machineSlots = System.Array.Empty<CMachineSlot>();
    [SerializeField] private bool _showCupContents;
    [SerializeField] private CMachinePlacementUI _machinePlacementUI;
    [Header("오프닝 설치 및 조준 안내")]
    [SerializeField] private CMachineSlot _openingCoffeeSlot;
    [SerializeField] private CMachineSlot _openingWaterUpperSlot;
    [SerializeField] private CMachineSlot _openingWaterLowerSlot;
    [SerializeField] private CMachineManageUI _machineManageUI;
    [SerializeField] private CFinishedDrinkTray _finishedDrinks;
    [Tooltip("레일로 돌아온 완성 컵을 수달이 받아 보관대 칸에 놓게 함. 비우면 컵이 칸으로 바로 날아감")]
    [SerializeField] private CCupCatchCarrier _catchCarrier;
    [SerializeField] private CWhippedCreamExperiment _whippedCreamExperiment;

    [Header("조준 미리보기")]
    [SerializeField] private bool _showPredictedDrink = true;
    [SerializeField, Range(0, MaxWallContacts)] private int _maxPreviewBounces = 10;

    private RectTransform _cupHud;
    private TextMeshProUGUI _cupContentsLabel;
    private TextMeshProUGUI _predictedDrinkLabel;
    private Image _predictionIcon;
    private string _predictedDrinkText;
    private Sprite _predictedDrinkIcon;
    private readonly List<CIngredientSO> _tutorialIngredients = new List<CIngredientSO>(MaxWallContacts);
    private bool _managingMachines;
    private readonly List<CIngredientSO> _predictedIngredients = new List<CIngredientSO>(MaxWallContacts);
    private readonly StringBuilder _predictionText = new StringBuilder();
    private readonly List<RaycastResult> _touchUiHits = new List<RaycastResult>();
    private PointerEventData _touchUiPointer;
    private EventSystem _touchEventSystem;
    private int? _activeTouchId;
    private bool _touchInputEnabled;
    private Vector2 _previewDirection;
    private Transform _cup;
    private Rect _centerBounds;
    private Plane _waterPlane;
    private Plane _railPlacementPlane;
    private Vector3 _startPosition;
    private Vector2 _dragStart;
    private float _shotCharge;
    private float _activeLaunchSpeed;
    private float _launchDelay;
    private Vector3 _sinkStart;
    private float _sinkDepth;
    private float _sinkTimeRemaining = -1f;
    private DragMode _dragMode;
    private LineRenderer _preview;
    private LineRenderer _dragFeedback;
    private LineRenderer _pullDistanceRing;
    private Material _previewMaterial;
    private readonly Vector3[] _pathPoints = new Vector3[MaxWallContacts + 1];
    private readonly CPoolReflection.Wall[] _pathWalls = new CPoolReflection.Wall[MaxWallContacts + 1];
    private readonly CTrickCafeMirror[] _pathMirrors = new CTrickCafeMirror[MaxWallContacts + 1];       // [추가] 각 경로 지점의 반사거울을 보관합니다.컵이 접촉하는 거울을 경로 지점별로 기록
    private CTrickCafeManager _previewTrickCafe;    // [추가] 현재 조준에서 사용 중인 묘기카페 매니저
    private int _previewGimmickRevision;            // [추가] 거울 내구도 또는 배치 변경을 감지하는 번호
    private int _pathPointCount;
    private ContactResult _pathResult;
    private int _nextPathPoint;
    private int _shotBounceCount;
    private double _distanceAlongSegment;

    private void Awake()
    {
        if (_viewCamera == null || _cupCollider == null || _cupCollider.sharedMesh == null || _waterArea == null)
        {
            Debug.LogError("카메라, 컵, 물 경계 연결이 안되어있음!", this);
            enabled = false;
            return;
        }

        // 물 경계에서 컵 반지름만큼 안쪽으로 줄인 범위
        if (!TryGetCupCenterBounds(out _centerBounds, out Vector3 waterCenter))
        {
            Debug.LogError("컵 반지름이 이상함 -> 물이 더 커야됨!", this);
            enabled = false;
            return;
        }



        _waterPlane = new Plane(Vector3.up, waterCenter);

        // 컵 형태 저장
        _cup = _cupCollider.transform;
        Bounds meshBounds = _cupCollider.sharedMesh.bounds;
        Vector3 parentScale = _cup.parent != null ? _cup.parent.lossyScale : Vector3.one;
        Vector3 scale = _cup.localScale;
        scale.x = 2f * _cupRadius / (meshBounds.size.x * Mathf.Abs(parentScale.x));
        scale.z = 2f * _cupRadius / (meshBounds.size.z * Mathf.Abs(parentScale.z));
        _cup.localScale = scale;

        // 컵을 수면 위치에 올리기
        Vector3 position = _cup.position;
        Vector2 startXZ = CPoolReflection.ClampPosition(_centerBounds, new Vector2(position.x, position.z));
        float bottom = _cup.TransformPoint(new Vector3(0f, meshBounds.min.y, 0f)).y;
        _startPosition = new Vector3(startXZ.x, position.y + (waterCenter.y - bottom), startXZ.y);
        SetupPreview();
        ResetCup(_startPosition);
    }

    public bool TryGetCupCenterBounds(out Rect bounds, out Vector3 waterCenter)
    {
        bounds = default;
        waterCenter = default;
        if (_waterArea == null || _cupRadius <= 0f)
        {
            return false;
        }

        waterCenter = _waterArea.transform.TransformPoint(_waterArea.center);
        Vector3 waterSize = Vector3.Scale(_waterArea.size, _waterArea.transform.lossyScale);
        float halfWidth = Mathf.Abs(waterSize.x) * 0.5f - _cupRadius;
        float halfLength = Mathf.Abs(waterSize.z) * 0.5f - _cupRadius;
        if (halfWidth <= 0f || halfLength <= 0f)
        {
            return false;
        }

        bounds = Rect.MinMaxRect(waterCenter.x - halfWidth, waterCenter.z - halfLength,
            waterCenter.x + halfWidth, waterCenter.z + halfLength);
        return true;
    }

    /// <summary>
    /// [추가] 반사거울이 풀 내부에 안전하게
    /// 배치될 수 있는지 검사합니다.
    /// </summary>
    internal bool IsTrickMirrorPlacementValid(CTrickCafeMirror mirror)
    {
        // 필수 연결 대상이 존재하는지 확인합니다.
        if (mirror == null || _cup == null || _railCollider == null)
            return false;

        // 기존 컵의 이동 가능 범위를 가져옵니다.
        if (!TryGetCupCenterBounds(out Rect centerBounds, out _))
            return false;

        // 거울의 실제 월드 좌표 범위를 계산합니다.
        if (!TrickCafePathSolver.TryGetWorldBounds(mirror, out Rect mirrorBounds))
            return false;

        // 컵과 거울 사이에 필요한 안전 여유값입니다.
        const float margin = 0.02f;

        // 컵 반경까지 고려한 충돌 여유 범위
        float clearance = _cupRadius + margin;

        Rect obstacleBounds = Rect.MinMaxRect(
            mirrorBounds.xMin - clearance,
            mirrorBounds.yMin - clearance,
            mirrorBounds.xMax + clearance,
            mirrorBounds.yMax + clearance);

        // 거울이 풀의 이동 범위를 벗어나지 않는지 확인
        if (obstacleBounds.xMin <= centerBounds.xMin ||
            obstacleBounds.xMax >= centerBounds.xMax ||
            obstacleBounds.yMin <= centerBounds.yMin ||
            obstacleBounds.yMax >= centerBounds.yMax)
            return false;

        // 기존 컵 발사 레일의 X 위치를 막지 않도록 검사
        if (_startPosition.x >= obstacleBounds.xMin && _startPosition.x <= obstacleBounds.xMax)
            return false;

        // 현재 컵 위치와 거울이 겹치는지 확인
        Vector2 cupPosition = new Vector2(_cup.position.x, _cup.position.z);

        if (obstacleBounds.Contains(cupPosition)) return false;

        // 기존 레일의 월드 범위를 XZ 평면으로 계산
        Bounds rail = _railCollider.bounds;

        Rect railXZ = Rect.MinMaxRect(
            rail.min.x,
            rail.min.z,
            rail.max.x,
            rail.max.z);

        // 거울이 레일과 겹치면 배치하지 않습니다.
        if (obstacleBounds.Overlaps(railXZ))
            return false;

        // 현재 설치되어 있는 기계들을 검사합니다.
        // 영업 시작 시 실행하므로 매 프레임 탐색하지 않습니다.
        foreach (CMachineSlot slot in _machineSlots)
        {
            if (slot == null ||
                slot.InstalledMachine == null)
                continue;

            Renderer[] renderers = slot.InstalledMachine.GetComponentsInChildren<Renderer>();

            foreach (Renderer renderer in renderers)
            {
                if (!renderer.enabled) continue;

                Bounds machine = renderer.bounds;

                Rect machineXZ = Rect.MinMaxRect(
                    machine.min.x,
                    machine.min.z,
                    machine.max.x,
                    machine.max.z);

                // 기존 기계와 거울이 겹치면 배치 실패
                if (obstacleBounds.Overlaps(machineXZ)) return false;
            }
        }

        // 위 조건을 모두 통과하면 안전하게 배치 가능
        return true;
    }

    private bool IsSinking => _sinkTimeRemaining >= 0f;
    private bool CanPrepareCup => !IsSinking && (_finishedDrinks == null
        || (_finishedDrinks.HasFreeSlot && !_finishedDrinks.IsTransferring))
        && (_catchCarrier == null || !_catchCarrier.IsBusy);

    public bool CanPlaceMachine => _nextPathPoint == 0 && _dragMode == DragMode.None
        && (_finishedDrinks == null || !_finishedDrinks.IsDragging)
        && (_machineManageUI == null || !_machineManageUI.IsHolding)
        && (_whippedCreamExperiment == null || !_whippedCreamExperiment.IsDragging);

    public IReadOnlyList<CMachineSlot> MachineSlots => _machineSlots;
    public bool HasMachinePlacement => _machinePlacementUI != null;

    public void CollectInstalledIngredientOptions(HashSet<CIngredientSO> ingredients)
    {
        ingredients.Clear();
        foreach (CMachineSlot slot in _machineSlots)
        {
            if (slot == null || !slot.HasMachine || slot.MachineData == null
                || slot.MachineData.InstallationCondition == EMachineAvailable.WhippedCream) continue;

            CIngredientSO basic = slot.BasicOutputIngredient;
            if (basic != null)
            {
                ingredients.Add(basic);
                foreach (CIngredientSO alternate in slot.MachineData.AlternateOutputs)
                    if (alternate != null) ingredients.Add(alternate);
            }
            if (slot.CanUseEnhancedOutput) ingredients.Add(slot.MachineData.EnhancedOutput);
        }

        if (_whippedCreamExperiment != null && _whippedCreamExperiment.CanUseHandWhip)
            ingredients.Add(_whippedCreamExperiment.HandWhipIngredient);
    }
    public bool CanSetUpOpeningWater => _openingWaterUpperSlot != null && _openingWaterLowerSlot != null
        && _machinePlacementUI != null;
    public bool IsOpeningWaterSlot(CMachineSlot slot) => slot != null
        && (slot == _openingWaterUpperSlot || slot == _openingWaterLowerSlot);

    public CMachineSlot GetOpeningMilkSlot()
    {
        if (!CanSetUpOpeningWater) return null;
        if (IsInstalledWater(_openingWaterUpperSlot)) return _openingWaterLowerSlot;
        if (IsInstalledWater(_openingWaterLowerSlot)) return _openingWaterUpperSlot;

        // 물을 중앙에서 옮겼다면 가운데 선을 기준으로 반대쪽의 가장 가까운 발판을 사용합니다.
        float centerZ = (_openingWaterUpperSlot.transform.position.z + _openingWaterLowerSlot.transform.position.z) * 0.5f;
        CMachineSlot water = System.Array.Find(_machineSlots, IsInstalledWater);
        if (water == null) return null;
        Vector3 waterPosition = water.transform.position;
        float offset = waterPosition.z - centerZ;
        if (Mathf.Abs(offset) < 0.1f) return null;

        Vector3 mirror = waterPosition;
        mirror.z = centerZ - offset;
        CMachineSlot best = null;
        float minDistance = float.PositiveInfinity;
        foreach (CMachineSlot slot in _machineSlots)
        {
            if (slot == null || !slot.isActiveAndEnabled || (slot.transform.position.z - centerZ) * offset >= 0f) continue;
            float distance = (slot.transform.position - mirror).sqrMagnitude;
            if (distance >= minDistance) continue;
            best = slot;
            minDistance = distance;
        }
        return best;
    }

    private static bool IsInstalledWater(CMachineSlot slot)
        => slot != null && slot.HasMachine && slot.MachineData?.InstallationCondition == EMachineAvailable.Water;

    public bool TryGetOpeningMilkPoint(out Vector2 point)
    {
        point = default;
        CMachineSlot slot = GetOpeningMilkSlot();
        if (slot == null || _viewCamera == null || !_viewCamera.isActiveAndEnabled) return false;
        Renderer pad = slot.GetComponent<Renderer>();
        return pad != null && TryProjectTutorialPoint(pad.bounds.center, out point);
    }

    public bool TryGetOpeningWaterPoints(out Vector2 upper, out Vector2 lower)
    {
        upper = lower = default;
        if (!CanSetUpOpeningWater || _viewCamera == null || !_viewCamera.isActiveAndEnabled) return false;

        Renderer upperPad = _openingWaterUpperSlot.GetComponent<Renderer>();
        Renderer lowerPad = _openingWaterLowerSlot.GetComponent<Renderer>();
        return upperPad != null && lowerPad != null
            && TryProjectTutorialPoint(upperPad.bounds.center, out upper)
            && TryProjectTutorialPoint(lowerPad.bounds.center, out lower);
    }

    public void BeginMachineInstallation()
    {
        _managingMachines = true;
        _machinePlacementUI.BeginInstallation();
        _cup.gameObject.SetActive(false);
        enabled = true;
    }

    public void EndMachineInstallation()
    {
        _machinePlacementUI.EndInstallation();
        _machineManageUI?.Close();
        _managingMachines = false;
    }

    public bool TryGetTutorialCupPoint(out Vector3 world, out Vector2 screen)
    {
        world = default;
        screen = default;
        if (!isActiveAndEnabled || _viewCamera == null || !_viewCamera.isActiveAndEnabled || _cup == null
            || !_cup.gameObject.activeInHierarchy || !CanPrepareCup || InFlight
            || (_finishedDrinks != null && _finishedDrinks.IsDragging)
            || _dragMode == DragMode.PlaceOnRail || (_machinePlacementUI != null && _machinePlacementUI.IsOpen)) return false;

        world = _cup.position;
        return TryProjectTutorialPoint(world, out screen);
    }

    public bool TryProjectTutorialPoint(Vector3 world, out Vector2 screen)
    {
        Vector3 point = _viewCamera.WorldToScreenPoint(world);
        screen = point;
        return point.z > 0f && _viewCamera.pixelRect.Contains(point);
    }

    public bool TryGetTutorialDrinkPoint(int id, out Vector2 point)
    {
        if (_finishedDrinks != null && isActiveAndEnabled)
            return _finishedDrinks.TryGetTutorialDrinkPoint(id, out point);

        point = default;
        return false;
    }

    public bool HasInstalledMachines(EMachineAvailable required)
    {
        EMachineAvailable installed = EMachineAvailable.None;
        foreach (CMachineSlot slot in _machineSlots)
        {
            if (slot != null && slot.HasMachine && slot.MachineData != null)
                installed |= slot.MachineData.InstallationCondition;
        }
        return (installed & required) == required;
    }

    public bool TryGetTutorialWhipPoint(out Vector2 point)
    {
        point = default;
        return _whippedCreamExperiment != null && _whippedCreamExperiment.TryGetSourcePoint(out point);
    }

    public bool TryGetAmericanoLaunchPosition(out Vector3 position)
        => TryGetTutorialLaunchPosition(CGameManager.OpeningAmericanoId, out position);

    public bool TryGetEspressoLaunchPosition(out Vector3 position)
        => TryGetTutorialLaunchPosition(CGameManager.OpeningEspressoId, out position);

    private Vector3? _openingLaunchPosition;
    private bool IsOpeningLaunchLocked
    {
        get
        {
            CGameManager manager = CGameManager.Instance;
            return manager != null && (manager.IsOpeningDay || manager.IsSecondDay || manager.IsThirdDay);
        }
    }

    public void ResetOpeningLaunchPosition()
    {
        _openingLaunchPosition = null;
        if (IsOpeningLaunchLocked) SetTutorialLaunchPosition(_startPosition);
    }

    // Pooltest4: all opening layouts can use the scene's default cup position.
    private int? GetOpeningTutorialAngle(int drinkId)
    {
        CGameManager manager = CGameManager.Instance;
        if (manager == null) return null;
        if (manager.IsOpeningDay && drinkId == CGameManager.OpeningEspressoId) return 3;

        bool upper = IsInstalledWater(_openingWaterUpperSlot);
        bool lower = IsInstalledWater(_openingWaterLowerSlot);
        if (upper == lower) return null;

        if (manager.IsThirdDay || manager.IsPreparingThirdDay)
        {
            if (drinkId == CGameManager.OpeningLatteId) return upper ? -45 : 47;
            if (drinkId == CGameManager.OpeningAmericanoId) return upper ? 47 : -45;
        }
        if ((manager.IsSecondDay || manager.IsPreparingSecondDay) && drinkId == CGameManager.OpeningAmericanoId)
            return upper ? 48 : -45;

        return null;
    }

    public bool CanMakeThirdDayTutorialDrinks() =>
        TryGetTutorialLaunchPosition(CGameManager.OpeningLatteId, out _)
        && TryGetAmericanoLaunchPosition(out _);

    private bool TryGetTutorialLaunchPosition(int drinkId, out Vector3 position)
    {
        position = _startPosition;
        int? preferred = GetOpeningTutorialAngle(drinkId);
        if (preferred.HasValue
            && FindTutorialRoute(position, drinkId, EMachineAvailable.None, null, out _, out _, preferred) > 0)
            return true;

        if (FindTutorialRoute(position, drinkId, EMachineAvailable.None, null, out _, out _) > 0) return true;

        // 기본 위치에서 경로가 없으면 레일의 다른 출발 위치도 확인.
        const int railSteps = 32;
        for (int i = 0; i <= railSteps; i++)
        {
            position.z = Mathf.Lerp(_centerBounds.yMin, _centerBounds.yMax, i / (float)railSteps);
            if (FindTutorialRoute(position, drinkId, EMachineAvailable.None, null, out _, out _) > 0) return true;
        }

        return false;
    }

    public void SetTutorialLaunchPosition(Vector3 position)
    {
        if (IsOpeningLaunchLocked) _openingLaunchPosition = position;
        ResetCup(position);
    }

    public bool TryGetTutorialDemonstration(Vector3 origin, int drinkId, bool allowRailMove,
        Vector3[] points, out int count)
    {
        EMachineAvailable ignoredMachine = drinkId == CGameManager.OpeningLatteId
            ? EMachineAvailable.Water : EMachineAvailable.Milk;
        int? preferred = GetOpeningTutorialAngle(drinkId);
        count = preferred.HasValue
            ? FindTutorialRoute(origin, drinkId, ignoredMachine, points, out _, out _, preferred) : 0;
        if (count > 0) return true;

        count = FindTutorialRoute(origin, drinkId, ignoredMachine, points, out _, out _);
        if (count > 0) return true;

        if (allowRailMove)
        {
            Vector3 candidate = origin;
            const int railSteps = 32;
            for (int i = 1; i < railSteps; i++)
            {
                candidate.z = Mathf.Lerp(_centerBounds.yMin, _centerBounds.yMax, i / (float)railSteps);
                count = FindTutorialRoute(candidate, drinkId, ignoredMachine, points, out _, out _);
                if (count == 0) continue;

                SetTutorialLaunchPosition(candidate);
                return true;
            }
        }

        count = FindTutorialRoute(origin, drinkId, EMachineAvailable.None, points, out _, out _);
        if (count > 0 || !allowRailMove || !TryGetTutorialLaunchPosition(drinkId, out Vector3 launch)) return count > 0;

        count = FindTutorialRoute(launch, drinkId, EMachineAvailable.None, points, out _, out _);
        if (count == 0) return false;
        SetTutorialLaunchPosition(launch);
        return true;
    }

    private readonly Vector3[] _tutorialPathScratch = new Vector3[MaxWallContacts + 1];

    // 안내는 실제 컵과 같은 반사, 재료 판정, 레일 복귀 조건을 확인.
    public bool TryGetTutorialRoute(Vector3 origin, bool americano, out Vector3 first, out Vector3 second)
    {
        int drinkId = americano ? CGameManager.OpeningAmericanoId : CGameManager.OpeningEspressoId;
        int? preferred = GetOpeningTutorialAngle(drinkId);
        if (preferred.HasValue
            && FindTutorialRoute(origin, drinkId, EMachineAvailable.None, null, out first, out second, preferred) > 0)
            return true;

        return FindTutorialRoute(origin, drinkId, EMachineAvailable.None, null, out first, out second) > 0;
    }

    private int FindTutorialRoute(Vector3 origin, int drinkId, EMachineAvailable ignoredMachine,
        Vector3[] points, out Vector3 first, out Vector3 second, int? preferredAngle = null)
    {
        first = second = default;

        bool americano = drinkId == CGameManager.OpeningAmericanoId;
        float bestScore = float.PositiveInfinity;
        int pointCount = 0;
        _tutorialPathScratch[0] = origin;
        int candidates = preferredAngle.HasValue ? 3 : 177;
        for (int i = 0; i < candidates; i++)
        {
            int angle = preferredAngle.HasValue ? preferredAngle.Value + (i == 1 ? 1 : i == 2 ? -1 : 0) : i - 88;
            var position = new Vector2(origin.x, origin.z);
            float rad = angle * Mathf.Deg2Rad;
            var direction = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            _tutorialIngredients.Clear();
            Vector3 firstHit = default;
            Vector3 secondHit = default;
            int wallContacts = 0;
            float offset = 0f;
            bool startsAtOpeningWater = false;
            bool bouncedAfterCompletion = ignoredMachine == EMachineAvailable.None;
            while (true)
            {
                double remaining = double.PositiveInfinity;
                CPoolReflection.Wall wall = CPoolReflection.AdvanceToContact(_centerBounds, ref position, direction, ref remaining);
                if (wall == CPoolReflection.Wall.None) break;

                ContactResult result = ResolveContact(wall, ref direction, ref wallContacts);
                if (result == ContactResult.BlueRail)
                {
                    if (!bouncedAfterCompletion || CDrinkSO.FindMatch(_tutorialIngredients)?.Id != drinkId) break;
                    float score = wallContacts * 1000f + offset;
                    if (points == null && americano && !startsAtOpeningWater) score += 10000f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        first = firstHit;
                        second = wallContacts > 1 ? secondHit : firstHit;
                        pointCount = wallContacts + 2;
                        _tutorialPathScratch[pointCount - 1] = new Vector3(position.x, origin.y, position.y);
                        if (points != null) System.Array.Copy(_tutorialPathScratch, points, pointCount);
                        if (preferredAngle.HasValue) return pointCount;
                    }
                    break;
                }
                if (result != ContactResult.Continue) break;

                var hit = new Vector3(position.x, origin.y, position.y);
                if (wallContacts == 1)
                {
                    firstHit = hit;
                    startsAtOpeningWater = americano && (HitsOpeningWater(_openingWaterUpperSlot, wall, hit)
                        || HitsOpeningWater(_openingWaterLowerSlot, wall, hit));
                }
                if (wallContacts == 2) secondHit = hit;
                _tutorialPathScratch[wallContacts] = hit;
                CIngredientSO ingredient = FindContactIngredient(wall, hit, out _, out float distance, out CMachineSlot slot);
                bool completed = !bouncedAfterCompletion && ingredient != null
                    && slot.MachineData.InstallationCondition == ignoredMachine
                    && CDrinkSO.FindMatch(_tutorialIngredients)?.Id == drinkId;
                if (CDrinkSO.TryCollectIngredient(_tutorialIngredients, ingredient)) offset += distance;
                else if (completed)
                {
                    bouncedAfterCompletion = true;
                    offset += distance;
                }
            }
        }

        return pointCount;
    }

    private static bool HitsOpeningWater(CMachineSlot slot, CPoolReflection.Wall wall, Vector3 point)
        => slot != null && slot.HasMachine && slot.MachineData.InstallationCondition == EMachineAvailable.Water
            && slot.TryGetContactDistance(wall, point, out _);

    public event System.Action Launched;
    public bool InFlight => _nextPathPoint > 0;
    public bool IsAiming => _dragMode == DragMode.Aim;
    public bool CanLeaveWorkStation => !IsBusy && !IsSinking
        && (_finishedDrinks == null || !_finishedDrinks.IsTransferring)
        && (_catchCarrier == null || !_catchCarrier.IsBusy);
    public bool IsBusy => !CanPlaceMachine || (_machinePlacementUI != null && _machinePlacementUI.IsOpen);
    public float Charge => _shotCharge;
    public Vector3 AimDirection => new Vector3(_previewDirection.x, 0f, _previewDirection.y);

    /// <summary>던지기 모션에서 손이 컵을 놓는 시점까지 이동을 늦춘다.</summary>
    public void DelayLaunch(float seconds)
    {
        _launchDelay = Mathf.Max(0f, seconds);
    }

    /// <summary>날아가는 컵이 레일로 돌아오는 길이면 레일 도착 지점과 남은 시간을 알려준다.</summary>
    public bool TryGetCatchPoint(out Vector3 point, out float secondsLeft)
    {
        point = default;
        secondsLeft = 0f;

        if (!InFlight || _pathResult != ContactResult.BlueRail) return false;

        float speed = _activeLaunchSpeed;
        double remainingTime = _launchDelay - _distanceAlongSegment / speed;

        for (int i = _nextPathPoint; i < _pathPointCount; i++)
        {
            remainingTime += (double)Vector3.Distance(_pathPoints[i - 1], _pathPoints[i]) / speed;
            speed *= ReflectionSpeedMultiplier;
        }

        point = _pathPoints[_pathPointCount - 1];
        secondsLeft = (float)remainingTime;

        return true;
    }

    private void Update()
    {
        if ((CCafeRecipeBookUI.BlocksGameplayInput || CCafeFriendNotebookUI.BlocksGameplayInput || CCafeAchievementBoardUI.BlocksGameplayInput))
        {
            if (_finishedDrinks != null && _finishedDrinks.IsDragging) CancelPointerInput();
            return;
        }

        bool sinking = IsSinking;
        bool flight = InFlight;
        bool trayInputOnly = sinking || flight || (_finishedDrinks != null && _finishedDrinks.IsTransferring);

        bool mobile = UnityEngine.Device.Application.isMobilePlatform;
        if (_touchInputEnabled != mobile)
        {
            CancelPointerInput();
            SetTouchInput(mobile);
        }

        bool settingsBlockInput = CAudioSettingsUI.BlocksGameplayInput;
        Keyboard keys = mobile || settingsBlockInput ? null : Keyboard.current;
        if (!sinking && !_managingMachines && keys != null && keys.rKey.wasPressedThisFrame)
        {
            ResetFromUI();
            return;
        }

        if (_managingMachines)
        {
            if (!settingsBlockInput) UpdateMachineManagement(mobile);
            return;
        }

        // 발사한 컵의 움직임을 먼저 처리하고, 선반에 안착한 잔은 계속 조작할 수 있다.
        if (sinking)
        {
            AdvanceSink(Time.deltaTime);
        }
        else
        {
            RefreshCupAvailability();
        }

        if (!sinking && flight)
        {
            float wait = Mathf.Min(_launchDelay, Time.deltaTime);
            _launchDelay -= wait;
            float moveTime = Time.deltaTime - wait;
            if (moveTime > 0f) MoveCup(moveTime);
        }

        if (settingsBlockInput)
        {
            if (_finishedDrinks != null && _finishedDrinks.IsDragging) CancelPointerInput();
            return;
        }

        if (_whippedCreamExperiment != null && _whippedCreamExperiment.IsDragging)
        {
            if (keys != null && keys.escapeKey.wasPressedThisFrame) _whippedCreamExperiment.CancelDrag();
            return;
        }

        if (_machinePlacementUI != null)
        {
            if (keys != null && keys.escapeKey.wasPressedThisFrame) _machinePlacementUI.Close();
            if (_machinePlacementUI.IsDragging) return;
        }

        if (!TryReadPointer(mobile, out Vector2 pointer, out bool pressed, out bool held, out bool released))
        {
            if (_dragMode != DragMode.None || (_finishedDrinks != null && _finishedDrinks.IsDragging)
                || (_machineManageUI != null && _machineManageUI.IsHolding))
            {
                CancelPointerInput();
            }
            return;
        }

        if (pressed && (CAudioSettingsUI.IsOverEntry(pointer)
            || (_whippedCreamExperiment != null && _whippedCreamExperiment.IsOverSource(pointer)))) return;

        if (!trayInputOnly && _machineManageUI != null && _machineManageUI.IsHolding)
        {
            if (keys != null && keys.escapeKey.wasPressedThisFrame)
            {
                _machineManageUI.CancelHold();
            }
            else if (released || held)
            {
                _machineManageUI.UpdateHold(pointer, released);
            }
            else
            {
                _machineManageUI.CancelHold();
            }

            return;
        }

        if (_finishedDrinks != null && _finishedDrinks.IsDragging)
        {
            if ((!held && !released) || (keys != null && keys.escapeKey.wasPressedThisFrame))
                CancelPointerInput();
            else
                _finishedDrinks.UpdateDrag(pointer, released);

            if (!trayInputOnly) RefreshCupAvailability();
            return;
        }

        if (pressed && held && _finishedDrinks != null && _finishedDrinks.TryBeginDrag(pointer)) return;

        // 컵이 이번 프레임에 돌아와도 제조 중에 들어온 클릭으로 새 조준을 시작하지 않는다.
        if (trayInputOnly) return;

        // 드래그 상태가 없는데, 클릭한거도 아니면 빠져나가기
        if (!pressed && _dragMode == DragMode.None)
        {
            return;
        }

        Ray ray = _viewCamera.ScreenPointToRay(pointer);
        if (_dragMode != DragMode.None && released)
        {
            if (_dragMode == DragMode.Aim)
            {
                // 손 떼는 순간의 마우스 위치로 방향이랑 세기 한번 더 계산
                UpdateAim(ray);
                LaunchCup();
            }

            CancelDrag();
            return;
        }

        if (pressed)
        {
            if (_machinePlacementUI == null || !_machinePlacementUI.IsOverMenu(pointer))
            {
                BeginDrag(ray, pointer, held, mobile);
            }
            return;
        }

        // 컵이랑 레일 처리 끝났으니, 이미 드래그중인 경우를 처리
        // 안눌러져있으면 초기화
        if (!held)
        {
            CancelDrag();
        }
        // 레일 드래그상태면 컵 출발위치 이동
        else if (_dragMode == DragMode.PlaceOnRail)
        {
            if (_railPlacementPlane.Raycast(ray, out float distance))
            {
                MoveCupAlongRail(ray.GetPoint(distance).z);
            }
        }
        else if (_dragMode == DragMode.Aim)
        {
            UpdateAim(ray);
        }
    }

    private void UpdateMachineManagement(bool mobile)
    {
        if (_machineManageUI == null || InFlight || _machinePlacementUI.IsDragging) return;

        if (!TryReadPointer(mobile, out Vector2 pointer, out bool pressed, out bool held, out bool released))
        {
            _machineManageUI.CancelHold();
            return;
        }

        if (_machineManageUI.IsHolding)
        {
            if (held || released) _machineManageUI.UpdateHold(pointer, released);
            else _machineManageUI.CancelHold();
        }
        else if (pressed && !_machinePlacementUI.IsOverMenu(pointer)
            && (mobile || !IsOverPointerUI(pointer)))
        {
            Ray ray = _viewCamera.ScreenPointToRay(pointer);
            _machineManageUI.TryBeginHold(ray, _viewCamera.farClipPlane, _machineSlots, pointer, _viewCamera, this);
        }
    }

    public void ResetFromUI()
    {
        if (!isActiveAndEnabled || _managingMachines || _cup == null || IsSinking
            || CAudioSettingsUI.BlocksGameplayInput || (CCafeRecipeBookUI.BlocksGameplayInput || CCafeFriendNotebookUI.BlocksGameplayInput || CCafeAchievementBoardUI.BlocksGameplayInput)) return;

        if (_machinePlacementUI != null) _machinePlacementUI.Close();
        CancelPointerInput();
        if (_drinkMaker != null) _drinkMaker.ClearIngredients();
        ResetCup(IsOpeningLaunchLocked ? _openingLaunchPosition ?? _startPosition : _startPosition);
        RefreshCupAvailability();
    }

    internal bool TryCancelActiveInputOrCloseMachines()
    {
        if (!isActiveAndEnabled) return false;
        if (_machineManageUI?.IsHolding == true)
        {
            _machineManageUI.CancelHold();
            return true;
        }
        if (_machinePlacementUI?.IsDragging == true)
        {
            _machinePlacementUI.CancelPlacement();
            return true;
        }
        if (_dragMode != DragMode.None || _finishedDrinks?.IsDragging == true || _whippedCreamExperiment?.IsDragging == true)
        {
            CancelPointerInput();
            return true;
        }
        if (_machinePlacementUI?.IsOpen != true) return false;

        _machinePlacementUI.Close();
        return true;
    }

    public void CancelGameplayInput()
    {
        CancelPointerInput();
        if (_machinePlacementUI != null) _machinePlacementUI.CancelPlacement();
    }

    private bool TryReadPointer(bool mobile, out Vector2 position, out bool pressed, out bool held, out bool released)
    {
        position = default;
        pressed = held = released = false;
        if (!mobile)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return false;

            position = mouse.position.ReadValue();
            pressed = mouse.leftButton.wasPressedThisFrame;
            held = mouse.leftButton.isPressed;
            released = mouse.leftButton.wasReleasedThisFrame;
            return true;
        }

        // 터치를 하나 잡아두고 같은 손가락이 움직이거나 떨어질 때만 처리
        foreach (Touch touch in Touch.activeTouches)
        {
            if (_activeTouchId.HasValue)
            {
                if (touch.touchId != _activeTouchId.Value) continue;
            }
            else
            {
                if (touch.phase != UnityEngine.InputSystem.TouchPhase.Began || !CSafeAreaMask.Contains(touch.screenPosition) || IsOverPointerUI(touch.screenPosition))
                    continue;

                _activeTouchId = touch.touchId;
                pressed = true;
            }

            if (touch.phase == UnityEngine.InputSystem.TouchPhase.Canceled || !CSafeAreaMask.Contains(touch.screenPosition))
            {
                _activeTouchId = null;
                return false;
            }

            position = touch.screenPosition;
            released = touch.phase == UnityEngine.InputSystem.TouchPhase.Ended;
            held = !released;
            if (released) _activeTouchId = null;
            return true;
        }

        _activeTouchId = null;
        return false;
    }

    private bool IsOverPointerUI(Vector2 position)
    {
        EventSystem events = EventSystem.current;
        if (events == null) return false;

        if (_touchEventSystem != events)
        {
            _touchEventSystem = events;
            _touchUiPointer = new PointerEventData(events);
        }

        _touchUiPointer.position = position;
        events.RaycastAll(_touchUiPointer, _touchUiHits);
        for (int i = 0; i < _touchUiHits.Count; i++)
        {
            if (_touchUiHits[i].module is GraphicRaycaster) return true;
        }

        return false;
    }

    private void SetTouchInput(bool enabled)
    {
        if (_touchInputEnabled == enabled) return;

        _touchInputEnabled = enabled;
        if (enabled) EnhancedTouchSupport.Enable();
        else EnhancedTouchSupport.Disable();
    }

    private void LaunchCup()
    {
        if (_dragMode != DragMode.Aim || _pathPointCount <= 1 || !CanPrepareCup)
        {
            return;
        }

        if (_drinkMaker != null) _drinkMaker.ClearIngredients();
        // 조준이 끝나도 날아가는 동안 쓸 속도는 따로 저장해둠
        _activeLaunchSpeed = _launchSpeed * GetSpeedMultiplier()
            * (CGameManager.Instance?.CupLaunchSpeedMultiplier ?? 1f);
        _nextPathPoint = 1;
        _shotBounceCount = 0;
        _launchDelay = 0f;
        CSoundManager.Instance?.PlaySE(EEffectSound.CupLaunch);
        Launched?.Invoke();
    }

    private void BeginDrag(Ray ray, Vector2 pointer, bool held, bool mobile)
    {
        CancelDrag();
        Physics.SyncTransforms();
        float rayDistance = _viewCamera.farClipPlane;
        // 컵 자체는 그대로 두고, 모바일에서는 컵 근처 터치도 조준으로 받는다.
        if (CanPrepareCup && (_cupCollider.Raycast(ray, out _, rayDistance)
            || (mobile && IsInsideMobileAimArea(pointer))))
        {
            if (held && TryProjectOnWater(ray, out _dragStart))
            {
                SetDragMode(DragMode.Aim);
            }
        }
        // 처음 드래그한게 레일
        else if (!IsOpeningLaunchLocked && CanPrepareCup && _railCollider != null
            && _railCollider.Raycast(ray, out RaycastHit railHit, rayDistance))
        {
            MoveCupAlongRail(railHit.point.z);
            if (held)
            {
                _railPlacementPlane = new Plane(Vector3.up, railHit.point);
                SetDragMode(DragMode.PlaceOnRail);
            }
        }
        else if (_machineManageUI != null
            && !InFlight
            && _machineManageUI.TryBeginHold(ray, rayDistance, _machineSlots, pointer, _viewCamera, this))
        {
            return;
        }
    }

    private bool IsInsideMobileAimArea(Vector2 pointer)
    {
        if (_mobileAimPadding <= 0f || !_cupCollider.enabled || !_cupCollider.gameObject.activeInHierarchy
            || !_viewCamera.pixelRect.Contains(pointer)) return false;

        Bounds bounds = _cupCollider.bounds;
        Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x,
                (i & 2) == 0 ? bounds.min.y : bounds.max.y, (i & 4) == 0 ? bounds.min.z : bounds.max.z);
            Vector3 projected = _viewCamera.WorldToScreenPoint(corner);
            if (projected.z <= 0f) return false;
            min = Vector2.Min(min, projected);
            max = Vector2.Max(max, projected);
        }

        Rect viewport = _viewCamera.pixelRect;
        float padding = _mobileAimPadding * Mathf.Min(viewport.width, viewport.height) / 1080f;
        Vector2 closest = new Vector2(Mathf.Clamp(pointer.x, min.x, max.x), Mathf.Clamp(pointer.y, min.y, max.y));
        return (pointer - closest).sqrMagnitude <= padding * padding;
    }

    public CMachineSlot FindPlacementSlot(Vector2 screenPosition, bool openingWaterOnly = false, CMachineSlot onlySlot = null)
    {
        if (!CanPlaceMachine || _viewCamera == null)
        {
            return null;
        }

        Ray ray = _viewCamera.ScreenPointToRay(screenPosition);
        return FindEmptyMachineSlot(ray, _viewCamera.farClipPlane, openingWaterOnly, onlySlot);
    }

    private CMachineSlot FindEmptyMachineSlot(Ray ray, float maxDistance, bool openingWaterOnly = false,
        CMachineSlot onlySlot = null)
    {
        CMachineSlot selectedSlot = null;
        float closestDistance = maxDistance;
        foreach (CMachineSlot slot in _machineSlots)
        {
            if (slot == null || slot.HasMachine || !slot.isActiveAndEnabled
                || (openingWaterOnly && !IsOpeningWaterSlot(slot)) || (onlySlot != null && slot != onlySlot))
            {
                continue;
            }

            // 발판 모델의 실제 위치를 기준으로 클릭했는지 검사합니다.
            Renderer pad = slot.GetComponent<Renderer>();
            if (pad != null && pad.bounds.IntersectRay(ray, out float distance) && distance < closestDistance)
            {
                selectedSlot = slot;
                closestDistance = distance;
            }
        }

        return selectedSlot;
    }

    private void MoveCupAlongRail(float z)
    {
        if (IsOpeningLaunchLocked) return;
        float launchZ = Mathf.Clamp(z, _centerBounds.yMin, _centerBounds.yMax);
        _cup.position = new Vector3(_startPosition.x, _startPosition.y, launchZ);
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
        {
            CancelPointerInput();
            if (_machinePlacementUI != null) _machinePlacementUI.CancelPlacement();
        }
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) OnApplicationFocus(false);
    }

    private void OnDisable()
    {
        if (_cupHud != null) _cupHud.gameObject.SetActive(false);
        SetTouchInput(false);
        CancelPointerInput();
        if (_cup != null && (_finishedDrinks != null || IsSinking))
        {
            if (_drinkMaker != null) _drinkMaker.ClearIngredients();
            ResetCup(IsOpeningLaunchLocked ? _openingLaunchPosition ?? _startPosition : _startPosition);
            _cup.gameObject.SetActive(true);
        }
    }

    private void CancelPointerInput()
    {
        _activeTouchId = null;
        CancelDrag();
        if (_finishedDrinks != null) _finishedDrinks.CancelDrag();
        if (_whippedCreamExperiment != null) _whippedCreamExperiment.CancelDrag();
        if (_machineManageUI != null) _machineManageUI.CancelHold();
    }

    private void OnDestroy()
    {
        if (_dragFeedback != null)
        {
            Destroy(_dragFeedback.gameObject);
        }
        if (_previewMaterial != null)
        {
            Destroy(_previewMaterial);
        }
    }

    private void UpdateAim(Ray ray)
    {
        bool projected = TryProjectOnWater(ray, out Vector2 dragEnd);
        // 시작 위치에서 지금 위치를 빼면 당긴 방향의 반대로 나감
        Vector2 shot = projected ? _dragStart - dragEnd : Vector2.zero;
        float dragDistance = shot.magnitude;
        float fullPowerDistance = Mathf.Max(_fullPowerDragDistance, _minimumDragDistance + 0.001f);
        // 발사 가능한 최소 거리부터 최대 세기까지를 0~1로 바꿈
        _shotCharge = Mathf.InverseLerp(_minimumDragDistance, fullPowerDistance, dragDistance);
        // 최대 세기 찍고 더 당겨도 바깥 원은 여기서 멈춤
        UpdatePullDistanceRing(Mathf.Min(dragDistance, fullPowerDistance));

        if (projected && dragDistance >= _minimumDragDistance)
        {
            BuildPreviewPath(shot.normalized);
            return;
        }

        _pathPointCount = 0;
        HidePreview();
    }

    private float GetSpeedMultiplier()
    {
        // 0이면 원래 속도, 1이면 원래 속도의 2배
        return Mathf.Lerp(1f, MaxLaunchSpeedMultiplier, _shotCharge);
    }

    private bool TryProjectOnWater(Ray ray, out Vector2 point)
    {
        point = default;
        if (!_waterPlane.Raycast(ray, out float distance))
        {
            return false;
        }

        Vector3 projected = ray.GetPoint(distance);
        point = new Vector2(projected.x, projected.z);
        return true;
    }

    private void MoveCup(float moveTime)
    {
        double remainingTime = moveTime;
        while (_nextPathPoint < _pathPointCount)
        {
            Vector3 start = _pathPoints[_nextPathPoint - 1];
            Vector3 end = _pathPoints[_nextPathPoint];
            double segmentLength = Vector3.Distance(start, end);
            double timeToEnd = (segmentLength - _distanceAlongSegment) / _activeLaunchSpeed;
            if (remainingTime < timeToEnd)
            {
                _distanceAlongSegment += remainingTime * _activeLaunchSpeed;
                _cup.position = Vector3.Lerp(start, end, (float)(_distanceAlongSegment / segmentLength));
                return;
            }

            _cup.position = end;
            bool isLastContact = _nextPathPoint == _pathPointCount - 1;
            if (isLastContact && _pathResult == ContactResult.BounceLimit)
            {
                StartSink();
                return;
            }

            remainingTime -= timeToEnd;
            CIngredientSO ingredient = FindContactIngredient(_pathWalls[_nextPathPoint], end, out bool hitMachine);
            bool addedIngredient = false;
            if (_drinkMaker != null)
            {
                int previousCount = _drinkMaker.Ingredients.Count;
                _drinkMaker.AddIngredient(ingredient);
                addedIngredient = _drinkMaker.Ingredients.Count > previousCount;
            }
            if (!isLastContact)
            {
                // 접촉 이후 남은 시간은 감속된 속도로 이동한다.
                _activeLaunchSpeed *= ReflectionSpeedMultiplier;
                var sound = CSoundManager.Instance;
                int bounceIndex = _shotBounceCount++;
                if (sound != null)
                {
                    bool playedPiano = sound.TryPlayCupWallPiano(bounceIndex);
                    if (addedIngredient) sound.PlaySE(EEffectSound.IngredientAdded);
                    else if (hitMachine || !playedPiano) sound.PlaySE(EEffectSound.CupWallBounce);
                }
            }

            _distanceAlongSegment = 0d;
            _nextPathPoint++;
        }

        if (_finishedDrinks != null)
        {
            bool returnedToRail = _pathResult == ContactResult.BlueRail && _drinkMaker != null;

            // 수달이 아직 받을 자리에 못 왔으면 컵은 레일 앞에서 기다린다.
            if (returnedToRail && _catchCarrier != null && !_catchCarrier.CanCatchAt(_cup.position)) return;

            // 레일에 돌아온 완성 음료만 보관하고, 다음 빈 잔은 발사 자리에서 준비한다.
            CDrinkSO drink = returnedToRail ? _drinkMaker.CurrentDrink : null;
            CDrinkSO pending = returnedToRail && drink == null
                ? _whippedCreamExperiment?.FindPendingDrink(_drinkMaker.Ingredients) : null;
            bool stored = returnedToRail && (_catchCarrier != null
                ? _catchCarrier.TryCatch(drink ?? pending, _cup, _shotBounceCount, pending != null)
                : _finishedDrinks.TryStore(drink ?? pending, _cup, _shotBounceCount, pending != null));
            if (!stored) CSoundManager.Instance?.PlaySE(EEffectSound.ShotFailed);

            if (_drinkMaker != null) _drinkMaker.ClearIngredients();
            ResetCup(_pathPoints[0]);
            RefreshCupAvailability();
        }
        else
        {
            ClearPath();
        }
    }

    private void StartSink()
    {
        _sinkStart = _cup.position;
        _sinkDepth = _cupCollider.bounds.size.y + SinkClearance;
        _sinkTimeRemaining = SinkDuration;
        if (_drinkMaker != null) _drinkMaker.ClearIngredients();
        CSoundManager.Instance?.PlaySE(EEffectSound.ShotFailed);
    }

    private void AdvanceSink(float deltaTime)
    {
        // 교체하기 전에 컵이 완전히 잠긴 위치를 한 프레임 보여준다.
        if (_sinkTimeRemaining == 0f)
        {
            ResetCup(_pathPoints[0]);
            RefreshCupAvailability();
            return;
        }

        _sinkTimeRemaining = Mathf.Max(0f, _sinkTimeRemaining - deltaTime);
        float progress = Mathf.SmoothStep(0f, 1f, 1f - _sinkTimeRemaining / SinkDuration);
        _cup.position = _sinkStart + Vector3.down * (progress * _sinkDepth);
    }

    private void RefreshCupAvailability()
    {
        if (_finishedDrinks == null) return;

        bool showCup = CanPrepareCup;
        if (_cup.gameObject.activeSelf != showCup) _cup.gameObject.SetActive(showCup);
    }

    private CIngredientSO FindContactIngredient(CPoolReflection.Wall wall, Vector3 point, out bool hitMachine)
        => FindContactIngredient(wall, point, out hitMachine, out _, out _);

    private CIngredientSO FindContactIngredient(CPoolReflection.Wall wall, Vector3 point, out bool hitMachine,
        out float nearestDistance, out CMachineSlot nearestSlot)
    {
        nearestSlot = null;
        hitMachine = false;
        nearestDistance = float.PositiveInfinity;
        if ((wall & CPoolReflection.Wall.MinX) != 0)
        {
            return null;
        }

        foreach (CMachineSlot slot in _machineSlots)
        {
            if (slot != null && slot.TryGetContactDistance(wall, point, out float distance)
                && distance < nearestDistance)
            {
                nearestSlot = slot;
                nearestDistance = distance;
            }
        }

        hitMachine = nearestSlot != null && nearestSlot.HasMachine;
        if (!hitMachine || nearestSlot.OutputCondition == EMachineAvailable.WhippedCream) return null;

        return nearestSlot.OutputIngredient;
    }

    private void UpdatePredictedDrink()
    {
        _predictedIngredients.Clear();
        for (int i = 1; i < _pathPointCount - 1; i++)
        {
            CIngredientSO ingredient = FindContactIngredient(_pathWalls[i], _pathPoints[i], out _);
            CDrinkSO.TryCollectIngredient(_predictedIngredients, ingredient);
        }

        CDrinkSO drink = CDrinkSO.FindMatch(_predictedIngredients);
        _predictedDrinkIcon = drink != null ? drink.Icon : null;
        if (drink != null)
        {
            string drinkName = drink.DisplayName;
            _predictedDrinkText = string.Format(CLocale.Get("ui.brew.prediction", "예상: {0}"), drinkName);
            return;
        }

        if (_predictedIngredients.Count == 0)
        {
            _predictedDrinkText = null;
            return;
        }

        _predictionText.Clear();
        _predictionText.Append(CLocale.Get("ui.brew.prediction_prefix", "예상: "));
        for (int i = 0; i < _predictedIngredients.Count; i++)
        {
            if (i > 0) _predictionText.Append(" → ");
            CIngredientSO ingredient = _predictedIngredients[i];
            _predictionText.Append(string.IsNullOrWhiteSpace(ingredient.Name) ? ingredient.name : ingredient.Name);
        }
        _predictedDrinkText = _predictionText.ToString();
    }

    private void LateUpdate()
    {
        bool showContents = _showCupContents && !InFlight && !IsSinking && _dragMode != DragMode.Aim
            && _drinkMaker != null && _drinkMaker.Ingredients.Count > 0;
        bool showPrediction = _showPredictedDrink && _dragMode == DragMode.Aim && _pathPointCount > 1
            && !string.IsNullOrEmpty(_predictedDrinkText);
        if ((!showContents && !showPrediction) || _viewCamera == null || _cup == null
            || !_cup.gameObject.activeInHierarchy || _drinkMaker == null)
        {
            if (_cupHud != null) _cupHud.gameObject.SetActive(false);
            return;
        }

        Vector3 point = _viewCamera.WorldToScreenPoint(_cup.position + Vector3.up * 0.35f);
        if (point.z <= 0f)
        {
            if (_cupHud != null) _cupHud.gameObject.SetActive(false);
            return;
        }

        if (_cupHud == null) CreateCupHud();
        _cupHud.gameObject.SetActive(true);
        _cupContentsLabel.transform.parent.gameObject.SetActive(showContents);
        _predictedDrinkLabel.transform.parent.gameObject.SetActive(showPrediction);

        Rect safe = Screen.safeArea;
        float scale = Mathf.Clamp(Mathf.Min(safe.width / 1280f, safe.height / 720f), 0.65f, 1.25f);
        float margin = 8f * scale;
        float gap = 4f * scale;
        float iconSize = 24f * scale;
        float padding = 7f * scale;
        float maxWidth = Mathf.Max(1f, Mathf.Min(300f * scale, safe.width - margin * 2f));
        Vector2 contentsSize = Vector2.zero;
        Vector2 predictionSize = Vector2.zero;
        if (showContents)
        {
            _cupContentsLabel.text = _drinkMaker.DebugText;
            _cupContentsLabel.fontSize = 16f * scale;
            contentsSize = FitCupLabel(_cupContentsLabel, maxWidth, padding, 0f);
        }
        if (showPrediction)
        {
            _predictedDrinkLabel.text = _predictedDrinkText;
            _predictedDrinkLabel.fontSize = 18f * scale;
            _predictionIcon.sprite = _predictedDrinkIcon;
            _predictionIcon.enabled = _predictedDrinkIcon != null;
            _predictionIcon.rectTransform.anchoredPosition = new Vector2(padding, 0f);
            _predictionIcon.rectTransform.sizeDelta = Vector2.one * iconSize;
            float iconInset = _predictionIcon.enabled ? iconSize + padding : 0f;
            predictionSize = FitCupLabel(_predictedDrinkLabel, maxWidth, padding, iconInset);
        }

        float labelGap = showContents && showPrediction ? gap : 0f;
        float totalHeight = contentsSize.y + labelGap + predictionSize.y;
        float minY = safe.yMin + margin;
        float y = Mathf.Clamp(point.y, minY, Mathf.Max(minY, safe.yMax - margin - totalHeight));
        if (showContents)
            PositionCupLabel(_cupContentsLabel, contentsSize.x, point.x, y + predictionSize.y + labelGap, safe, margin);
        if (showPrediction)
            PositionCupLabel(_predictedDrinkLabel, predictionSize.x, point.x, y, safe, margin);
    }

    private static void PositionCupLabel(TextMeshProUGUI label, float width, float centerX, float y, Rect safe, float margin)
    {
        float minX = safe.xMin + margin;
        float x = Mathf.Clamp(centerX - width * 0.5f, minX, Mathf.Max(minX, safe.xMax - margin - width));
        ((RectTransform)label.transform.parent).anchoredPosition = new Vector2(x, y);
    }

    private static Vector2 FitCupLabel(TextMeshProUGUI label, float maxWidth, float padding, float iconInset)
    {
        float naturalWidth = label.GetPreferredValues(label.text, 0f, 0f).x + iconInset + padding * 2f;
        float width = Mathf.Min(maxWidth, Mathf.Ceil(naturalWidth));
        float textWidth = Mathf.Max(1f, width - iconInset - padding * 2f);
        float height = Mathf.Ceil(Mathf.Max(label.GetPreferredValues(label.text, textWidth, 0f).y, iconInset) + padding * 2f);
        var size = new Vector2(width, height);
        ((RectTransform)label.transform.parent).sizeDelta = size;
        label.rectTransform.offsetMin = new Vector2(padding + iconInset, padding);
        label.rectTransform.offsetMax = new Vector2(-padding, -padding);
        return size;
    }

    private void CreateCupHud()
    {
        var hudObject = new GameObject("Cup Feedback HUD", typeof(RectTransform), typeof(Canvas));
        _cupHud = (RectTransform)hudObject.transform;
        _cupHud.SetParent(transform, false);
        var canvas = hudObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;
        Sprite panelSprite = Resources.Load<Sprite>("Images/Settings/Panel");
        _cupContentsLabel = CreateCupLabel("Cup Contents", panelSprite);
        _predictedDrinkLabel = CreateCupLabel("Predicted Drink", panelSprite);

        _predictionIcon = new GameObject("Drink Icon", typeof(Image)).GetComponent<Image>();
        RectTransform icon = _predictionIcon.rectTransform;
        icon.SetParent(_predictedDrinkLabel.transform.parent, false);
        icon.anchorMin = icon.anchorMax = new Vector2(0f, 0.5f);
        icon.pivot = new Vector2(0f, 0.5f);
        icon.anchoredPosition = Vector2.zero;
        _predictionIcon.preserveAspect = true;
        _predictionIcon.raycastTarget = false;
    }

    private TextMeshProUGUI CreateCupLabel(string name, Sprite panelSprite)
    {
        var background = new GameObject(name, typeof(Image)).GetComponent<Image>();
        RectTransform panel = background.rectTransform;
        panel.SetParent(_cupHud, false);
        panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.zero;
        background.sprite = panelSprite;
        background.type = panelSprite != null && panelSprite.border != Vector4.zero
            ? Image.Type.Sliced : Image.Type.Simple;
        background.pixelsPerUnitMultiplier = 4.5f;
        background.color = panelSprite != null ? Color.white : new Color32(32, 24, 18, 214);
        background.raycastTarget = false;

        var label = new GameObject("Label", typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.rectTransform.SetParent(panel, false);
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.font = TMP_Settings.defaultFontAsset;
        label.fontSize = 24f;
        label.color = panelSprite != null ? new Color32(77, 46, 30, 255) : Color.white;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        return label;
    }

    private static ContactResult ResolveContact(CPoolReflection.Wall contact, ref Vector2 direction, ref int wallContacts)
    {
        // X가 가장 작은 벽 -> 출발위치
        // 나중에 사양 바뀌면 수정할 것
        if ((contact & CPoolReflection.Wall.MinX) != 0) return ContactResult.BlueRail;
        wallContacts++;
        if (wallContacts >= MaxWallContacts) return ContactResult.BounceLimit;

        direction = CPoolReflection.Reflect(direction, contact);
        return ContactResult.Continue;
    }

    private void SetupPreview()
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
        {
            Debug.LogWarning("조준 경로를 그릴 대상이 없음 (셰이더 필요)", this);
            return;
        }

        _previewMaterial = new Material(shader) { renderQueue = 3100 };
        _preview = CreateLine(gameObject);
        _preview.widthMultiplier = 0.035f;
        _preview.startColor = _preview.endColor = new Color(1f, 0.89f, 0.46f);

        var feedbackObject = new GameObject("Drag Feedback");
        feedbackObject.transform.SetParent(transform, false);
        feedbackObject.layer = gameObject.layer;
        _dragFeedback = CreateLine(feedbackObject);

        var ringObject = new GameObject("Pull Distance Ring");
        ringObject.transform.SetParent(feedbackObject.transform, false);
        ringObject.layer = gameObject.layer;
        _pullDistanceRing = CreateLine(ringObject);
        _pullDistanceRing.loop = true;
    }

    private LineRenderer CreateLine(GameObject owner)
    {
        LineRenderer line = owner.AddComponent<LineRenderer>();
        line.sharedMaterial = _previewMaterial;
        line.useWorldSpace = true;
        line.numCornerVertices = 2;
        line.numCapVertices = 2;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.positionCount = 0;
        return line;
    }

    private void SetDragMode(DragMode mode)
    {
        _dragMode = mode;
        if (_pullDistanceRing != null) _pullDistanceRing.positionCount = 0;
        if (_dragFeedback == null) return;

        switch (mode)
        {
            case DragMode.Aim:
                ShowCupRing();
                break;
            case DragMode.PlaceOnRail:
                ShowRailHighlight();
                break;
            default:
                _dragFeedback.positionCount = 0;
                break;
        }
    }

    // 일단은 테스트용이니까 라인렌더러 재활용하기
    private void ShowCupRing()
    {
        Vector3 center = _cup.position;
        center.y = _cupCollider.bounds.min.y + CupRingHeight;
        float radius = _cupRadius + CupRingPadding;
        _dragFeedback.loop = true;
        _dragFeedback.widthMultiplier = 0.045f;
        _dragFeedback.startColor = _dragFeedback.endColor = new Color(1f, 0.82f, 0.24f);
        WriteRing(_dragFeedback, center, radius);
    }

    private void UpdatePullDistanceRing(float dragDistance)
    {
        if (_pullDistanceRing == null)
        {
            return;
        }

        if (dragDistance < 0.025f)
        {
            _pullDistanceRing.positionCount = 0;
            return;
        }

        Vector3 center = _cup.position;
        center.y = _cupCollider.bounds.min.y + CupRingHeight;
        // 안쪽 원에 당긴 거리만큼 더하면 바깥 원이 됨
        float radius = _cupRadius + CupRingPadding + dragDistance;
        _pullDistanceRing.widthMultiplier = _shotCharge >= 1f ? 0.05f : 0.03f;
        _pullDistanceRing.startColor = _pullDistanceRing.endColor = Color.Lerp(
            new Color(0.3f, 0.9f, 1f), new Color(1f, 0.82f, 0.24f), _shotCharge);
        WriteRing(_pullDistanceRing, center, radius);
    }

    private static void WriteRing(LineRenderer line, Vector3 center, float radius)
    {
        line.positionCount = CupRingSegments;
        for (int i = 0; i < CupRingSegments; i++)
        {
            float angle = 2f * Mathf.PI * i / CupRingSegments;
            Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            line.SetPosition(i, center + offset);
        }
    }

    private void ShowRailHighlight()
    {
        Bounds rail = _railCollider.bounds;
        float y = rail.max.y + 0.015f;
        _dragFeedback.loop = false;
        _dragFeedback.widthMultiplier = 0.075f;
        _dragFeedback.startColor = _dragFeedback.endColor = new Color(0.25f, 0.94f, 1f);
        _dragFeedback.positionCount = 2;
        _dragFeedback.SetPosition(0, new Vector3(rail.center.x, y, rail.min.z));
        _dragFeedback.SetPosition(1, new Vector3(rail.center.x, y, rail.max.z));
    }

    private void BuildPreviewPath(Vector2 direction)
    {
        Vector3 cupPosition = _cup.position;
        if (_pathPointCount > 1 && _previewDirection.Equals(direction) && _pathPoints[0].Equals(cupPosition))
        {
            DrawPreviewPath(false);
            return;
        }

        _previewDirection = direction;
        Vector2 position = new Vector2(cupPosition.x, cupPosition.z);
        int wallContacts = 0;
        _pathPointCount = 1;
        _pathResult = ContactResult.Continue;
        _pathPoints[0] = cupPosition;
        while (_pathPointCount < _pathPoints.Length)
        {
            double distance = double.PositiveInfinity;
            CPoolReflection.Wall contact = CPoolReflection.AdvanceToContact(_centerBounds, ref position, direction, ref distance);
            if (contact == CPoolReflection.Wall.None) break;

            _pathWalls[_pathPointCount] = contact;
            _pathPoints[_pathPointCount++] = new Vector3(position.x, cupPosition.y, position.y);
            _pathResult = ResolveContact(contact, ref direction, ref wallContacts);
            if (_pathResult != ContactResult.Continue) break;
        }

        if (_pathResult == ContactResult.Continue) _pathPointCount = 0;
        if (_pathPointCount > 1) UpdatePredictedDrink();
        DrawPreviewPath(true);
    }

    private void DrawPreviewPath(bool pathChanged)
    {
        if (_preview == null) return;

        // 시작점도 한 점이므로 안내선의 점 개수는 표시할 튕김 횟수보다 하나 더 많다.
        int maxBounces = Mathf.Clamp(CGameManager.Instance?.PreviewBounces ?? _maxPreviewBounces, 0, MaxWallContacts);
        int visiblePointCount = maxBounces > 0 ? Mathf.Min(_pathPointCount, maxBounces + 1) : 0;
        if (!pathChanged && _preview.positionCount == visiblePointCount) return;

        _preview.positionCount = visiblePointCount;
        for (int i = 0; i < visiblePointCount; i++)
        {
            _preview.SetPosition(i, _pathPoints[i]);
        }
    }

    private void HidePreview()
    {
        if (_preview != null)
        {
            _preview.positionCount = 0;
        }
    }

    private void CancelDrag()
    {
        SetDragMode(DragMode.None);
        // 조준할 때 쓰던 세기만 초기화. 발사 속도는 이미 따로 저장해둠
        _shotCharge = 0f;
        if (_nextPathPoint == 0) _pathPointCount = 0;
        HidePreview();
    }

    private void ClearPath()
    {
        _pathPointCount = 0;
        _nextPathPoint = 0;
        _distanceAlongSegment = 0d;
    }

    /// <summary>
    /// [추가] 묘기카페 영업 종료 또는 등록 해제 시
    /// 컵 경로와 기믹 관련 임시 상태를 초기화합니다.
    /// </summary>
    internal void ResetTrickCafePath()
    {
        // 경로에 저장된 반사거울 참조를 모두 제거합니다.
        System.Array.Clear(_pathMirrors, 0, _pathMirrors.Length);

        // 기존 조준에서 사용했던 묘기카페 정보 초기화
        _previewTrickCafe = null;

        // 기믹 변경 번호 초기화
        _previewGimmickRevision = 0;

        // 컵 발사 속도 초기화
        _activeLaunchSpeed = 0f;

        // 컵의 반사 횟수 초기화
        _shotBounceCount = 0;

        // 발사 대기 시간 초기화
        _launchDelay = 0f;

        // 현재 컵에 담긴 재료를 제거합니다.
        if (_drinkMaker != null)
            _drinkMaker.ClearIngredients();

        // 컵이 존재하지 않을 때 안전하게 경로만 정리
        if (_cup == null)
        {
            ClearPath();
            return;
        }

        // 기존 컵 초기화 함수 사용
        ResetCup(_startPosition);

        // ShootingManager가 활성 상태일 때
        // 다음 컵을 사용할 수 있는 상태로 갱신
        if (isActiveAndEnabled)
            RefreshCupAvailability();
    }

    private void ResetCup(Vector3 position)
    {
        _sinkTimeRemaining = -1f;
        ClearPath();
        CancelDrag();
        _cup.position = position;
    }
}
