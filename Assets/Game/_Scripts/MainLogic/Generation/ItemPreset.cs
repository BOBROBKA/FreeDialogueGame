using UnityEngine;


[CreateAssetMenu(
    fileName = "New Item Preset",
    menuName = "Game/Items/Item Preset"
)]
public class ItemPreset : ScriptableObject
{
    [Header("Visual")]
    [SerializeField] private Sprite icon;

    [Header("Model")]
    [SerializeField] private string modelName;

    [Header("Economy")]
    [SerializeField] private int basePrice;

    public Sprite Icon => icon;
    public string ModelName => modelName;
    public int BasePrice => basePrice;
}
