using System;
using UnityEngine;

/// <summary>
/// 묘기카페 기믹이 공통으로 사용하는 부모 클래스입니다.
/// 거울, 벽 등에서 상속하여 사용
/// </summary>
public abstract class CTrickCafeGimmick : MonoBehaviour
{
    public string PlacementId { get; private set; }             // 현재 스테이지 내부에서 사용하는 기믹 ID입니다.
    public int MaxDurability { get; private set; }              // 최초 내구도입니다.
    public int RemainingDurability { get; private set; }        // 실제 플레이 중 남아 있는 내구도입니다.
    public bool IsActive { get; private set; }                  // 현재 작동 가능한 상태인지 확인합니다.

    /// <summary>
    /// 매니저가 프리팹을 생성한 후 호출.
    /// 원본 설정을 현재 인스턴스에 복사.
    /// </summary>
    public virtual void Initialize(TrickCafePlacement placement)
    {
        if (placement == null || !placement.IsValid())
        {
            throw new ArgumentException("잘못된 기믹 배치 데이터입니다.");
        }

        PlacementId = placement.PlacementId;

        MaxDurability = placement.Durability;
        RemainingDurability = MaxDurability;

        IsActive = true;

        gameObject.SetActive(true);

        RefreshVisual();
    }

    /// <summary>
    /// 실제 게임 플레이 중 접촉했을 때 내구도를 소모.
    /// 조준선 계산에서는 호출하면 안된다.
    /// </summary>
    protected bool ConsumeDurability()
    {
        if (!IsActive || RemainingDurability <= 0)
            return false;

        RemainingDurability--;

        RefreshVisual();

        if (RemainingDurability == 0)
        {
            Deactivate();
        }

        return true;
    }

    /// <summary>
    /// 각 기믹에서 필요한 숫자나 외형 표시를 갱신.
    /// </summary>
    protected virtual void RefreshVisual()
    {
    }

    /// <summary>
    /// 기믹의 기능을 중지.
    /// </summary>
    protected virtual void Deactivate()
    {
        IsActive = false;

        gameObject.SetActive(false);
    }

    /// <summary>
    /// 영업 종료 시 호출.
    /// 후속 기믹에서 이벤트나 타이머도 여기서 해제.
    /// </summary>
    public virtual void Cleanup()
    {
        IsActive = false;

        gameObject.SetActive(false);
    }
}