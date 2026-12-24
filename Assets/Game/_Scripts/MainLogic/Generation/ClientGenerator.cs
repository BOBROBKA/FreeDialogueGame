using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using Random = UnityEngine.Random;

public class ClientGenerator : MonoBehaviour
{
    [Header("Generation")]
    [SerializeField] private GameObject clientPrefab;
    [SerializeField] private Transform spawnPoint;

    [Header("Devices")]
    [FormerlySerializedAs("implants")]
    [SerializeField] private ItemPreset[] items;

    [Header("Adaptive status random")]
    [Tooltip("Шанс обычного клиента после обычного клиента и в начале игры. 0.25 = 25%.")]
    [Range(0f, 1f)]
    [SerializeField] private float baseSafeChance = 0.25f;

    [Tooltip("Прибавка к шансу Safe после каждого преступника подряд. 0.15 = 15 процентных пунктов.")]
    [Range(0f, 1f)]
    [SerializeField] private float safeChanceIncrease = 0.15f;

    [Tooltip("Жёсткий предел преступников подряд. 0 отключает предел.")]
    [Min(0)]
    [SerializeField] private int maxConsecutiveIllegal = 3;

    [Tooltip("Относительный вес запрещённого товара среди преступников, а не процент от всех клиентов.")]
    [FormerlySerializedAs("bannedDeviceChance")]
    [Range(0f, 1f)]
    [SerializeField] private float bannedWeight = 1f / 3f;

    [Tooltip("Относительный вес краденого товара с ID в логе среди преступников.")]
    [FormerlySerializedAs("stolenInLogChance")]
    [Range(0f, 1f)]
    [SerializeField] private float stolenLogWeight = 0.1f;

    [Tooltip("Относительный вес краденого товара с подозрительной историей среди преступников.")]
    [FormerlySerializedAs("stolenByStoryChance")]
    [Range(0f, 1f)]
    [SerializeField] private float stolenStoryWeight = 0.1f;

    [SerializeField] private bool logStatusRolls = false;
    private int consecutiveIllegal;

    [Header("Price and bargaining")]
    [Tooltip("Множитель рыночной цены. 0.75 = 75%, 1.4 = 140% рынка.")]
    [Min(0.01f)] [SerializeField] private float minPriceMultiplier = 0.75f;
    [Min(0.01f)] [SerializeField] private float maxPriceMultiplier = 1.4f;

    [Tooltip("Минимальная и максимальная допустимая скидка от предложенной цены, в процентах.")]
    [Range(0, 99)] [SerializeField] private int minDiscountPercent = 20;
    [Range(0, 99)] [SerializeField] private int maxDiscountPercent = 40;

    [Tooltip("При таком завышении цены относительно рынка достигается максимальный шанс максимальной скидки. 0.4 = на 40% выше рынка.")]
    [Min(0.01f)] [SerializeField] private float markupForMaxDiscountChance = 0.4f;
    [Range(0f, 1f)] [SerializeField] private float maxDiscountChance = 0.9f;

    [Range(1, 3)] [SerializeField] private int minBargainAttempts = 1;
    [Range(1, 3)] [SerializeField] private int maxBargainAttempts = 3;

    [Header("Stories")]
    [SerializeField] private StoryDatabase storyDatabase;

    [Header("Monitor")]
    [SerializeField] private ItemMonitor itemMonitor;
    [SerializeField] private DialogueManager dialogueManager;

    [Header("Tablet lists")]
    [Range(1, 200)]
    [SerializeField] private int stolenLogCount = 50;

    [Range(1, 3)]
    [SerializeField] private int bannedModelCount = 3;

    public ShopClient CurrentClient { get; private set; }

    private void Start()
    {
        GenerateClient();
    }

    [ContextMenu("Test Generate Client")]
    private void TestGenerateClient()
    {
        if (!Application.isPlaying)
            return;

        Debug.Log($"GenerateClient: {GenerateClient()}");
    }

    public bool GenerateClient()
    {
        var missing = new List<string>();
        if (clientPrefab == null) missing.Add("Client Prefab");
        if (spawnPoint == null) missing.Add("Spawn Point");
        if (storyDatabase == null) missing.Add("Story Database");
        if (itemMonitor == null) missing.Add("Item Monitor");
        if (missing.Count > 0)
        {
            Debug.LogError($"ClientGenerator: не назначено: {string.Join(", ", missing)}", this);
            return false;
        }

        var validItems = new List<ItemPreset>();
        if (items != null)
        {
            foreach (ItemPreset item in items)
            {
                if (item != null && item.BasePrice > 0 && !string.IsNullOrWhiteSpace(item.ModelName))
                    validItems.Add(item);
            }
        }

        if (validItems.Count == 0)
        {
            Debug.LogError("ClientGenerator: нужны пресеты с названием модели и положительной рыночной ценой.", this);
            return false;
        }

        ItemPreset preset = validItems[Random.Range(0, validItems.Count)];
        ImplantStatus status = RollStatus(
            out bool showInStolenLog,
            out bool hasSuspiciousStory,
            out float usedSafeChance
        );
        string serialNumber = NewSerial();
        string modelName = preset.ModelName.Trim();

        float lowMultiplier = Mathf.Max(0.01f, Mathf.Min(minPriceMultiplier, maxPriceMultiplier));
        float highMultiplier = Mathf.Max(lowMultiplier, Mathf.Max(minPriceMultiplier, maxPriceMultiplier));
        int offeredPrice = Mathf.Max(1, Mathf.RoundToInt(
            preset.BasePrice * Random.Range(lowMultiplier, highMultiplier)
        ));

        int minAttempts = Mathf.Clamp(Mathf.Min(minBargainAttempts, maxBargainAttempts), 1, 3);
        int maxAttempts = Mathf.Clamp(Mathf.Max(minBargainAttempts, maxBargainAttempts), 1, 3);
        int attempts = Random.Range(minAttempts, maxAttempts + 1);
        int discountPercent = RollDiscountPercent(preset.BasePrice, offeredPrice);

        // Округляем вверх: цена не должна быть ниже принятого порога.
        int minimumPrice = (int)System.Math.Max(1L,
            ((long)offeredPrice * (100 - discountPercent) + 99L) / 100L);

        if (!storyDatabase.TryGetRandomStory(hasSuspiciousStory ? 1f : 0f, out string story))
            return false;

        GameObject clientObject = Instantiate(
            clientPrefab, spawnPoint.position, spawnPoint.rotation
        );

        if (!clientObject.TryGetComponent<ShopClient>(out var client))
        {
            Debug.LogError("На префабе клиента нет ShopClient.", clientObject);
            Destroy(clientObject);
            return false;
        }

        client.Initialize(
            preset, status, serialNumber, offeredPrice,
            story, attempts, minimumPrice
        );

        List<string> stolenIds = BuildStolenLog(serialNumber, showInStolenLog);
        List<string> bannedModels = BuildBannedList(validItems, modelName, status);

        var appearance = clientObject.GetComponentInChildren<ClientAppearanceGenerator>(true);
        if (appearance != null)
            appearance.GenerateAppearance();
        else
            Debug.LogWarning("На префабе клиента нет ClientAppearanceGenerator.", clientObject);

        ShopClient previousClient = CurrentClient;
        CurrentClient = client;

        if (previousClient != null)
        {
            previousClient.gameObject.SetActive(false);
            Destroy(previousClient.gameObject);
        }

        if (dialogueManager != null)
            dialogueManager.SetClient(client);

        itemMonitor.ShowItem(
            preset.Icon, serialNumber, modelName, stolenIds, bannedModels
        );

        // Обновляем серию только после успешной генерации. Поэтому следующему
        // клиенту соответствует результат предыдущего завершённого визита.
        consecutiveIllegal = status == ImplantStatus.Safe
            ? 0
            : Mathf.Min(consecutiveIllegal, int.MaxValue - 1) + 1;

        if (logStatusRolls)
            Debug.Log($"ClientGenerator: Safe chance {usedSafeChance:P0}; " +
                $"status {status}; log {showInStolenLog}; story {hasSuspiciousStory}; " +
                $"illegal streak {consecutiveIllegal}", this);

        return true;
    }

    private int RollDiscountPercent(int marketPrice, int offeredPrice)
    {
        int low = Mathf.Clamp(Mathf.Min(minDiscountPercent, maxDiscountPercent), 0, 99);
        int high = Mathf.Clamp(Mathf.Max(minDiscountPercent, maxDiscountPercent), 0, 99);
        if (low == high)
            return low;

        // При цене не выше рынка все целые скидки равновероятны.
        float baseChance = 1f / (high - low + 1);
        float markup = Mathf.Max(0f, (float)offeredPrice / marketPrice - 1f);
        float t = Mathf.Clamp01(markup / Mathf.Max(0.01f, markupForMaxDiscountChance));
        float chance = Mathf.Lerp(baseChance, Mathf.Max(baseChance, Mathf.Clamp01(maxDiscountChance)), t);

        // Для цены на 40% выше рынка по умолчанию: ровно 90% шанса на 40% скидку.
        if (chance >= 1f || Random.value < chance)
            return high;

        return Random.Range(low, high); // верхняя граница исключена
    }

    private ImplantStatus RollStatus(
        out bool showInStolenLog, out bool hasSuspiciousStory,
        out float usedSafeChance)
    {
        showInStolenLog = false;
        hasSuspiciousStory = false;

        float banned = Mathf.Clamp01(bannedWeight);
        float stolenLog = Mathf.Clamp01(stolenLogWeight);
        float stolenStory = Mathf.Clamp01(stolenStoryWeight);
        float total = banned + stolenLog + stolenStory;

        usedSafeChance = Mathf.Clamp01(
            Mathf.Clamp01(baseSafeChance) +
            consecutiveIllegal * Mathf.Clamp01(safeChanceIncrease)
        );

        // Не допускаем длинных серий и обеспечиваем Safe при нулевых
        // весах всех незаконных типов.
        if (total <= 0f ||
            (maxConsecutiveIllegal > 0 &&
             consecutiveIllegal >= maxConsecutiveIllegal))
        {
            usedSafeChance = 1f;
        }

        // Сначала независимо решаем, будет ли клиент обычным.
        // Веса преступников никак не могут отменить этот шанс.
        if (usedSafeChance >= 1f ||
            Roll01() < usedSafeChance)
        {
            return ImplantStatus.Safe;
        }

        // Только если выбран преступник, выбираем один из трёх типов.
        float roll = Roll01() * total;

        if (roll < banned)
            return ImplantStatus.Banned;

        if (roll < banned + stolenLog)
        {
            showInStolenLog = true;
            return ImplantStatus.Stolen;
        }

        if (stolenStory > 0f)
        {
            hasSuspiciousStory = true;
            return ImplantStatus.Stolen;
        }

        // Защита от крайне редкого округления float на верхней границе.
        if (stolenLog > 0f)
        {
            showInStolenLog = true;
            return ImplantStatus.Stolen;
        }

        return ImplantStatus.Banned;
    }

    private static float Roll01()
    {
        // Random.Range(int, int) не включает верхнюю границу.
        return Random.Range(0, 1000000) / 1000000f;
    }

    private List<string> BuildStolenLog(string currentId, bool showCurrentId)
    {
        int count = Mathf.Clamp(stolenLogCount, 1, 200);
        var logs = new List<string>(count);

        // Случайные номера никогда не должны совпасть с номером устройства.
        var used = new HashSet<string> { currentId };
        if (showCurrentId)
            logs.Add(currentId);

        while (logs.Count < count)
        {
            string fakeId = NewSerial();
            if (used.Add(fakeId))
                logs.Add(fakeId);
        }

        Shuffle(logs);
        Debug.Log($"В ленте {logs.Count} ID. Последний: {logs[logs.Count - 1]}");
        return logs;
    }

    private List<string> BuildBannedList(
        List<ItemPreset> catalog, string currentModel, ImplantStatus status)
    {
        int count = Mathf.Clamp(bannedModelCount, 1, 3);
        var results = new List<string>(count);
        var candidates = new List<string>();
        var seen = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase)
        {
            currentModel
        };

        if (status == ImplantStatus.Banned)
            results.Add(currentModel);

        foreach (ItemPreset preset in catalog)
        {
            string model = preset.ModelName.Trim();
            if (seen.Add(model))
                candidates.Add(model);
        }

        Shuffle(candidates);
        for (int i = 0; i < candidates.Count && results.Count < count; i++)
            results.Add(candidates[i]);

        Shuffle(results);
        return results;
    }

    private static string NewSerial()
    {
        return $"DV-{Random.Range(100000, 1000000)}";
    }

    private static void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            T temp = list[i];
            list[i] = list[j];
            list[j] = temp;
        }
    }
}