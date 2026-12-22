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

    [Tooltip("Вероятность запрещённого товара на одного посетителя: 0.25 = 25%.")]
    [Range(0f, 1f)]
    [SerializeField] private float bannedDeviceChance = 1f / 3f;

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
                if (item != null && !string.IsNullOrWhiteSpace(item.ModelName))
                    validItems.Add(item);
            }
        }

        if (validItems.Count == 0)
        {
            Debug.LogError("ClientGenerator: нужны пресеты с названием модели.", this);
            return false;
        }

        ItemPreset preset = validItems[Random.Range(0, validItems.Count)];
        ImplantStatus status = RollStatus();
        string serialNumber = NewSerial();
        string modelName = preset.ModelName.Trim();

        int offeredPrice = Mathf.RoundToInt(
            preset.BasePrice * Random.Range(0.6f, 0.9f)
        );

        bool isStolen = status == ImplantStatus.Stolen;
        bool hasSuspiciousStory = isStolen && Random.Range(0, 2) == 0;
        bool showInStolenLog = isStolen && !hasSuspiciousStory;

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
            story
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

        return true;
    }

    private ImplantStatus RollStatus()
    {
        float chance = Mathf.Clamp01(bannedDeviceChance);
        if (chance >= 1f || (chance > 0f && Random.value < chance))
            return ImplantStatus.Banned;

        // Остальные устройства поровну делятся между обычными и крадеными.
        return Random.Range(0, 2) == 0 ? ImplantStatus.Safe : ImplantStatus.Stolen;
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