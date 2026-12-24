using UnityEngine;

/// <summary>
/// 컵이 접촉한 대상의 종류입니다.
/// </summary>
public enum TrickCafeContactType
{
    None,
    PoolWall,
    Mirror
}

/// <summary>
/// 가장 가까운 접촉의 계산 결과입니다.
///
/// 모든 위치와 방향은 기존 ShootingManager와 같은
/// 월드 XZ 평면 좌표를 사용합니다.
/// </summary>
public struct TrickCafeContact
{
    public TrickCafeContactType Type;

    // 시작 위치부터 접촉까지의 월드 거리입니다.
    public float Distance;

    // 접촉 시점의 컵 중심 위치입니다.
    public Vector2 Position;

    // 접촉 면의 법선입니다.
    public Vector2 Normal;

    // 기존 풀 벽 접촉 정보입니다.
    public CPoolReflection.Wall Wall;

    // 거울에 접촉한 경우 실제 대상입니다.
    public CTrickCafeMirror Mirror;

    public bool HasContact => Type != TrickCafeContactType.None;
}