using UnityEngine;
 

[CreateAssetMenu(menuName = "Paraplegic/Minigame", fileName = "NewMinigame")]
public class MinigameData : ScriptableObject
{
    [SerializeField] string displayName = "New Minigame";
    [TextArea(2, 5)] [SerializeField] string rules = "";
    [TextArea(2, 5)] [SerializeField] string howToPlay = "";
    [TextArea(2, 5)] [SerializeField] string howToWin = "";
    [Tooltip("The panel prefab. Its root must have a component that inherits MinigameBase.")]
    [SerializeField] MinigameBase panelPrefab;
 
    public string DisplayName => displayName;
    public string Rules => rules;
    public string HowToPlay => howToPlay;
    public string HowToWin => howToWin;
    public MinigameBase PanelPrefab => panelPrefab;
}