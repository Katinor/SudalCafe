using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine.SceneManagement;
#endif

[ExecuteAlways]
[RequireComponent(typeof(Camera))]
public class CScreenFinish : MonoBehaviour
{
    private struct SInkDraw
    {
        public Renderer Renderer;
        public Mesh Mesh;
        public Bounds[] Cells;
        public int Submesh;
        public float InkClass;
        public Material Material;
        public int Cull;
        public int Pass;
    }

    [System.Serializable]
    private struct SInkGroup
    {
        public Renderer Renderer;
        public Mesh Mesh;
        public Bounds[] Cells;
        public int First;
        public int Count;
    }

    [SerializeField, HideInInspector] private SInkGroup[] _inkGroups = new SInkGroup[0];

    private const string _FLOOR_LIGHT = "_FLOOR_LIGHT";
    private const string _LEAVES = "_SURFACE_LEAVES";
    private const string _HEIGHT_CUT = "ROOM_HEIGHT_CUT";
    private const string _SEPARATE_SHADE = "SEPARATE_CONTACT_SHADE";
    private const string _LIGHT_FINISH = "LIGHTWEIGHT_FINISH";
    private const string _BLOOM_PREF = "SudalCafe.Graphics.Bloom";
    private const float _TOP_VIEW_THRESHOLD = .94f;
    private const float _INK_REFERENCE_HEIGHT = 1050f;
    private const int _CONTACT_SHADE_PASS = 0;
    private const int _BLUR_PASS = 1;
    private const int _SHAFT_PASS = 2;
    private const int _GLOW_PICK_PASS = 3;
    private const int _GLOW_DOWN_PASS = 4;
    private const int _GLOW_UP_PASS = 5;
    private const int _FINAL_PASS = 6;
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
    private const float _HALL_MENU_INTERVAL = 1f / 30f;
    private const int _MAX_SHADE_HEIGHT = 360;
    private const int _EVENING_SHADE_HEIGHT = 270;
    private const int _WORK_SHADE_HEIGHT = 225;
#else
    private const int _MAX_SHADE_HEIGHT = 540;
    private const int _REDUCED_SHADE_HEIGHT = 360;
#endif
    private const int _LOW_FOG_HEIGHT = 135;
    private const int _GLOW_LEVELS = 6;
    private const int _UI_LAYER = 5;
    private const float _OTTER_INK_CLASS = 2f;
    private const float _RENDERER_REFRESH_INTERVAL = 0.5f;

    private static readonly int _FLOOR_SHADOW_ID = Shader.PropertyToID("_FloorShadow");
    private static readonly int _FLOOR_CAPTURE_ID = Shader.PropertyToID("_FloorCapture");
    private static readonly int _FLOOR_MOVERS_ID = Shader.PropertyToID("_FloorMovers");
    private static readonly int _INK_NORMALS_ID = Shader.PropertyToID("_InkNormals");
    private static readonly int _OTTER_DEPTH_ID = Shader.PropertyToID("_OtterViewDepth");
    private static readonly int _OTTER_MASK_ID = Shader.PropertyToID("_OtterInkMask");
    private static readonly int _OTTER_CLASS_ID = Shader.PropertyToID("_OtterInkClass");
    private static readonly int _CAMERA_DEPTH_ID = Shader.PropertyToID("_CameraDepthTexture");
    private static readonly int _INK_DEPTH_ID = Shader.PropertyToID("_InkDepth");
    private static readonly int _INK_PROJ_INV_ID = Shader.PropertyToID("_InkProjInv");
    private static readonly int _INK_CAM_TO_WORLD_ID = Shader.PropertyToID("_InkCamToWorld");
    private static readonly int _INK_CAM_POS_ID = Shader.PropertyToID("_InkCamPos");
    private static readonly int _INK_RES_ID = Shader.PropertyToID("_InkRes");
    private static readonly int _INK_ORTHO_ID = Shader.PropertyToID("_InkOrtho");
    private static readonly int _INK_CLASS_DRAW_ID = Shader.PropertyToID("_InkClassDraw");
    private static readonly int _PROJ_SCALE_ID = Shader.PropertyToID("_ProjScale");
    private static readonly int _AO_OTTER_ID = Shader.PropertyToID("_AOOtter");
    private static readonly int _BLUR_DIRECTION_ID = Shader.PropertyToID("_BlurDirection");
    private static readonly int _ROOM_MIN_ID = Shader.PropertyToID("_RoomMin");
    private static readonly int _ROOM_MAX_ID = Shader.PropertyToID("_RoomMax");
    private static readonly int _HAZE_ID = Shader.PropertyToID("_Haze");
    private static readonly int _SHAFT_DENSITY_ID = Shader.PropertyToID("_ShaftDensity");
    private static readonly int _SHAFT_FORWARD_ID = Shader.PropertyToID("_ShaftForward");
    private static readonly int _SHAFT_BIAS_ID = Shader.PropertyToID("_ShaftBias");
    private static readonly int _THRESHOLD_ID = Shader.PropertyToID("_Threshold");
    private static readonly int _SHADE_TEX_ID = Shader.PropertyToID("_ShadeTex");
    private static readonly int _FOG_TEX_ID = Shader.PropertyToID("_FogTex");
    private static readonly int _GLOW_TEX_ID = Shader.PropertyToID("_GlowTex");
    private static readonly int _LINE_WIDTH_ID = Shader.PropertyToID("_LineWidth");
    private static readonly int _LINES_ID = Shader.PropertyToID("_Lines");
    private static readonly int _AO_STRENGTH_ID = Shader.PropertyToID("_AOStrength");
    private static readonly int _EXPOSURE_ID = Shader.PropertyToID("_Exposure");
    private static readonly int _GLOW_ID = Shader.PropertyToID("_Glow");
    private static readonly int _SATURATION_ID = Shader.PropertyToID("_Saturation");
    private static readonly int _KNEE_ID = Shader.PropertyToID("_Knee");
    private static readonly int _VIGNETTE_ID = Shader.PropertyToID("_Vignette");
    private static readonly int _OTTER_CLEAN_ID = Shader.PropertyToID("_OtterClean");
    private static readonly int _OTTER_TINT_ID = Shader.PropertyToID("_OtterTint");
    private static readonly int _LINE_TONE_ID = Shader.PropertyToID("_LineTone");
    private static readonly int _SHADOW_TINT_ID = Shader.PropertyToID("_ShadowTint");
    private static readonly int _LIFT_TINT_ID = Shader.PropertyToID("_LiftTint");
    private static readonly int _GAIN_TINT_ID = Shader.PropertyToID("_GainTint");
    private static readonly int _AO_TINT_ID = Shader.PropertyToID("_AOTint");
    private static readonly int _BACKDROP_ID = Shader.PropertyToID("_Backdrop");
    private static readonly int _MESH_INK_OFF_ID = Shader.PropertyToID("_HeyseongDepthInkActive");
    private static readonly int _ROOM_CUT_ID = Shader.PropertyToID("_RoomCut");
    private static readonly int _ROOM_UNIT_ID = Shader.PropertyToID("_RoomUnit");
    private static readonly int _MATERIAL_CULL_ID = Shader.PropertyToID("_Cull");
    private static readonly int _MATERIAL_INK_CLASS_ID = Shader.PropertyToID("_InkClass");

    [SerializeField] private Shader _finishShader;
    [SerializeField] private Shader _normalsShader;
    [Tooltip("실내 범위와 조명 좌표 배율을 참조할 조명 컴포넌트")]
    [SerializeField] private CRoomLighting _room;
    [Tooltip("외곽선과 접촉 그림자를 별도로 처리할 수달의 루트")]
    [SerializeField] private Transform _otterRoot;
    [Tooltip("화면 외곽선 처리에서 제외할 셰이더")]
    [SerializeField] private Shader[] _skipShaders = new Shader[0];

    [Header("탑뷰")]
    [Tooltip("탑뷰에서 지정 높이 위의 천장과 들보 숨기기")]
    [SerializeField] private bool _cutAboveHeight;
    [Tooltip("탑뷰에서 표시할 최대 높이(월드 Y)")]
    [SerializeField] private float _cutHeight = 2.135f;

    [Tooltip("제조 탑뷰에서만 숨길 천장 전등 렌더러")]
    [SerializeField] private Renderer[] _topViewHidden = new Renderer[0];

    [Header("외곽선")]
    [Tooltip("외곽선 설정이 같은 정적 서브메시 병합")]
    [SerializeField] private bool _combineStaticOutlines;
    [Tooltip("선 굵기(픽셀)")]
    [SerializeField, Min(0f)] private float _lineWidth = 1.1019f;
    [SerializeField, Range(0f, 2f)] private float _lineStrength = 1f;
    [SerializeField, ColorUsage(false, true)] private Color _lineTone = new Color(0.0104f, 0.0042f, 0.005f);

    [Header("접촉 그림자")]
    [SerializeField, Range(0f, 1f)] private float _contactShade = 1f;
    [Tooltip("수달에 적용할 접촉 그림자 강도")]
    [SerializeField, Range(0f, 1f)] private float _contactShadeOnOtter = 1f;
    [SerializeField, ColorUsage(false, true)] private Color _contactShadeTint = new Color(0.0526f, 0.0275f, 0.0435f);

    [Header("빛줄기와 안개")]
    [Tooltip("조명 좌표계의 단위 거리당 더할 안개 색상")]
    [SerializeField, ColorUsage(false, true)] private Color _haze = new Color(0.0033f, 0.0024f, 0.0018f);
    [Tooltip("빛줄기 강도")]
    [SerializeField, Min(0f)] private float _shaftDensity = 0.005f;
    [Tooltip("광원 방향을 바라볼 때 빛줄기가 밝아지는 정도")]
    [SerializeField, Range(0f, 0.95f)] private float _shaftForward = 0.3f;
    [Tooltip("빛줄기의 그림자 판정에 적용할 깊이 보정값")]
    [SerializeField, Min(0f)] private float _shaftBias = 0.0006f;

    [Header("블룸")]
    [Tooltip("블룸이 시작되는 밝기")]
    [SerializeField, Min(0f)] private float _glowThreshold = 1.15f;
    [SerializeField, Min(0f)] private float _glow = 0.22f;

    [Header("색 보정")]
    [SerializeField, Min(0f)] private float _exposure = 1.13f;
    [SerializeField, Min(0f)] private float _saturation = 1.12f;
    [Tooltip("밝은 영역의 밝기 압축을 시작할 기준값")]
    [SerializeField, Range(0.1f, 0.99f)] private float _knee = 0.72f;
    [SerializeField, Range(0f, 1f)] private float _vignette = 0.1f;
    [Tooltip("어두운 부분에 곱하는 색")]
    [SerializeField, ColorUsage(false, true)] private Color _shadowTint = new Color(0.3472f, 0.2789f, 0.5154f);
    [Tooltip("어두울수록 더해지는 색")]
    [SerializeField, ColorUsage(false, true)] private Color _liftTint = new Color(0.0002f, 0.0001f, 0.0004f);
    [Tooltip("전체에 곱하는 색")]
    [SerializeField, ColorUsage(false, true)] private Color _gainTint = new Color(1f, 0.9028f, 0.7637f);
    [Tooltip("수달의 색 보정 제외 비율")]
    [SerializeField, Range(0f, 1f)] private float _otterClean;
    [SerializeField, ColorUsage(false, true)] private Color _otterTint = Color.white;
    [Tooltip("배경 색상")]
    [SerializeField, ColorUsage(false, true)] private Color _backdrop = new Color(0.3003f, 0.24f, 0.1668f);

    private static bool _bloomEnabled = true;
    private readonly List<Renderer> _ceilings = new List<Renderer>();
    private readonly List<Renderer> _contours = new List<Renderer>();
    private readonly List<Renderer> _hiddenRenderers = new List<Renderer>();
    private readonly List<SInkDraw> _inkDraws = new List<SInkDraw>();
    private readonly List<SInkDraw> _foliageDraws = new List<SInkDraw>();
    private readonly Plane[] _frustum = new Plane[6];
    private readonly Plane[] _localFrustum = new Plane[6];
    private readonly Material[] _normalMaterials = new Material[3];
    private readonly RenderTexture[] _glowDown = new RenderTexture[_GLOW_LEVELS];
    private readonly List<Material> _sharedMaterials = new List<Material>();
    private Camera _camera;
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
    private static CScreenFinish _menuView;
    private double _nextMenuFrame;
    private RenderTexture _menuBackground;
    private EGraphicsQuality _menuQuality;
    private Matrix4x4 _menuProjection;
    private Matrix4x4 _menuTransform;
    private int _cullingMask;
    private bool _skipScene;
#endif
    private RenderTextureFormat _lightFormat;
    private bool _separateShade;
    private bool _lightweight;
    private Material _finish;
    private Renderer _floor;
    private Material _floorMaterial;
    private Material _workFloor;
    private CommandBuffer _floorCommands;
    private RenderTexture _floorShadow;
    private Matrix4x4 _floorView;
    private Matrix4x4 _floorProjection;
    private Matrix4x4 _floorMatrix;
    private Vector4 _capturedMoverBounds;
    private int _floorVersion;
    private bool _floorLightweightShadows;
    private bool _floorDirty;
    private bool _capturingFloor;
    private CommandBuffer _inkCommands;
    private RenderTexture _inkColor;
    private RenderTexture _inkDepth;
    private bool _shareCameraDepth;
    private bool _shareOtterDepth;
    private float _nextRendererRefresh;
    private Renderer[] _renderers;

    public static bool BloomEnabled => _bloomEnabled && !CMobileDisplay.IsLowQuality;

    internal CWindowCulling Windows { private get; set; }
    internal CRoomLighting Room => _cutAboveHeight ? null : _room;

    private void OnEnable()
    {
        _camera = GetComponent<Camera>();
        if (Application.IsPlaying(gameObject) && CMobileDisplay.SupportsLightweight3D)
            _camera.allowDynamicResolution = true;
        _lightFormat = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float)
            ? RenderTextureFormat.RGB111110Float
            : RenderTextureFormat.ARGBHalf;

        if (CreateMaterials()) _inkCommands = new CommandBuffer { name = "Ink Normals" };

        _nextRendererRefresh = 0f;
    }

    private void OnDisable()
    {
        Windows = null;
        RestoreDepth();
        ReleaseFloor();
        _floor = null;
        ReleaseInk();

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        RestoreCulling();
        ReleaseBackground();
#endif
        RestoreRenderers();
        _ceilings.Clear();
        _contours.Clear();

        if (_cutAboveHeight) Shader.DisableKeyword(_HEIGHT_CUT);

        Shader.SetGlobalVector(_ROOM_CUT_ID, Vector4.zero);
        Shader.SetGlobalFloat(_MESH_INK_OFF_ID, 0f);

        if (_inkCommands != null)
        {
            _inkCommands.Release();
            _inkCommands = null;
        }

        if (_finish != null) ReleaseObject(_finish);

        _finish = null;

        for (int i = 0; i < _normalMaterials.Length; i++)
        {
            if (_normalMaterials[i] != null) ReleaseObject(_normalMaterials[i]);

            _normalMaterials[i] = null;
        }

        _inkDraws.Clear();
        _renderers = null;
    }

    private bool IsTopView => _camera.orthographic && Mathf.Abs(_camera.worldToCameraMatrix.m21) > _TOP_VIEW_THRESHOLD;

    private bool IsWorkView => _cutAboveHeight && _camera.orthographic && _room != null && _room.IsWorking;

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
    private bool CanCacheMenu => (CCafeRecipeBookUI.BlocksGameplayInput
        || CCafeFriendNotebookUI.BlocksGameplayInput || CCafeAchievementBoardUI.BlocksGameplayInput)
        && !CFeverIntro.IsPlaying && _room != null && Camera.allCamerasCount == 1
        && (IsWorkView ? Time.timeScale == 0f && _room.Evening == 0f : !_cutAboveHeight && !_camera.orthographic);

    internal static bool HasMenuBackground(GameObject target)
    {
        return _menuView != null && _menuView.gameObject.scene == target.scene && _menuView.CanReuseBackground();
    }

    private bool HasMatchingBackground => _menuBackground != null && _menuBackground.IsCreated()
        && _menuBackground.width == _camera.pixelWidth && _menuBackground.height == _camera.pixelHeight;

    private bool CanReuseBackground()
    {
        return HasMatchingBackground && _menuQuality == CMobileDisplay.Quality
            && _camera.isActiveAndEnabled && CanCacheMenu
            && (IsWorkView || Time.unscaledTimeAsDouble + Time.unscaledDeltaTime * .5 < _nextMenuFrame)
            && _menuProjection == _camera.projectionMatrix && _menuTransform == _camera.worldToCameraMatrix;
    }

    private void ReleaseBackground()
    {
        if (_menuBackground == null) return;

        if (_menuView == this) _menuView = null;

        _menuBackground.Release();
        ReleaseObject(_menuBackground);
        _menuBackground = null;
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) ReleaseBackground();
    }

    private void RestoreCulling()
    {
        if (!_skipScene) return;

        _camera.cullingMask = _cullingMask;
        _skipScene = false;
    }
#endif

    private void OnPreCull()
    {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        if (CanReuseBackground())
        {
            _cullingMask = _camera.cullingMask;
            _camera.cullingMask = 0;
            _skipScene = true;

            return;
        }

        if (_menuBackground != null && (!CanCacheMenu || !HasMatchingBackground)) ReleaseBackground();
#endif

        Vector4 cut = _cutAboveHeight ? new Vector4(1f, _cutHeight, 0f, 0f) : Vector4.zero;
        Shader.SetGlobalVector(_ROOM_CUT_ID, cut);
        Shader.SetGlobalFloat(_MESH_INK_OFF_ID, _inkCommands != null ? 1f : 0f);

        if (!_cutAboveHeight)
        {
            if (!_camera.orthographic && _camera.depthTextureMode == DepthTextureMode.Depth && CanShareDepth())
            {
                _shareCameraDepth = true;
                _camera.depthTextureMode = DepthTextureMode.None;
            }

            return;
        }

        Shader.EnableKeyword(_HEIGHT_CUT);

        if (_inkCommands == null) UpdateRenderers();

        if (IsWorkView && _floor != null) ApplyWorkFloor();

        foreach (Renderer ceiling in _ceilings)
        {
            if (ceiling != null && ceiling.bounds.min.y > _cutHeight) HideRenderer(ceiling);
        }

        if (!IsTopView) return;

        foreach (Renderer target in _topViewHidden) HideRenderer(target);

        foreach (Renderer contour in _contours) HideRenderer(contour);
    }

    private void HideRenderer(Renderer target)
    {
        if (target == null || target.forceRenderingOff || !target.enabled) return;

        target.forceRenderingOff = true;
        _hiddenRenderers.Add(target);
    }

    private bool CanShareScaledDepth(int width, int height)
    {
        return CMobileDisplay.Lightweight3DEnabled && _camera.allowDynamicResolution
            && _camera.targetTexture == null && _camera.rect == new Rect(0f, 0f, 1f, 1f)
            && width > 0 && height > 0 && width <= _camera.pixelWidth && height <= _camera.pixelHeight;
    }

    private bool CanShareDepth()
    {
        int width = _camera.scaledPixelWidth;
        int height = _camera.scaledPixelHeight;
        if (width <= 0 || height <= 0) return false;

        bool matches = width == _camera.pixelWidth && height == _camera.pixelHeight;

        return _room != null && _otterRoot != null && _camera.cameraType == CameraType.Game
            && _camera.actualRenderingPath == RenderingPath.Forward
            && (matches || CanShareScaledDepth(width, height))
            && _inkCommands != null;
    }

    internal bool TryShareOtterDepth(Transform caster)
    {
        if (!isActiveAndEnabled || !_cutAboveHeight || !_camera.orthographic
            || _camera.depthTextureMode != DepthTextureMode.None
            || Mathf.Abs(_camera.worldToCameraMatrix.m21) <= _TOP_VIEW_THRESHOLD
            || !CanShareDepth() || !caster.IsChildOf(_otterRoot)) return false;

        _shareOtterDepth = true;

        return true;
    }

    private void ApplyWorkFloor()
    {
        Material material = _floor.sharedMaterial;

        if (_workFloor != null && material != _floorMaterial) ReleaseFloor();

        if (_workFloor == null)
        {
            if (material == null || !material.IsKeywordEnabled(_FLOOR_LIGHT)) return;

            _floorMaterial = material;
            _workFloor = new Material(material)
            {
                renderQueue = (int)RenderQueue.AlphaTest,
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        _floor.sharedMaterial = _workFloor;
    }

    private void PrepareFloor()
    {
        if (!IsWorkView || !_room.isActiveAndEnabled || _workFloor == null
            || _floor == null || _floor.sharedMaterial != _workFloor
            || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RFloat)) return;

        int width = _camera.scaledPixelWidth;
        int height = _camera.scaledPixelHeight;

        if (width <= 0 || height <= 0 || _camera.rect != new Rect(0f, 0f, 1f, 1f)) return;

        if (_floorShadow != null && (_floorShadow.width != width || _floorShadow.height != height))
        {
            ReleaseFloorShadow();
        }

        if (_floorShadow == null)
        {
            _floorShadow = new RenderTexture(width, height, 0, RenderTextureFormat.RFloat,
                RenderTextureReadWrite.Linear)
            {
                name = "Work Floor Shadow",
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        Matrix4x4 view = _camera.worldToCameraMatrix;
        Matrix4x4 projection = _camera.projectionMatrix;
        Matrix4x4 floor = _floor.localToWorldMatrix;
        Vector4 moving = _room.MovingShadowBounds;

        if (_floorVersion != _room.ShadowVersion
            || !_floorView.Equals(view) || !_floorProjection.Equals(projection)
            || !_floorMatrix.Equals(floor) || _floorLightweightShadows != CRoomLighting.LightweightShadowsEnabled)
        {
            _floorView = view;
            _floorProjection = projection;
            _floorMatrix = floor;
            _floorVersion = _room.ShadowVersion;
            _floorLightweightShadows = CRoomLighting.LightweightShadowsEnabled;
            _floorDirty = true;

            return;
        }

        bool created = _floorShadow.IsCreated();

        if (_floorDirty || !created)
        {
            if (!created && !_floorShadow.Create()) return;

            _floorDirty = false;
            _capturedMoverBounds = moving;
            CaptureFloorShadow();

            return;
        }

        moving.x = Mathf.Min(moving.x, _capturedMoverBounds.x);
        moving.y = Mathf.Min(moving.y, _capturedMoverBounds.y);
        moving.z = Mathf.Max(moving.z, _capturedMoverBounds.z);
        moving.w = Mathf.Max(moving.w, _capturedMoverBounds.w);
        Shader.SetGlobalFloat(_FLOOR_CAPTURE_ID, -1f);
        Shader.SetGlobalTexture(_FLOOR_SHADOW_ID, _floorShadow);
        Shader.SetGlobalVector(_FLOOR_MOVERS_ID, moving);
    }

    private void CaptureFloorShadow()
    {
        _floorCommands ??= new CommandBuffer { name = "Work Floor Shadow" };
        _floorCommands.Clear();
        _floorCommands.SetRenderTarget(_floorShadow);
        _floorCommands.ClearRenderTarget(false, true, Color.white);
        _floorCommands.SetGlobalFloat(_FLOOR_CAPTURE_ID, 1f);
        _floorCommands.DrawRenderer(_floor, _workFloor, 0, 0);
        _floorCommands.SetGlobalFloat(_FLOOR_CAPTURE_ID, 0f);
        _floorCommands.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
        _camera.AddCommandBuffer(CameraEvent.BeforeForwardOpaque, _floorCommands);
        _capturingFloor = true;
    }

    private void RestoreFloor()
    {
        if (_workFloor == null) return;

        if (_capturingFloor)
        {
            _camera.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque, _floorCommands);
            _capturingFloor = false;
        }

        if (_floor != null && _floor.sharedMaterial == _workFloor) _floor.sharedMaterial = _floorMaterial;

        Shader.SetGlobalFloat(_FLOOR_CAPTURE_ID, 0f);
        Shader.SetGlobalTexture(_FLOOR_SHADOW_ID, null);
    }

    private void ReleaseFloorShadow()
    {
        if (_floorShadow == null) return;

        _floorShadow.Release();
        ReleaseObject(_floorShadow);
        _floorShadow = null;
    }

    private void ReleaseFloor()
    {
        RestoreFloor();
        _floorCommands?.Release();
        _floorCommands = null;

        ReleaseFloorShadow();

        if (_workFloor != null) ReleaseObject(_workFloor);

        _workFloor = null;
        _floorMaterial = null;
    }

    private void OnPreRender()
    {
        PrepareFloor();

        if (!_shareCameraDepth && !_shareOtterDepth) return;

        PrepareInk(_camera.scaledPixelWidth, _camera.scaledPixelHeight, Windows);

        if (_shareCameraDepth) _inkCommands.SetGlobalTexture(_CAMERA_DEPTH_ID, _inkDepth);

        if (_shareOtterDepth)
        {
            _inkCommands.SetGlobalTexture(_OTTER_DEPTH_ID, _inkDepth);
            _inkCommands.SetGlobalTexture(_OTTER_MASK_ID, _inkColor);
            _inkCommands.SetGlobalFloat(_OTTER_CLASS_ID, _OTTER_INK_CLASS);
        }

        _inkCommands.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
        _camera.AddCommandBuffer(CameraEvent.BeforeForwardOpaque, _inkCommands);
    }

    private void RestoreDepth()
    {
        if (!_shareCameraDepth && !_shareOtterDepth) return;

        _camera.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque, _inkCommands);

        if (_shareCameraDepth)
        {
            _camera.depthTextureMode |= DepthTextureMode.Depth;
            Shader.SetGlobalTexture(_CAMERA_DEPTH_ID, null);
            _shareCameraDepth = false;
        }

        if (_shareOtterDepth)
        {
            Shader.SetGlobalFloat(_OTTER_CLASS_ID, 0f);
            Shader.SetGlobalTexture(_OTTER_MASK_ID, null);
            Shader.SetGlobalTexture(_OTTER_DEPTH_ID, null);
            _shareOtterDepth = false;
        }
    }

    private void OnPostRender()
    {
        RestoreFloor();
        RestoreDepth();

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        RestoreCulling();
#endif
        RestoreRenderers();
    }

    private void RestoreRenderers()
    {
        foreach (Renderer target in _hiddenRenderers)
        {
            if (target != null) target.forceRenderingOff = false;
        }

        _hiddenRenderers.Clear();
    }

    private void UpdateRenderers()
    {
        Renderer[] targets = _room != null ? _room.Renderers : null;
        bool refresh = (targets == null || !Application.isPlaying) && Time.realtimeSinceStartup >= _nextRendererRefresh;

        if (targets != _renderers || refresh) RefreshRenderers(targets);
    }

    private void RefreshRenderers(Renderer[] targets)
    {
        _inkDraws.Clear();
        _foliageDraws.Clear();
        _ceilings.Clear();
        _contours.Clear();
        _renderers = targets;
        targets ??= FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        AddInkDraws<MeshRenderer>(targets, _cutAboveHeight);
        MergeStaticDraws();
        AddInkDraws<SkinnedMeshRenderer>(targets);
        _inkDraws.AddRange(_foliageDraws);
        _foliageDraws.Clear();
        _nextRendererRefresh = Time.realtimeSinceStartup + _RENDERER_REFRESH_INTERVAL;
    }

    private int CountMatchingDraws(int start)
    {
        SInkDraw first = _inkDraws[start];
        int count = 1;

        while (start + count < _inkDraws.Count)
        {
            SInkDraw next = _inkDraws[start + count];

            if (next.Renderer != first.Renderer || next.Material != first.Material
                || next.Cull != first.Cull || next.InkClass != first.InkClass
                || next.Submesh != first.Submesh + count) break;

            count++;
        }

        return count;
    }

    private void MergeStaticDraws()
    {
        foreach (SInkGroup group in _inkGroups)
        {
            if (group.Renderer == null || group.Mesh == null) continue;

            if (group.Mesh.subMeshCount > 1 && group.Cells?.Length != group.Mesh.subMeshCount) continue;

            for (int i = 0; i < _inkDraws.Count; i++)
            {
                SInkDraw draw = _inkDraws[i];

                if (draw.Renderer != group.Renderer || draw.Submesh != group.First) continue;

                if (draw.Pass >= 0 || CountMatchingDraws(i) < group.Count)
                {
                    break;
                }

                draw.Mesh = group.Mesh;
                draw.Cells = group.Cells;
                draw.Submesh = 0;
                _inkDraws[i] = draw;
                _inkDraws.RemoveRange(i + 1, group.Count - 1);
                break;
            }
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void LoadBloomPreference()
        => _bloomEnabled = PlayerPrefs.GetInt(_BLOOM_PREF, 1) != 0;

    public static void SetBloomEnabled(bool enabled)
    {
        _bloomEnabled = enabled;
        PlayerPrefs.SetInt(_BLOOM_PREF, enabled ? 1 : 0);
        PlayerPrefs.Save();
    }

    private void OnRenderImage(RenderTexture source, RenderTexture destination)
    {
        CWindowCulling windows = Windows;
        Windows = null;

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        if (CanReuseBackground())
        {
            ReleaseInk();
            Graphics.Blit(_menuBackground, destination);

            return;
        }
#endif

        if (_inkCommands == null)
        {
            ReleaseInk();

            if (_cutAboveHeight) Shader.DisableKeyword(_HEIGHT_CUT);

            Graphics.Blit(source, destination);
            Shader.SetGlobalVector(_ROOM_CUT_ID, Vector4.zero);
            Shader.SetGlobalFloat(_MESH_INK_OFF_ID, 0f);

            return;
        }

        int width = source.width;
        int height = source.height;

        if (CMobileDisplay.Lightweight3DEnabled)
        {
            int scaledWidth = _camera.scaledPixelWidth;
            int scaledHeight = _camera.scaledPixelHeight;

            if (CanShareScaledDepth(scaledWidth, scaledHeight))
            {
                width = scaledWidth;
                height = scaledHeight;
            }
        }

        if (_inkDepth != null && (_inkDepth.width != width || _inkDepth.height != height)) ReleaseInk();

        if (_inkDepth == null)
        {
            PrepareInk(width, height, windows);
            Graphics.ExecuteCommandBuffer(_inkCommands);
        }

        if (_cutAboveHeight) Shader.DisableKeyword(_HEIGHT_CUT);

        SetFrameValues(width, height, _inkColor, _inkDepth);

        int halfWidth = Mathf.Max(1, width / 2);
        int halfHeight = Mathf.Max(1, height / 2);
        SetLightweightFinish(CMobileDisplay.IsLowQuality);
        bool reduced = CMobileDisplay.Quality != EGraphicsQuality.High;
        int maxShadeHeight = _MAX_SHADE_HEIGHT;
        int glowDivisor = reduced ? 2 : 1;

        if (_lightweight) maxShadeHeight = _LOW_FOG_HEIGHT;

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        else if (IsWorkView)
        {
            maxShadeHeight = _WORK_SHADE_HEIGHT;
            glowDivisor = 2;
        }

        else if (reduced || (!_cutAboveHeight && _room != null && _room.Evening > 0f))
        {
            maxShadeHeight = _EVENING_SHADE_HEIGHT;
        }
#else
        else if (reduced) maxShadeHeight = _REDUCED_SHADE_HEIGHT;
#endif
        int shadeHeight = Mathf.Min(halfHeight, maxShadeHeight);
        int shadeWidth = Mathf.Max(1, Mathf.RoundToInt(halfWidth * (float)shadeHeight / halfHeight));
        RenderTexture fog = RenderLighting(_inkColor, shadeWidth, shadeHeight, out RenderTexture shade);
        RenderTexture glow = BloomEnabled
            ? RenderGlow(source, Mathf.Max(1, halfWidth / glowDivisor), Mathf.Max(1, halfHeight / glowDivisor))
            : null;

        if (shade != null) _finish.SetTexture(_SHADE_TEX_ID, shade);

        _finish.SetTexture(_FOG_TEX_ID, fog);
        _finish.SetTexture(_GLOW_TEX_ID, glow != null ? (Texture)glow : Texture2D.blackTexture);
        RenderTexture output = destination;

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        if (CanCacheMenu)
        {
            if (_menuBackground == null)
            {
                _menuBackground = new RenderTexture(_camera.pixelWidth, _camera.pixelHeight, 0,
                    RenderTextureFormat.ARGB32)
                {
                    name = "Menu Background",
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            _nextMenuFrame = Time.unscaledTimeAsDouble + _HALL_MENU_INTERVAL;
            _menuView = this;
            _menuQuality = CMobileDisplay.Quality;
            _menuProjection = _camera.projectionMatrix;
            _menuTransform = _camera.worldToCameraMatrix;
            output = _menuBackground;
        }
#endif
        Graphics.Blit(source, output, _finish, _FINAL_PASS);

        if (output != destination) Graphics.Blit(output, destination);
        if (glow != null) RenderTexture.ReleaseTemporary(glow);
        RenderTexture.ReleaseTemporary(fog);

        if (shade != null) RenderTexture.ReleaseTemporary(shade);

        ReleaseInk();
        Shader.SetGlobalVector(_ROOM_CUT_ID, Vector4.zero);
        Shader.SetGlobalFloat(_MESH_INK_OFF_ID, 0f);
    }

    private void ReleaseInk()
    {
        if (_inkDepth == null) return;

        RenderTexture.ReleaseTemporary(_inkDepth);
        RenderTexture.ReleaseTemporary(_inkColor);
        _inkDepth = null;
        _inkColor = null;
    }

    private void PrepareInk(int width, int height, CWindowCulling windows)
    {
        UpdateRenderers();
        _inkColor = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32,
            RenderTextureReadWrite.Linear);
        _inkDepth = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.Depth);
        _inkColor.filterMode = FilterMode.Point;
        _inkDepth.filterMode = FilterMode.Point;

        _inkCommands.Clear();
        _inkCommands.SetRenderTarget(_inkColor, _inkDepth);
        _inkCommands.ClearRenderTarget(true, true, Color.clear);
        _inkCommands.SetViewProjectionMatrices(_camera.worldToCameraMatrix, _camera.projectionMatrix);

        int cullingMask = _camera.cullingMask;
        bool hideTopViewRenderers = _cutAboveHeight && IsTopView;
        GeometryUtility.CalculateFrustumPlanes(_camera, _frustum);
        Renderer previous = null;
        bool visible = false;
        bool aboveCut = false;
        bool cutEnabled = _cutAboveHeight;
        bool crossesCut = false;
        float lastInkClass = -1f;
        Rect area = windows?.GetPixelRect(width, height) ?? default;
        bool crop = area.width > 0f && area.height > 0f
            && (area.width < width || area.height < height);
        bool clipped = false;

        foreach (SInkDraw draw in _inkDraws)
        {
            Renderer target = draw.Renderer;
            Material material = draw.Material;

            if (target == null || material == null) continue;

            if (target != previous)
            {
                previous = target;
                visible = target.isVisible && target.enabled && !target.forceRenderingOff
                    && target.gameObject.activeInHierarchy
                    && (!hideTopViewRenderers || System.Array.IndexOf(_topViewHidden, target) < 0)
                    && (cullingMask & (1 << target.gameObject.layer)) != 0;

                if (visible)
                {
                    Bounds bounds = target.bounds;
                    visible = GeometryUtility.TestPlanesAABB(_frustum, bounds);
                    aboveCut = _cutAboveHeight && bounds.min.y > _cutHeight;
                    crossesCut = bounds.max.y >= _cutHeight;
                }
            }

            if (!visible) continue;

            bool otter = Mathf.Abs(draw.InkClass - _OTTER_INK_CLASS) <= 0.5f;

            if (aboveCut && draw.Pass < 0 && !otter) continue;

            bool needsCut = _cutAboveHeight && (draw.Pass >= 0 || (crossesCut && !otter));

            if (needsCut != cutEnabled)
            {
                if (needsCut) _inkCommands.EnableShaderKeyword(_HEIGHT_CUT);

                else _inkCommands.DisableShaderKeyword(_HEIGHT_CUT);

                cutEnabled = needsCut;
            }

            bool exterior = crop && draw.Pass >= 0 && windows.IsExterior(target);

            if (clipped != exterior)
            {
                if (exterior) _inkCommands.EnableScissorRect(area);

                else _inkCommands.DisableScissorRect();

                clipped = exterior;
            }

            if (draw.InkClass != lastInkClass)
            {
                lastInkClass = draw.InkClass;
                _inkCommands.SetGlobalFloat(_INK_CLASS_DRAW_ID, lastInkClass);
            }

            int pass = Mathf.Max(0, draw.Pass);

            if (draw.Mesh == null)
            {
                _inkCommands.DrawRenderer(target, material, draw.Submesh, pass);

                continue;
            }

            Matrix4x4 model = target.transform.localToWorldMatrix;

            if (draw.Cells == null || draw.Cells.Length == 0)
            {
                _inkCommands.DrawMesh(draw.Mesh, model, material, 0, pass);

                continue;
            }

            Matrix4x4 clip = _camera.projectionMatrix * _camera.worldToCameraMatrix * model;
            GeometryUtility.CalculateFrustumPlanes(clip, _localFrustum);

            for (int i = 0; i < draw.Cells.Length; i++)
            {
                if (!GeometryUtility.TestPlanesAABB(_localFrustum, draw.Cells[i])) continue;

                _inkCommands.DrawMesh(draw.Mesh, model, material, i, pass);
            }
        }

        if (_cutAboveHeight && !cutEnabled) _inkCommands.EnableShaderKeyword(_HEIGHT_CUT);

        if (clipped) _inkCommands.DisableScissorRect();
    }

    private void SetFrameValues(int width, int height, RenderTexture inkColor, RenderTexture inkDepth)
    {
        Matrix4x4 projection = _camera.projectionMatrix;
        bool orthographic = _camera.orthographic;
        float roomUnit = Shader.GetGlobalFloat(_ROOM_UNIT_ID);

        if (roomUnit <= 0f) roomUnit = 1f;

        float projScale = orthographic ? 0.5f * projection.m11 / roomUnit : 0.5f * projection.m11;

        Matrix4x4 gpuProjection = GL.GetGPUProjectionMatrix(projection, false);

        _finish.SetTexture(_INK_NORMALS_ID, inkColor);
        _finish.SetTexture(_INK_DEPTH_ID, inkDepth);
        _finish.SetMatrix(_INK_PROJ_INV_ID, gpuProjection.inverse);
        _finish.SetMatrix(_INK_CAM_TO_WORLD_ID, _camera.cameraToWorldMatrix);
        _finish.SetVector(_INK_CAM_POS_ID, _camera.transform.position);
        _finish.SetVector(_INK_RES_ID, new Vector4(width, height, 1f / width, 1f / height));
        _finish.SetFloat(_INK_ORTHO_ID, orthographic ? 1f : 0f);
        _finish.SetFloat(_PROJ_SCALE_ID, projScale);
        _finish.SetFloat(_AO_OTTER_ID, _contactShadeOnOtter);

        Bounds interior = _room != null ? _room.Interior : new Bounds();
        _finish.SetVector(_ROOM_MIN_ID, interior.min);
        _finish.SetVector(_ROOM_MAX_ID, interior.max);
        float evening = _room != null ? _room.Evening : 0f;
        _finish.SetVector(_HAZE_ID, Color.Lerp(_haze, new Color(.0008f, .001f, .0031f), evening));
        _finish.SetFloat(_SHAFT_DENSITY_ID, Mathf.Lerp(_shaftDensity, .003f, evening));
        _finish.SetFloat(_SHAFT_FORWARD_ID, _shaftForward);
        _finish.SetFloat(_SHAFT_BIAS_ID, _shaftBias);
        _finish.SetFloat(_THRESHOLD_ID, Mathf.Lerp(_glowThreshold, .81f, evening));

        float lineScale = _cutAboveHeight ? 1f : Mathf.Max(1f, height / _INK_REFERENCE_HEIGHT);
        _finish.SetFloat(_LINE_WIDTH_ID, _lineWidth * lineScale);
        _finish.SetFloat(_LINES_ID, _lineStrength);
        _finish.SetFloat(_AO_STRENGTH_ID, _contactShade);
        _finish.SetFloat(_EXPOSURE_ID, Mathf.Lerp(_exposure, 1.039f, evening));
        _finish.SetFloat(_GLOW_ID, Mathf.Lerp(_glow, .425f, evening));
        _finish.SetFloat(_SATURATION_ID, Mathf.Lerp(_saturation, 1.09f, evening));
        _finish.SetFloat(_KNEE_ID, _knee);
        _finish.SetFloat(_VIGNETTE_ID, Mathf.Lerp(_vignette, .196f, evening));
        _finish.SetFloat(_OTTER_CLEAN_ID, Mathf.Lerp(_otterClean, .76f, evening));

        _finish.SetVector(_OTTER_TINT_ID, Color.Lerp(_otterTint, new Color(.995f, .912f, .824f), evening));
        _finish.SetVector(_LINE_TONE_ID, (Vector4)_lineTone);
        _finish.SetVector(_SHADOW_TINT_ID, Color.Lerp(_shadowTint, new Color(.86f, .849f, 1.02f), evening));
        _finish.SetVector(_LIFT_TINT_ID, Color.Lerp(_liftTint, new Color(.0022f, .0035f, .009f), evening));
        _finish.SetVector(_GAIN_TINT_ID, Color.Lerp(_gainTint, new Color(1f, .993f, 1.012f), evening));
        _finish.SetVector(_AO_TINT_ID, (Vector4)_contactShadeTint);
        _finish.SetVector(_BACKDROP_ID, (Vector4)_backdrop);
    }

    private void SetLightweightFinish(bool enabled)
    {
        if (_lightweight == enabled) return;

        _lightweight = enabled;

        if (enabled)
        {
            if (_separateShade) _finish.DisableKeyword(_SEPARATE_SHADE);

            _finish.EnableKeyword(_LIGHT_FINISH);
        }

        else
        {
            _finish.DisableKeyword(_LIGHT_FINISH);

            if (_separateShade) _finish.EnableKeyword(_SEPARATE_SHADE);
        }
    }

    private RenderTexture RenderLighting(RenderTexture inkColor, int width, int height, out RenderTexture shade)
    {
        if (_lightweight)
        {
            shade = null;

            return RenderFog(inkColor, width, height, _lightFormat);
        }

        shade = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.RGHalf);
        RenderTexture blur = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.RGHalf);
        shade.filterMode = FilterMode.Point;
        blur.filterMode = FilterMode.Point;
        Graphics.Blit(inkColor, shade, _finish, _CONTACT_SHADE_PASS);

        _finish.SetVector(_BLUR_DIRECTION_ID, new Vector4(1f / width, 0f, 0f, 0f));
        Graphics.Blit(shade, blur, _finish, _BLUR_PASS);
        _finish.SetVector(_BLUR_DIRECTION_ID, new Vector4(0f, 1f / height, 0f, 0f));

        if (_separateShade)
        {
            Graphics.Blit(blur, shade, _finish, _BLUR_PASS);
            shade.filterMode = FilterMode.Bilinear;
        }

        else
        {
            RenderTexture.ReleaseTemporary(shade);
            shade = null;
        }

        RenderTextureFormat format = _separateShade ? _lightFormat : RenderTextureFormat.ARGBHalf;
        RenderTexture fog = RenderFog(blur, width, height, format);
        RenderTexture.ReleaseTemporary(blur);

        return fog;
    }

    private RenderTexture RenderFog(RenderTexture source, int width, int height, RenderTextureFormat format)
    {
        RenderTexture fog = RenderTexture.GetTemporary(width, height, 0, format);
        fog.filterMode = FilterMode.Bilinear;
        Graphics.Blit(source, fog, _finish, _SHAFT_PASS);

        return fog;
    }

    private RenderTexture RenderGlow(RenderTexture scene, int width, int height)
    {
        for (int i = 0; i < _GLOW_LEVELS; i++)
        {
            _glowDown[i] = RenderTexture.GetTemporary(width, height, 0, _lightFormat);
            _glowDown[i].filterMode = FilterMode.Bilinear;
            Graphics.Blit(i == 0 ? scene : _glowDown[i - 1], _glowDown[i], _finish,
                i == 0 ? _GLOW_PICK_PASS : _GLOW_DOWN_PASS);
            width = Mathf.Max(1, width / 2);
            height = Mathf.Max(1, height / 2);
        }

        RenderTexture current = _glowDown[_GLOW_LEVELS - 1];
        _glowDown[_GLOW_LEVELS - 1] = null;

        for (int i = _GLOW_LEVELS - 2; i >= 0; i--)
        {
            RenderTexture finer = _glowDown[i];
            Graphics.Blit(current, finer, _finish, _GLOW_UP_PASS);
            RenderTexture.ReleaseTemporary(current);
            _glowDown[i] = null;
            current = finer;
        }

        return current;
    }

    private void AddInkDraws<T>(Renderer[] renderers, bool collectCuts = false) where T : Renderer
    {
        foreach (Renderer target in renderers)
        {
            if (target is not T || target == null) continue;

            if (target.gameObject.layer == _UI_LAYER || target.shadowCastingMode == ShadowCastingMode.ShadowsOnly)
            {
                continue;
            }

            bool otter = _otterRoot != null && target.transform.IsChildOf(_otterRoot);
            int submeshCount = GetSubmeshCount(target);
            target.GetSharedMaterials(_sharedMaterials);

            if (collectCuts) CollectCutRenderer(target);

            if (target.isPartOfStaticBatch) submeshCount = Mathf.Min(submeshCount, _sharedMaterials.Count);

            for (int submesh = 0; submesh < submeshCount; submesh++)
            {
                Material material = _sharedMaterials.Count > 0
                    ? _sharedMaterials[Mathf.Min(submesh, _sharedMaterials.Count - 1)]
                    : null;

                if (material == null || material.renderQueue >= (int)RenderQueue.GeometryLast) continue;

                if (System.Array.IndexOf(_skipShaders, material.shader) >= 0) continue;

                float inkClass = material.HasProperty(_MATERIAL_INK_CLASS_ID)
                    ? material.GetFloat(_MATERIAL_INK_CLASS_ID)
                    : 1f;

                if (inkClass < 0f) continue;

                int cull = material.HasProperty(_MATERIAL_CULL_ID)
                    ? Mathf.Clamp(Mathf.RoundToInt(material.GetFloat(_MATERIAL_CULL_ID)), 0, 2)
                    : (int)CullMode.Back;

                int pass = material.passCount > 1 ? material.FindPass("InkNormals") : -1;

                var draws = pass >= 0 && material.IsKeywordEnabled(_LEAVES) ? _foliageDraws : _inkDraws;

                draws.Add(new SInkDraw
                {
                    Renderer = target,
                    Submesh = submesh,
                    InkClass = otter ? _OTTER_INK_CLASS : inkClass,
                    Material = pass >= 0 ? material : _normalMaterials[cull],
                    Cull = cull,
                    Pass = pass
                });
            }
        }
    }

    private void CollectCutRenderer(Renderer target)
    {
        if (_sharedMaterials.Count == 0) return;

        Material first = _sharedMaterials[0];

        if (first == null) return;

        if (_sharedMaterials.Count == 1 && first.IsKeywordEnabled(_FLOOR_LIGHT) && target.bounds.max.y < _cutHeight)
        {
            _floor = target;

            return;
        }

        if (_sharedMaterials.Count == 1 && first.GetTag("RoomCut", false) == "Contour")
        {
            _contours.Add(target);

            return;
        }

        if (target.bounds.min.y <= _cutHeight) return;

        foreach (Material material in _sharedMaterials)
        {
            if (material == null || material.GetTag("RoomCut", false) != "Height") return;
        }

        _ceilings.Add(target);
    }

    private static int GetSubmeshCount(Renderer target)
    {
        if (target is SkinnedMeshRenderer skinned)
        {
            return skinned.sharedMesh != null ? skinned.sharedMesh.subMeshCount : 0;
        }

        if (target.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
        {
            return filter.sharedMesh.subMeshCount;
        }

        return 0;
    }

    private static bool IsSupported(Shader shader)
    {
        return shader != null && shader.isSupported && shader.name != "Hidden/InternalErrorShader";
    }

    private bool CreateMaterials()
    {
        Shader finishShader = _finishShader != null
            ? _finishShader
            : Shader.Find("Hidden/SudalCafe/RoastHouse/Screen Finish");
        Shader normalsShader = _normalsShader != null
            ? _normalsShader
            : Shader.Find("Hidden/SudalCafe/RoastHouse/Screen Normals");

        if (!IsSupported(finishShader)) return false;

        if (!IsSupported(normalsShader))
        {
            normalsShader = Resources.Load<Shader>("Shaders/ScreenNormalsLite");

            if (!IsSupported(normalsShader)) return false;
        }

        _finish = new Material(finishShader) { hideFlags = HideFlags.HideAndDontSave };
        _lightweight = false;
        _separateShade = !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf);

        if (_separateShade) _finish.EnableKeyword(_SEPARATE_SHADE);

        for (int i = 0; i < _normalMaterials.Length; i++)
        {
            _normalMaterials[i] = new Material(normalsShader) { hideFlags = HideFlags.HideAndDontSave };
            _normalMaterials[i].SetFloat(_MATERIAL_CULL_ID, i);
        }

        return true;
    }

    private static void ReleaseObject(Object target)
    {
        if (Application.isPlaying) Destroy(target);

        else DestroyImmediate(target);
    }

#if UNITY_EDITOR
    private const int _TRIANGLES_PER_CELL = 4096;

    [PostProcessScene(-100)]
    private static void BuildInkMeshes()
    {
        if (!BuildPipeline.isBuildingPlayer && !EditorApplication.isPlayingOrWillChangePlaymode) return;

        var meshes = new Dictionary<(Mesh, int, int), SInkGroup>();
        GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();

        foreach (GameObject root in roots)
        {
            foreach (CScreenFinish finish in root.GetComponentsInChildren<CScreenFinish>(true))
            {
                if (finish._combineStaticOutlines) finish.CollectInkMeshes(roots, meshes);
            }
        }
    }

    private void CollectInkMeshes(GameObject[] roots, Dictionary<(Mesh, int, int), SInkGroup> meshes)
    {
        var groups = new List<SInkGroup>();

        foreach (GameObject root in roots)
        {
            foreach (MeshRenderer target in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!GameObjectUtility.AreStaticEditorFlagsSet(target.gameObject, StaticEditorFlags.BatchingStatic))
                {
                    continue;
                }

                if (target.isPartOfStaticBatch) continue;

                if (!target.TryGetComponent(out MeshFilter filter)) continue;

                Mesh source = filter.sharedMesh;

                if (source == null || source.subMeshCount < 2) continue;

                _inkDraws.Clear();
                _foliageDraws.Clear();
                AddInkDraws<MeshRenderer>(new Renderer[] { target });

                for (int i = 0; i < _inkDraws.Count;)
                {
                    SInkDraw first = _inkDraws[i];
                    int count = CountMatchingDraws(i);
                    i += count;

                    if (count < 2 || first.Pass >= 0) continue;

                    var key = (source, first.Submesh, count);

                    if (!meshes.TryGetValue(key, out SInkGroup group))
                    {
                        group = CreateInkGroup(source, first.Submesh, count);
                        meshes.Add(key, group);
                    }

                    if (group.Mesh == null) continue;

                    group.Renderer = target;
                    groups.Add(group);
                }
            }
        }

        _inkGroups = groups.ToArray();
        _inkDraws.Clear();
        _foliageDraws.Clear();
        _renderers = null;
    }

    private static SInkGroup CreateInkGroup(Mesh source, int first, int count)
    {
        if (!source.HasVertexAttribute(VertexAttribute.Normal)) return default;

        var indices = new List<int>();

        for (int i = first; i < first + count; i++)
        {
            if (source.GetTopology(i) != MeshTopology.Triangles) return default;

            indices.AddRange(source.GetTriangles(i));
        }

        Vector3[] positions = source.vertices;
        Vector3[] normals = source.normals;

        if (indices.Count == 0 || positions.Length != source.vertexCount || normals.Length != positions.Length)
        {
            return default;
        }

        var mesh = new Mesh
        {
            name = source.name + " Ink",
            indexFormat = source.vertexCount > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16,
            vertices = positions,
            normals = normals
        };
        Bounds[] cells = SetInkTriangles(mesh, indices, positions, source.bounds);
        mesh.bounds = source.bounds;
        mesh.OptimizeReorderVertexBuffer();
        mesh.UploadMeshData(true);

        return new SInkGroup { Mesh = mesh, Cells = cells, First = first, Count = count };
    }

    private static Bounds[] SetInkTriangles(Mesh mesh, List<int> indices, Vector3[] positions, Bounds bounds)
    {
        int count = indices.Count / (3 * _TRIANGLES_PER_CELL);
        Vector3 size = bounds.size;

        if (count < 4 || size.x <= 0f || size.z <= 0f)
        {
            mesh.SetTriangles(indices, 0, false);

            return null;
        }

        int columns = Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(count * size.x / size.z)), 1, count);
        int rows = Mathf.RoundToInt((float)count / columns);
        var cells = new Dictionary<int, List<int>>();
        Vector3 min = bounds.min;

        for (int i = 0; i < indices.Count; i += 3)
        {
            int a = indices[i];
            int b = indices[i + 1];
            int c = indices[i + 2];
            Vector3 center = (positions[a] + positions[b] + positions[c]) / 3f - min;
            int x = Mathf.Clamp((int)(center.x * columns / size.x), 0, columns - 1);
            int z = Mathf.Clamp((int)(center.z * rows / size.z), 0, rows - 1);
            int key = z * columns + x;

            if (!cells.TryGetValue(key, out List<int> cell))
            {
                cell = new List<int>();
                cells.Add(key, cell);
            }

            cell.Add(a);
            cell.Add(b);
            cell.Add(c);
        }

        mesh.subMeshCount = cells.Count;
        int submesh = 0;
        Bounds[] areas = new Bounds[cells.Count];

        foreach (List<int> cell in cells.Values)
        {
            Bounds area = new Bounds(positions[cell[0]], Vector3.zero);

            foreach (int index in cell) area.Encapsulate(positions[index]);

            areas[submesh] = area;
            mesh.SetTriangles(cell, submesh, false);
            submesh++;
        }

        return areas;
    }
#endif
}
