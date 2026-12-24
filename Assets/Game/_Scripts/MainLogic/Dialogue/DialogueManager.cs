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
    private bool requestInFlight;
    private bool arrivalPending;
    private bool initialized;

    // Эти ключи управляются игровым кодом, а не классификатором.
    private const string Arrival = "arrival";
    private const string BargainPrompt = "bargain_prompt";
    private const string BargainRejected = "bargain_rejected";
    private const string BargainSuccess = "bargain_success";
    private const string BargainFailure = "bargain_failure";
    private const string BargainLocked = "bargain_locked";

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
        initialized = true;
        TryShowArrival();
    }

    public void SetClient(ShopClient client)
    {
        currentClient = client;
        requestVersion++;
        requestInFlight = false;
        arrivalPending = client != null;
        TryShowArrival();
    }

    private void Update()
    {
        // Следующего NPC создают за закрытыми жалюзи. Реплика должна дождаться открытия.
        if (arrivalPending)
            TryShowArrival();
    }

    private bool CanSpeak()
    {
        return !SceneFlow.BlocksGameplay && text != null && !text.IsBlockedByShutters &&
            (purchaseController == null || !purchaseController.IsVisitBusy);
    }

    private void TryShowArrival()
    {
        if (!initialized || !arrivalPending || !CanSpeak() ||
            currentClient == null || currentClient.Item == null)
            return;

        arrivalPending = false;
        ShowReply(Arrival, currentClient);
    }

    // Сохраняем прежнее имя метода для ссылок из Inspector.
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
        if (string.IsNullOrWhiteSpace(message) || !initialized ||
            !CanSpeak() || requestInFlight)
            return;

        ShopClient client = currentClient;
        if (client == null || client.Item == null)
            return;

        TryShowArrival();

        // Во время мини-игры любая реплика без цифр завершает торг.
        if (client.BargainState == BargainPhase.Active &&
            !LLMClassifier.ContainsDigit(message))
        {
            FailBargain(client);
            return;
        }

        // Однозначные короткие подтверждения не отправляем в LLM.
        // Активный торг по-прежнему требует числового предложения.
        string normalized = message.Trim().ToLowerInvariant()
            .TrimEnd('.', '!', '?', '…')
            .Trim();

        if (normalized == "ок" ||
            normalized == "окей" ||
            normalized == "ok" ||
            normalized == "okay" ||
            normalized == "да" ||
            normalized == "ага" ||
            normalized == "угу" ||
            normalized == "хорошо" ||
            normalized == "согласен" ||
            normalized == "согласна")
        {
            ProcessAction(
                new LLMClassifier.ClassificationResult
                {
                    action = ClassificationActions.Agree(),
                    price = 0
                },
                client
            );
            return;
        }

        // Даже без запущенного сервера чистое число означает offer.
        if (LLMClassifier.TryDirectOffer(message, out var direct))
        {
            ProcessAction(direct, client);
            return;
        }

        if (classifier == null)
        {
            Debug.LogError("DialogueManager: классификатор не готов.", this);
            return;
        }

        int version = ++requestVersion;
        requestInFlight = true;

        classifier.ClassifyMessage(message, result =>
        {
            if (version != requestVersion || client == null || client != currentClient)
                return;

            requestInFlight = false;

            if (!CanSpeak())
                return;

            if (result == null)
            {
                // Ошибка сервера не отнимает попытку игрока.
                text.ShowText("Связь прервалась. Попробуй ещё раз.");
                return;
            }

            ProcessAction(result, client);
        });
    }

    private void ProcessAction(LLMClassifier.ClassificationResult result, ShopClient client)
    {
        if (result == null || string.IsNullOrWhiteSpace(result.action))
            return;

        string action = result.action;

        // Active: только распознанное предложение с корректной суммой.
        // Любой другой intent завершает торг и НЕ исполняется как buy/leave.
        if (client.BargainState == BargainPhase.Active)
        {
            if (action != ClassificationActions.Offer() || result.price <= 0)
            {
                FailBargain(client);
                return;
            }

            BargainOfferResult outcome = client.SubmitOffer(result.price);
            switch (outcome)
            {
                case BargainOfferResult.Accepted:
                    ShowReply(BargainSuccess, client, result.price);
                    break;
                case BargainOfferResult.Rejected:
                    ShowReply(BargainRejected, client, result.price);
                    break;
                case BargainOfferResult.Failed:
                    ShowReply(BargainFailure, client, result.price);
                    break;
            }

            return;
        }

        // Вне мини-игры и bargain, и offer задают вопрос о начале торга.
        if (action == ClassificationActions.Bargain() ||
            action == ClassificationActions.Offer())
        {
            if (client.RequestBargain())
                ShowReply(ClassificationActions.Bargain(), client);
            else
                ShowReply(BargainLocked, client);

            return;
        }

        if (action == ClassificationActions.Agree() &&
            client.ConfirmBargain())
        {
            ShowReply(BargainPrompt, client);
            return;
        }

        // Если человек не согласился, приглашение не должно висеть вечно.
        client.CancelBargainInvitation();

        bool isBuy = action == ClassificationActions.Buy();
        bool isLeave = action == ClassificationActions.Leave();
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

            // Успешная покупка и отказ завершают визит без реплики.
            return;
        }

        ShowReply(action, client);
    }

    private void FailBargain(ShopClient client)
    {
        client.CloseBargain();
        ShowReply(BargainFailure, client);
    }

    private void ShowReply(string key, ShopClient client, int proposedPrice = 0)
    {
        if (client == null || client.Item == null || text == null)
            return;

        if (!replies.TryGetValue(key, out string[] lines) &&
            !replies.TryGetValue(ClassificationActions.Nonsens(), out lines))
        {
            Debug.LogError($"DialogueManager: нет реплик в JSON для {key}.", this);
            return;
        }

        string story = string.IsNullOrWhiteSpace(client.Story)
            ? "Не хочу об этом говорить."
            : client.Story;

        string line = lines[Random.Range(0, lines.Length)];
        text.ShowText(line
            .Replace("{price}", client.Item.OfferedPrice.ToString())
            .Replace("{model}", client.Item.Preset.ModelName)
            .Replace("{story}", story)
            .Replace("{offer}", proposedPrice.ToString())
            .Replace("{attempts}", client.BargainAttemptsLeft.ToString()));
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
            if (file?.actions == null)
            {
                Debug.LogError("DialogueManager: в JSON нужен массив actions.", this);
                return;
            }

            // Разрешаем как ответы на классифицированные действия, так и игровые ключи.
            var validKeys = new HashSet<string>(ClassificationActions.GetValidActions())
            {
                Arrival, BargainPrompt, BargainRejected,
                BargainSuccess, BargainFailure, BargainLocked
            };

            foreach (ReplyGroup group in file.actions)
            {
                if (group == null || string.IsNullOrWhiteSpace(group.action) ||
                    !validKeys.Contains(group.action) || group.lines == null)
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

            foreach (string action in validKeys)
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