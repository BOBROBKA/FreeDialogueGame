using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Random = UnityEngine.Random;

public class DialogueManager : MonoBehaviour, IService
{
    public TMP_InputField InputField;
    public DialogueText text;

    [SerializeField] private TextAsset repliesJson;
    [SerializeField] private PurchaseController purchaseController;

    private LLMClassifier classifier;
    private ShopClient currentClient;
    private int requestVersion;

    private readonly Dictionary<string, string[]> replies =
        new Dictionary<string, string[]>(StringComparer.Ordinal);

    [Serializable]
    private class ReplyFile
    {
        public ReplyGroup[] actions;
    }

    [Serializable]
    private class ReplyGroup
    {
        public string action;
        public string[] lines;
    }

    public void Init()
    {
        classifier = ServiceLocator.Instance.Get<LLMClassifier>();
        LoadReplies();
    }

    public void SetClient(ShopClient client)
    {
        currentClient = client;
        requestVersion++;
    }

    public void RecieveMessageFromInputField()
    {
        if (InputField == null)
        {
            Debug.LogError("DialogueManager: назначь InputField.", this);
            return;
        }

        ProcessMessage(InputField.text);
    }

    public void ProcessMessage(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;

        if (classifier == null || text == null)
        {
            Debug.LogError(
                "DialogueManager: не назначен вывод текста или не готов классификатор.",
                this
            );
            return;
        }

        ShopClient client = currentClient;
        if (client == null || client.Item == null)
            return;

        int version = ++requestVersion;

        classifier.ClassifyMessage(message, result =>
        {
            if (version != requestVersion || client == null || client != currentClient)
                return;

            ProcessAction(result, client);
        });
    }

    private void ProcessAction(LLMClassifier.ClassificationResult result, ShopClient client)
    {
        if (result == null || string.IsNullOrWhiteSpace(result.action))
            return;

        bool isBuy = result.action == ClassificationActions.Buy();
        bool isLeave = result.action == ClassificationActions.Leave();

        if (isBuy || isLeave)
        {
            if (purchaseController == null)
            {
                Debug.LogError("DialogueManager: назначь Purchase Controller.", this);
                return;
            }

            string error;
            bool accepted = isBuy
                ? purchaseController.TryPurchase(client, out error)
                : purchaseController.TryDismiss(client, out error);

            if (!accepted)
            {
                text.ShowText(error);
                return;
            }
        }

        if (!replies.TryGetValue(result.action, out string[] lines) &&
            !replies.TryGetValue(ClassificationActions.Nonsens(), out lines))
        {
            Debug.LogError("DialogueManager: нет подходящих реплик в JSON.", this);
            return;
        }

        string story = string.IsNullOrWhiteSpace(client.Story)
            ? "Не хочу об этом говорить."
            : client.Story;

        string line = lines[Random.Range(0, lines.Length)];
        text.ShowText(line
            .Replace("{price}", client.Item.OfferedPrice.ToString())
            .Replace("{model}", client.Item.Preset.ModelName)
            .Replace("{story}", story));
    }

    private void LoadReplies()
    {
        replies.Clear();

        if (repliesJson == null)
        {
            Debug.LogError("DialogueManager: назначь Replies Json.", this);
            return;
        }

        try
        {
            ReplyFile file = JsonUtility.FromJson<ReplyFile>(repliesJson.text);
            if (file == null || file.actions == null)
            {
                Debug.LogError("DialogueManager: в JSON нужен массив actions.", this);
                return;
            }

            var validActions = new HashSet<string>(ClassificationActions.GetValidActions());

            foreach (ReplyGroup group in file.actions)
            {
                if (group == null || string.IsNullOrWhiteSpace(group.action) ||
                    !validActions.Contains(group.action) || group.lines == null)
                    continue;

                var lines = new List<string>();
                foreach (string line in group.lines)
                {
                    if (!string.IsNullOrWhiteSpace(line))
                        lines.Add(line);
                }

                if (lines.Count > 0)
                    replies[group.action] = lines.ToArray();
            }

            foreach (string action in validActions)
            {
                if (!replies.ContainsKey(action))
                    Debug.LogWarning($"DialogueManager: нет реплик для {action}.", this);
            }
        }
        catch (ArgumentException error)
        {
            Debug.LogError($"DialogueManager: ошибка JSON: {error.Message}", this);
        }
    }
}