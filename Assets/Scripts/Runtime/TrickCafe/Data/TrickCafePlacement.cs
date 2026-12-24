using System;
using UnityEngine;

/// <summary>
/// 스테이지 내부에 배치할 기믹 하나의 원본 설정.
/// 실제 플레이 중에는 이 데이터으ㅢ 값을 변경하지 않는다.
[Serializable]
public sealed class TrickCafePlacement
{
    [SerializeField] private string _placementId;               // 스테이지 내부에서 기믹을 구문(고유 ID)
    [SerializeField] private CTrickCafeGimmick _prefab;         // 영업 시작 시 생성할 기믹(프리펩)

    [SerializeField] private Vector2 _localXZ;                  // 풀 중심 기준으로 하는 로컬 X,Z 좌표(놓을 위치)
    [SerializeField] private float _rotationY;                  // Y축 기준으로 회전 각도

    [SerializeField, Min(1)] private int _durability = 1;       // 기믹(거울) → 첫 생성 내구도 [일반(1), 강화(3)]

    public string PlacementId => _placementId;
    public CTrickCafeGimmick Prefab => _prefab;
    public Vector2 LocalXZ => _localXZ;
    public float RotationY => _rotationY;
    public int Durability => _durability;

    /// <summary>
    /// Inspector에서 설정한 값이 유효한지 검사
    /// </summary>
    public bool IsValid()
    {
        return !string.IsNullOrWhiteSpace(_placementId)
            && _placementId == _placementId.Trim()
            && _prefab != null
            && _durability >= 1
            && IsFinite(_localXZ.x)
            && IsFinite(_localXZ.y)
            && IsFinite(_rotationY);
    }

    // NaN과 무한대처럼 정상적인 위치로 사용할 수 없는 숫자 검사
    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value)
            && !float.IsInfinity(value);
    }
}
