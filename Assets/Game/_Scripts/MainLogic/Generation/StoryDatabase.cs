using System;
using UnityEngine;
using Random = UnityEngine.Random;

public class StoryDatabase : MonoBehaviour
{
    [SerializeField] private TextAsset storiesJson;

    [Serializable]
    private sealed class StoryFile
    {
        public string[] normalStories;
        public string[] inconsistentStories;
    }

    [NonSerialized] private StoryFile cachedStories;

    private void OnValidate()
    {
        cachedStories = null;
    }

    public string GetRandomStory(float suspiciousChance = 0f)
    {
        return TryGetRandomStory(suspiciousChance, out string story)
            ? story
            : string.Empty;
    }

    public bool TryGetRandomStory(float suspiciousChance, out string story)
    {
        story = null;
        if (!TryLoad())
            return false;

        float chance = Mathf.Clamp01(suspiciousChance);
        bool suspicious = chance >= 1f || (chance > 0f && Random.value < chance);
        string[] pool = suspicious
            ? cachedStories.inconsistentStories
            : cachedStories.normalStories;

        story = pool[Random.Range(0, pool.Length)];
        return true;
    }

    private bool TryLoad()
    {
        if (cachedStories != null)
            return true;

        if (storiesJson == null || string.IsNullOrWhiteSpace(storiesJson.text))
        {
            Debug.LogError("StoryDatabase: назначь непустой stories.json в поле Stories Json.", this);
            return false;
        }

        StoryFile data;
        try
        {
            data = JsonUtility.FromJson<StoryFile>(storiesJson.text);
        }
        catch (ArgumentException exception)
        {
            Debug.LogError($"StoryDatabase: ошибка в {storiesJson.name}: {exception.Message}", this);
            return false;
        }

        if (data == null || !ValidPool(data.normalStories) || !ValidPool(data.inconsistentStories))
        {
            Debug.LogError("StoryDatabase: нужны два непустых массива без пустых строк: normalStories и inconsistentStories.", this);
            return false;
        }

        cachedStories = data;
        return true;
    }

    private static bool ValidPool(string[] pool)
    {
        if (pool == null || pool.Length == 0)
            return false;

        foreach (string story in pool)
        {
            if (string.IsNullOrWhiteSpace(story))
                return false;
        }

        return true;
    }
}
