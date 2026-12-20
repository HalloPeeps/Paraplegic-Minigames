using UnityEngine;


[CreateAssetMenu(menuName = "Paraplegic/Card", fileName = "NewCard")]
public class CardData : ScriptableObject
{
    [SerializeField] CardKind kind;
    [SerializeField] string displayName = "New Card";
    [TextArea(2, 6)]
    [SerializeField] string description = "";
    [Tooltip("The finished card, with the name and text drawn in. One sprite per animation frame (your 6 hand-drawn frames, each 500 x 700). Leave empty to get a plain placeholder card with typed text.")]
    [SerializeField] Sprite[] faceFrames;
    [Min(1)]
    [SerializeField] int copiesInDeck = GameRules.CopiesPerCard;
    [Tooltip("Restriction cards only: the status-effect prefab that gets switched on during the minigame. Filled in later.")]
    [SerializeField] GameObject effectPrefab;

    public CardKind Kind => kind;
    public int Id => (int)kind;
    public string DisplayName => displayName;
    public string Description => description;
    public Sprite[] FaceFrames => faceFrames;
    public bool HasFaceArt => faceFrames != null && faceFrames.Length > 0;
    public int CopiesInDeck => copiesInDeck;
    public GameObject EffectPrefab => effectPrefab;

    public CardCategory Category => CardKinds.CategoryOf(kind);
    public bool IsRestriction => Category == CardCategory.Restriction;
    public bool IsStrategic => Category == CardCategory.Strategic;

#if UNITY_EDITOR
    public void EditorInit(CardKind newKind, string newName, string newDescription)
    {
        kind = newKind;
        displayName = newName;
        description = newDescription;
        copiesInDeck = GameRules.CopiesPerCard;
    }
#endif
}