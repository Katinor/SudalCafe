using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 묘기카페 스테이지 한 개의 원본 설정
/// 현재 내구도나 당일 서빙 수는 여기에 저장하지 않는다.
/// </summary>
[CreateAssetMenu(fileName = "SO_TrickCafeStage", menuName = "SudalCafe/TrickCafe/Stage")]
public sealed class CTrickCafeStageSO : ScriptableObject
{
    [Header("스테이지 기본 정보")]
    [SerializeField] private string _stageId;               // 세이브에서도 사용하므로 출시 후 변경하지 않는다.
    [SerializeField] private string _nameKey;               // 기존 CLocale에서 사용할 번역 키
    [SerializeField] private string _descriptionKey;

    // 번역 키를 찾지 못했을 때 표시할 기본 문구.
    [SerializeField] private string _fallbackName = "반사 블록";
    [SerializeField, TextArea] private string _fallbackDescription = "중앙 블록에서 컵이 튕겨요.";

    [Header("스테이지 이미지")]
    [SerializeField] private Sprite _icon;
    [SerializeField] private Sprite _preview;

    [Header("클리어 조건")]
    [SerializeField, Min(1)] private int _requiredServings = 10;        // 정상 서빙/명세서 기본값(10잔)

    [Header("선행 스테이지")]
    [SerializeField] private List<string> _requiredStageIds = new();    // 첫 스테이지 → 비워둠. / 후속 스테이지 → 선행 스테이지 ID 넣음

    [Header("기믹 배치")]
    [SerializeField] private List<TrickCafePlacement> _placements = new();

    [Header("구현 완료 여부")]
    [SerializeField] private bool _isReady;         // 개발이 완료된 스테이지만 선택할 수 있도록 합니다.

    public string StageId => _stageId;
    public string NameKey => _nameKey;
    public string DescriptionKey => _descriptionKey;
    public string FallbackName => _fallbackName;
    public string FallbackDescription => _fallbackDescription;

    public Sprite Icon => _icon;
    public Sprite Preview => _preview;

    public int RequiredServings => _requiredServings;
    public bool IsReady => _isReady;

    // 외부 스크립트에 읽기용 목록을 제공합니다.
    public IReadOnlyList<string> RequiredStageIds => _requiredStageIds;

    public IReadOnlyList<TrickCafePlacement> Placements => _placements;
}