using UnityEngine;
#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine.SceneManagement;
#endif

[RequireComponent(typeof(MeshRenderer))]
public class CCreekReflection : MonoBehaviour
{
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
    private const float _REFLECTION_TOLERANCE_PIXELS = .125f;
#endif
    private const float _REDUCED_SCALE = .75f;
    private const float _LOW_SCALE = .5f;
    private const int _REDUCED_IDLE_RATE = 12;
    private static readonly int _REFLECTION_ID = Shader.PropertyToID("_ReflectionTex");

    [SerializeField, Min(64)] private int _width = 672;
    [SerializeField, Min(64)] private int _height = 420;
    [Tooltip("카메라가 정지했을 때 초당 최대 반사 갱신 횟수")]
    [SerializeField, Min(1)] private int _idleFrameRate = 20;

    [SerializeField] private Transform _exterior;
    [SerializeField] private Material _glass;
    [SerializeField] private Material _entranceGlass;
    [SerializeField] private Renderer _entranceFrame;

    [SerializeField, HideInInspector] private Bounds[] _panes;

    private CWindowCulling _windows;
    private Camera _source;
    private MeshRenderer _surface;
    private Camera _mirror;
    private RenderTexture _reflection;
    private Matrix4x4 _projection;
    private float _nextUpdate;

    private void OnEnable()
    {
        _surface = GetComponent<MeshRenderer>();
        Camera.onPreCull += BeginView;
        Camera.onPostRender += EndView;
    }

    private void BeginView(Camera source)
    {
        if (_source != null || source.cameraType != CameraType.Game || source.orthographic) return;

        if (_exterior == null || _glass == null || !source.TryGetComponent(out CScreenFinish finish)) return;

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        if (CScreenFinish.HasMenuBackground(source.gameObject)) return;
#endif

        CRoomLighting room = finish.Room;

        if (room == null || room.gameObject.scene != gameObject.scene
            || !room.Interior.Contains(source.transform.position))
        {
            return;
        }

        _source = source;
        _windows ??= new CWindowCulling(_exterior, room.transform, _glass, _entranceGlass,
            _entranceFrame, _panes);
        _windows.Cull(source);

        if (finish.isActiveAndEnabled) finish.Windows = _windows;
    }

    private void EndView(Camera source)
    {
        if (source != _source) return;

        _windows.Restore();
        _source = null;
    }

    private void OnWillRenderObject()
    {
        Camera source = Camera.current;

        if (!isActiveAndEnabled || source == null || source == _mirror || source.cameraType != CameraType.Game) return;

        Vector3 position = source.transform.position;
        float surfaceY = _surface.bounds.center.y;

        if (position.y <= surfaceY || source.orthographic) return;

        if (_mirror == null) CreateMirror();

        float scale = CMobileDisplay.Quality switch
        {
            EGraphicsQuality.Medium => _REDUCED_SCALE,
            EGraphicsQuality.Low => _LOW_SCALE,
            _ => 1f
        };

        int width = Mathf.Max(1, Mathf.RoundToInt(_width * scale));
        int height = Mathf.Max(1, Mathf.RoundToInt(_height * scale));
        int frameRate = scale < 1f ? Mathf.Min(_idleFrameRate, _REDUCED_IDLE_RATE) : _idleFrameRate;

        if (_reflection.width != width || _reflection.height != height)
        {
            _reflection.Release();
            _reflection.width = width;
            _reflection.height = height;
        }

        position.y = 2f * surfaceY - position.y;
        Vector3 forward = Vector3.Reflect(source.transform.forward, Vector3.up);

        if (Time.time < _nextUpdate && _reflection.IsCreated() && _projection == source.projectionMatrix
            && CanReuseReflection(position, forward, surfaceY)) return;

        _mirror.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward));
        _projection = source.projectionMatrix;
        _mirror.projectionMatrix = _projection;

        Vector3 normal = _mirror.worldToCameraMatrix.MultiplyVector(Vector3.up);
        float distance = position.y - surfaceY;
        Vector4 plane = new Vector4(normal.x, normal.y, normal.z, distance);
        _mirror.projectionMatrix = _mirror.CalculateObliqueMatrix(plane);
        _mirror.cullingMask = 1 << gameObject.layer;

        bool throughWindow = source == _source;

        if (throughWindow) _mirror.cullingMatrix = _windows.ReflectionCulling(_mirror);

        else _mirror.ResetCullingMatrix();

        _nextUpdate = Time.time + 1f / Mathf.Max(1, frameRate);

        _surface.forceRenderingOff = true;

        try
        {
            if (throughWindow) _windows.SetHidden(false);

            _mirror.Render();
        }

        finally
        {
            if (throughWindow) _windows.SetHidden(true);

            _surface.forceRenderingOff = false;
        }
    }

    private bool CanReuseReflection(Vector3 position, Vector3 forward, float surfaceY)
    {
        Transform view = _mirror.transform;

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        float height = surfaceY - position.y;
        float shift = Vector3.Distance(view.position, position) / height;
        float turn = Vector3.Distance(view.forward, forward);
        float pixelScale = .5f * Mathf.Max(_reflection.width * Mathf.Abs(_projection.m00),
            _reflection.height * Mathf.Abs(_projection.m11));

        return (shift + turn) * pixelScale < _REFLECTION_TOLERANCE_PIXELS;
#else
        return view.position == position && view.forward == forward;
#endif
    }

    private void CreateMirror()
    {
        GameObject mirror = new GameObject("Creek Reflection");
        mirror.hideFlags = HideFlags.HideAndDontSave;
        _mirror = mirror.AddComponent<Camera>();
        _mirror.enabled = false;
        _mirror.cameraType = CameraType.Reflection;
        _mirror.allowMSAA = false;
        _mirror.useOcclusionCulling = false;
        _mirror.clearFlags = CameraClearFlags.SolidColor;
        _mirror.backgroundColor = new Color(0.45f, 0.58f, 0.51f);

        RenderTextureFormat format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float)
            ? RenderTextureFormat.RGB111110Float
            : RenderTextureFormat.DefaultHDR;
        _reflection = new RenderTexture(_width, _height, 24, format);
        _reflection.wrapMode = TextureWrapMode.Clamp;
        _mirror.targetTexture = _reflection;

        MaterialPropertyBlock properties = new MaterialPropertyBlock();
        _surface.GetPropertyBlock(properties);
        properties.SetTexture(_REFLECTION_ID, _reflection);
        _surface.SetPropertyBlock(properties);
    }

    private void OnDisable()
    {
        Camera.onPreCull -= BeginView;
        Camera.onPostRender -= EndView;
        _windows?.Restore();
        _windows = null;
        _source = null;

        if (_mirror == null) return;

        _surface.SetPropertyBlock(null);
        _mirror.targetTexture = null;
        Destroy(_mirror.gameObject);
        _reflection.Release();
        Destroy(_reflection);
        _mirror = null;
    }

#if UNITY_EDITOR
    [PostProcessScene(-100)]
    private static void BuildWindowBounds()
    {
        if (!BuildPipeline.isBuildingPlayer && !EditorApplication.isPlayingOrWillChangePlaymode) return;

        GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();

        foreach (GameObject root in roots)
        {
            foreach (CCreekReflection creek in root.GetComponentsInChildren<CCreekReflection>(true))
            {
                if (creek._glass != null) creek.CollectWindows(roots);
            }
        }
    }

    private void CollectWindows(GameObject[] roots)
    {
        var panes = new List<Bounds>();
        var materials = new List<Material>();

        foreach (GameObject root in roots)
        {
            foreach (MeshRenderer target in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                target.GetSharedMaterials(materials);

                if (!materials.Contains(_glass)) continue;

                if (!target.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) return;

                Mesh mesh = filter.sharedMesh;

                for (int i = 0; i < materials.Count; i++)
                {
                    if (materials[i] != _glass) continue;

                    if (i >= mesh.subMeshCount || mesh.GetTopology(i) != MeshTopology.Triangles) return;

                    Vector3[] vertices = mesh.vertices;
                    int[] triangles = mesh.GetTriangles(i);

                    if (vertices.Length != mesh.vertexCount || triangles.Length == 0) return;

                    AddPanes(panes, target.localToWorldMatrix, vertices, triangles);
                }
            }
        }

        _panes = panes.ToArray();
    }

    private static void AddPanes(List<Bounds> panes, Matrix4x4 matrix, Vector3[] vertices, int[] triangles)
    {
        int start = panes.Count;

        for (int i = 0; i < triangles.Length; i += 3)
        {
            Bounds pane = new Bounds(matrix.MultiplyPoint3x4(vertices[triangles[i]]), Vector3.zero);
            pane.Encapsulate(matrix.MultiplyPoint3x4(vertices[triangles[i + 1]]));
            pane.Encapsulate(matrix.MultiplyPoint3x4(vertices[triangles[i + 2]]));

            pane.Expand(.001f);

            for (int j = panes.Count - 1; j >= start; j--)
            {
                if (!pane.Intersects(panes[j])) continue;

                pane.Encapsulate(panes[j]);
                panes.RemoveAt(j);
            }

            panes.Add(pane);
        }
    }
#endif
}
