using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

public class TabletRegistry : MonoBehaviour
{
    [Header("Тексты планшета")]
    [SerializeField] private TextMeshProUGUI stolenLogText;
    [SerializeField] private TextMeshProUGUI bannedModelsText;

    [Header("Лента")]
    [Min(0f)]
    [SerializeField] private float scrollSpeed = 35f;

    private RectTransform viewport;
    private string logBlock;
    private float viewportHeight;
    private float cycleHeight;
    private float offset;

    public void SetLists(
        IReadOnlyList<string> stolenIds,
        IReadOnlyList<string> bannedModels)
    {
        if (stolenLogText == null || bannedModelsText == null)
        {
            Debug.LogError("TabletRegistry: назначь оба текста в Inspector.", this);
            return;
        }

        bannedModelsText.text = bannedModels != null && bannedModels.Count > 0
            ? string.Join("\n", bannedModels)
            : "Нет записей";

        viewport = stolenLogText.rectTransform.parent as RectTransform;
        if (viewport == null)
        {
            Debug.LogError("StolenLog должен быть внутри StolenViewport.", this);
            return;
        }

        logBlock = stolenIds != null ? string.Join("\n", stolenIds) : "";
        offset = 0f;
        RebuildLog();
    }

    private void RebuildLog()
    {
        viewportHeight = viewport.rect.height;
        cycleHeight = 0f;

        if (string.IsNullOrWhiteSpace(logBlock))
        {
            stolenLogText.text = "Нет записей";
            SetY(0f);
            return;
        }

        // Разница высот учитывает обычный межстрочный шаг на стыке.
        float oneBlockHeight = stolenLogText.GetPreferredValues(logBlock).y;
        string twoBlocks = logBlock + "\n" + logBlock;
        cycleHeight = stolenLogText.GetPreferredValues(twoBlocks).y - oneBlockHeight;

        if (cycleHeight <= 0f)
        {
            stolenLogText.text = logBlock;
            SetY(0f);
            return;
        }

        // Заполняем видимую область даже в конце оборота.
        int copies = Mathf.CeilToInt(viewportHeight / cycleHeight) + 2;
        var buffer = new StringBuilder();

        for (int i = 0; i < copies; i++)
        {
            if (i > 0)
                buffer.Append('\n');

            buffer.Append(logBlock);
        }

        string text = buffer.ToString();
        stolenLogText.text = text;
        stolenLogText.rectTransform.SetSizeWithCurrentAnchors(
            RectTransform.Axis.Vertical,
            Mathf.Ceil(stolenLogText.GetPreferredValues(text).y)
        );

        offset = Mathf.Repeat(offset, cycleHeight);
        SetY(offset);
    }

    private void Update()
    {
        if (viewport == null)
            return;

        if (!Mathf.Approximately(viewport.rect.height, viewportHeight))
            RebuildLog();

        if (cycleHeight <= 0f)
            return;

        offset = Mathf.Repeat(
            offset + scrollSpeed * Time.deltaTime,
            cycleHeight
        );

        SetY(offset);
    }

    private void SetY(float y)
    {
        RectTransform rect = stolenLogText.rectTransform;
        Vector2 position = rect.anchoredPosition;
        position.y = y;
        rect.anchoredPosition = position;
    }
}