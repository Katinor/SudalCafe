using UnityEngine;

/// <summary>
/// 고정형 반사거울입니다.
/// 직접적인 충돌 및 반사 계산은 PathSolver에서 처리합니다.
/// </summary>
public sealed class CTrickCafeMirror : CTrickCafeGimmick
{
    [Header("반사거울 판정 크기")]
    // X = 가로 길이
    // Y = 로컬 Z 방향 두께
    [SerializeField] private Vector2 _sizeXZ = new Vector2(0.8f, 0.08f);

    [Header("내구도 표시")]
    [SerializeField] private TextMesh _durabilityLabel;     // 화면에 남은 내구도를 표시하기 위한 임시 숫자

    public Vector2 SizeXZ => _sizeXZ;

    public bool HasValidSize =>
        _sizeXZ.x > 0f
        && _sizeXZ.y > 0f
        && !float.IsInfinity(_sizeXZ.x)
        && !float.IsInfinity(_sizeXZ.y);

    /// <summary>
    /// 실제 컵이 거울 접촉 지점에 도착한 경우 호출합니다.
    /// 내구도가 감소했다면 true를 반환합니다.
    /// </summary>
    public bool ApplyActualHit()
    {
        return ConsumeDurability();
    }

    /// <summary>
    /// 부모 클래스에서 내구도를 변경하면 호출됩니다.
    /// </summary>
    protected override void RefreshVisual()
    {
        if (_durabilityLabel == null)
            return;

        _durabilityLabel.text =
            RemainingDurability.ToString();
    }

    /// <summary>
    /// Unity Scene 창에서 임시 충돌 영역을 확인합니다.
    /// Game 화면에는 표시되지 않습니다.
    /// </summary>
    private void OnDrawGizmosSelected()
    {
        Matrix4x4 previousMatrix = Gizmos.matrix;
        Color previousColor = Gizmos.color;

        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = Color.cyan;

        Gizmos.DrawWireCube(new Vector3(0f, 0.125f, 0f), new Vector3(_sizeXZ.x, 0.25f, _sizeXZ.y));

        Gizmos.matrix = previousMatrix;
        Gizmos.color = previousColor;
    }
}