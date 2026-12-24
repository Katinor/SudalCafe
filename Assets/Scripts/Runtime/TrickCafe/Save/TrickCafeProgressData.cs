using System;
using System.Collections.Generic;
using Newtonsoft.Json;

/// <summary>
/// 저장 슬롯에 포함되는 묘기카페 진행 기록입니다.
/// 일일 기믹 내구도나 현재 컵의 상태는 저장하지 않습니다.
/// </summary>
[Serializable]
public sealed class TrickCafeProgressData
{
    // 기존 세이브에서 필드가 빠져 있어도 정상 로드합니다.
    [JsonProperty(Required = Required.Default)] public List<string> clearedStageIds = new();

    /// <summary>
    /// 저장 데이터를 불러왔을 때
    /// null, 중복 ID, 빈 ID를 정리합니다.
    /// </summary>
    public void Normalize()
    {
        if (clearedStageIds == null)
        {
            clearedStageIds = new List<string>();
            return;
        }

        var unique = new HashSet<string>(StringComparer.Ordinal);

        var normalized = new List<string>();

        foreach (string id in clearedStageIds)
        {
            if (string.IsNullOrWhiteSpace(id)) continue;

            if (id != id.Trim()) continue;

            if (unique.Add(id))
            {
                normalized.Add(id);
            }
        }

        normalized.Sort(StringComparer.Ordinal);

        clearedStageIds = normalized;
    }

    /// <summary>
    /// 스테이지 클리어 여부를 확인합니다.
    /// </summary>
    public bool IsCleared(string id)
    {
        return !string.IsNullOrWhiteSpace(id)
            && clearedStageIds != null
            && clearedStageIds.Contains(id);
    }

    /// <summary>
    /// 스테이지 최초 클리어를 기록합니다.
    /// 이미 기록되어 있다면 false를 반환합니다.
    /// </summary>
    public bool TryMarkCleared(string id)
    {
        if (string.IsNullOrWhiteSpace(id) ||
            id != id.Trim())
            return false;

        clearedStageIds ??= new List<string>();

        if (clearedStageIds.Contains(id))
            return false;

        clearedStageIds.Add(id);

        clearedStageIds.Sort(StringComparer.Ordinal);

        return true;
    }
}