using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class ItemMonitor : MonoBehaviour
{
    [SerializeField] private SpriteRenderer iconRenderer;
    [SerializeField] private TMP_Text idText;
    [SerializeField] private TMP_Text modelText;

    [Header("Tablet")]
    [SerializeField] private TabletRegistry tabletRegistry;
    [SerializeField] private TMP_Text logIndexText;

    private int lastIndex = -1;

    private void LateUpdate()
    {
        if (tabletRegistry == null || logIndexText == null)
            return;

        int index = tabletRegistry.TopVisibleIndex;

        if (index == lastIndex)
            return;

        lastIndex = index;
        logIndexText.text = index > 0 ? index.ToString() : "";
    }

    public void ShowItem(Sprite sprite, string id, string model)
    {
        if (iconRenderer == null || idText == null || modelText == null)
        {
            Debug.LogError(
                "ItemMonitor: назначь иконку и оба текста.",
                this
            );
            return;
        }

        iconRenderer.sprite = sprite;
        iconRenderer.gameObject.SetActive(true);
        idText.text = $"ID: {id}";
        modelText.text = $"Модель:\n{model}";
    }

    public void ShowItem(
        Sprite sprite, string id, string model,
        IReadOnlyList<string> stolenIds,
        IReadOnlyList<string> bannedModels)
    {
        ShowItem(sprite, id, model);

        if (tabletRegistry == null)
        {
            Debug.LogError(
                "ItemMonitor: назначь Tablet Registry.",
                this
            );
            return;
        }

        tabletRegistry.SetLists(stolenIds, bannedModels);
        lastIndex = -1;
    }
}