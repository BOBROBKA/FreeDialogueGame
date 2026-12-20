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

    public bool GenerateClient()
    {
        if (clientPrefab == null || spawnPoint == null ||
            storyDatabase == null || itemMonitor == null)
        {
            Debug.LogError("ClientGenerator: заполни ссылки в Inspector.", this);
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
        ImplantStatus status = (ImplantStatus)Random.Range(0, 3);
        string serialNumber = NewSerial();
        string modelName = preset.ModelName.Trim();

        int offeredPrice = Mathf.RoundToInt(
            preset.BasePrice * Random.Range(0.6f, 0.9f)
        );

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
            storyDatabase.GetRandomStory()
        );

        List<string> stolenIds = BuildStolenLog(serialNumber, status);
        List<string> bannedModels = BuildBannedList(validItems, modelName, status);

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

    private List<string> BuildStolenLog(string currentId, ImplantStatus status)
    {
        int count = Mathf.Clamp(stolenLogCount, 1, 200);
        var logs = new List<string>(count);

        // Текущий номер попадает в ленту только при статусе Stolen.
        var used = new HashSet<string> { currentId };
        if (status == ImplantStatus.Stolen)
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