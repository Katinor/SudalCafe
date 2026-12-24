using UnityEngine;

/// <summary>
/// 기존 풀 벽과 반사거울의 접촉 계산을 담당합니다.
///
/// 이 클래스는 접촉 계산만 수행합니다.
/// 실제 내구도와 SO 원본은 변경하지 않습니다.
/// </summary>
public static class TrickCafePathSolver
{
    private const float Epsilon = 0.00001f;

    /// <summary>
    /// 기존 풀 벽까지의 접촉 후보를 계산합니다.
    /// 기존 AdvanceToContact가 position을 변경하므로
    /// 시작 위치의 복사본을 사용합니다.
    /// </summary>
    public static TrickCafeContact GetWallContact(
        Rect centerBounds,
        Vector2 origin,
        Vector2 direction)
    {
        Vector2 position = origin;

        double remainingDistance =
            double.PositiveInfinity;

        CPoolReflection.Wall wall =
            CPoolReflection.AdvanceToContact(
                centerBounds,
                ref position,
                direction,
                ref remainingDistance);

        if (wall == CPoolReflection.Wall.None)
            return default;

        return new TrickCafeContact
        {
            Type = TrickCafeContactType.PoolWall,
            Distance = Vector2.Distance(origin, position),
            Position = position,
            Wall = wall
        };
    }

    /// <summary>
    /// 두 접촉 후보 중 더 가까운 후보를 반환합니다.
    ///
    /// 동일 거리에서는 기존 후보를 우선합니다.
    /// 벽을 먼저 전달하면 벽이 우선됩니다.
    /// </summary>
    public static TrickCafeContact SelectNearest(
        TrickCafeContact first,
        TrickCafeContact second)
    {
        if (!first.HasContact)
            return second;

        if (!second.HasContact)
            return first;

        return second.Distance < first.Distance - Epsilon
            ? second
            : first;
    }

    /// <summary>
    /// 거울의 월드 XZ 방향과 실제 크기를 구합니다.
    ///
    /// 오늘 구현의 대상은 수평 풀 위에 고정된 거울입니다.
    /// 부모 스케일로 인해 기울거나 비직교 형태가 되면
    /// 잘못된 충돌 계산을 방지하기 위해 거부합니다.
    /// </summary>
    private static bool TryGetMirrorGeometry(CTrickCafeMirror mirror,out Vector2 center,
                                             out Vector2 axisX, out Vector2 axisZ, out Vector2 halfSize)
    {
        center = default;
        axisX = default;
        axisZ = default;
        halfSize = default;

        if (mirror == null || !mirror.HasValidSize) return false;

        Transform tr = mirror.transform;

        Vector3 right = tr.TransformVector(Vector3.right);
        Vector3 forward = tr.TransformVector(Vector3.forward);

        // XZ 평면에서 벗어나도록 기울어진 모델은 거부합니다.
        if (Mathf.Abs(right.y) > Epsilon || Mathf.Abs(forward.y) > Epsilon) return false;

        Vector2 x = new Vector2(right.x, right.z);
        Vector2 z = new Vector2(forward.x, forward.z);

        float scaleX = x.magnitude;
        float scaleZ = z.magnitude;

        if (scaleX <= Epsilon || scaleZ <= Epsilon) return false;

        axisX = x / scaleX;
        axisZ = z / scaleZ;

        // 두 축이 직각인지 확인합니다.
        if (Mathf.Abs(Vector2.Dot(axisX, axisZ)) > 0.001f) return false;

        center = new Vector2(tr.position.x, tr.position.z);

        halfSize = new Vector2(mirror.SizeXZ.x * scaleX * 0.5f, mirror.SizeXZ.y * scaleZ * 0.5f);

        return true;
    }

    /// <summary>
    /// 배치 검사에 사용할 월드 XZ 사각형을 구합니다.
    /// 회전된 거울 전체가 포함되는 보수적인 범위입니다.
    /// </summary>
    public static bool TryGetWorldBounds(CTrickCafeMirror mirror, out Rect bounds)
    {
        bounds = default;

        if (!TryGetMirrorGeometry
            (
                mirror,
                out Vector2 center,
                out Vector2 axisX,
                out Vector2 axisZ,
                out Vector2 half
            ))
            return false;

        float extentX = Mathf.Abs(axisX.x) * half.x + Mathf.Abs(axisZ.x) * half.y;

        float extentZ = Mathf.Abs(axisX.y) * half.x + Mathf.Abs(axisZ.y) * half.y;

        bounds = Rect.MinMaxRect
            (
                center.x - extentX,
                center.y - extentZ,
                center.x + extentX,
                center.y + extentZ
            );

        return true;
    }

    /// <summary>
    /// 원형 컵과 직사각형 거울 사이의 첫 접촉을 계산합니다.
    /// 면 접촉과 모서리 접촉을 모두 검사합니다.
    /// </summary>
    public static bool TryGetMirrorContact(Vector2 origin, Vector2 direction, float maxDistance,float cupRadius,
                                           CTrickCafeMirror mirror, out TrickCafeContact contact)
    {
        contact = default;

        if (mirror == null || !mirror.IsActive) return false;

        if (maxDistance < 0f || cupRadius <= 0f || direction.sqrMagnitude <= Epsilon) return false;

        if (!TryGetMirrorGeometry
            (
                mirror,
                out Vector2 center,
                out Vector2 axisX,
                out Vector2 axisZ,
                out Vector2 half
            ))
            return false;

        direction.Normalize();

        // 월드 좌표에서 거울 기준 좌표로 변환합니다.
        Vector2 offset = origin - center;

        Vector2 p = new Vector2(Vector2.Dot(offset, axisX), Vector2.Dot(offset, axisZ));

        Vector2 d = new Vector2(Vector2.Dot(direction, axisX), Vector2.Dot(direction, axisZ));

        float bestDistance = float.PositiveInfinity;
        Vector2 bestNormal = Vector2.zero;

        // 1. 왼쪽과 오른쪽 면 검사
        if (Mathf.Abs(d.x) > Epsilon)
        {
            for (int sign = -1; sign <= 1; sign += 2)
            {
                // 컵 반경까지 포함한 면의 위치입니다.
                float face = sign * (half.x + cupRadius);

                float distance = (face - p.x) / d.x;

                float hitZ = p.y + d.y * distance;

                if (Mathf.Abs(hitZ) > half.y + Epsilon) continue;

                ConsiderCandidate
                    (
                        distance,
                        new Vector2(sign, 0f),
                        d,
                        maxDistance,
                        ref bestDistance,
                        ref bestNormal
                    );
            }
        }

        // 2. 앞쪽과 뒤쪽 면 검사
        if (Mathf.Abs(d.y) > Epsilon)
        {
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float face = sign * (half.y + cupRadius);

                float distance = (face - p.y) / d.y;

                float hitX = p.x + d.x * distance;

                if (Mathf.Abs(hitX) > half.x + Epsilon) continue;

                ConsiderCandidate
                    (
                        distance,
                        new Vector2(0f, sign),
                        d,
                        maxDistance,
                        ref bestDistance,
                        ref bestNormal
                    );
            }
        }

        // 3. 네 모서리 검사
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector2 corner = new Vector2(sx * half.x, sz * half.y);

                Vector2 difference = p - corner;

                // 이동하는 원과 모서리의 접촉 거리 계산입니다.
                float b = Vector2.Dot(difference, d);

                float c = difference.sqrMagnitude - cupRadius * cupRadius;

                float discriminant = b * b - c;

                if (discriminant < 0f) continue;

                float distance = -b - Mathf.Sqrt(discriminant);

                if (distance < -Epsilon || distance > maxDistance + Epsilon) continue;

                Vector2 hitPosition = p + d * distance;

                Vector2 radial = hitPosition - corner;

                // 모서리 바깥쪽의 원호만 검사합니다.
                if (radial.x * sx < -Epsilon || radial.y * sz < -Epsilon) continue;

                ConsiderCandidate
                    (
                        distance,
                        radial.normalized,
                        d,
                        maxDistance,
                        ref bestDistance,
                        ref bestNormal
                    );
            }
        }

        // 4. 최종 결과
        if (float.IsPositiveInfinity(bestDistance)) return false;

        // 거울 기준 법선을 월드 XZ 방향으로 복원합니다.
        Vector2 worldNormal = (axisX * bestNormal.x + axisZ * bestNormal.y).normalized;

        contact = new TrickCafeContact
        {
            Type = TrickCafeContactType.Mirror,

            Distance = bestDistance,

            Position = origin + direction * bestDistance,

            Normal = worldNormal,

            Mirror = mirror
        };

        return true;
    }

    /// <summary>
    /// 유효한 접촉 후보인지 확인하고,
    /// 이전 결과보다 가까우면 교체합니다.
    /// </summary>
    private static void ConsiderCandidate(float distance, Vector2 normal,Vector2 direction, 
                                          float maxDistance,ref float bestDistance, ref Vector2 bestNormal)
    {
        if (float.IsNaN(distance) || float.IsInfinity(distance)) return;

        if (distance < -Epsilon || distance > maxDistance + Epsilon) return;

        if (normal.sqrMagnitude <= Epsilon) return;

        // 거울에서 멀어지는 방향은 접촉으로 인정하지 않습니다.
        // 반사 후 동일 면에서 반복 접촉하는 현상을 방지합니다.
        if (Vector2.Dot(direction, normal) >= -Epsilon) return;

        distance = Mathf.Max(0f, distance);

        if (distance >= bestDistance) return;

        bestDistance = distance;
        bestNormal = normal;
    }

    /// <summary>
    /// 거울 표면의 법선으로 방향을 반사합니다.
    /// </summary>
    public static Vector2 ReflectMirror(Vector2 direction, Vector2 normal)
    {
        return Vector2.Reflect(direction.normalized, normal.normalized).normalized;
    }
}