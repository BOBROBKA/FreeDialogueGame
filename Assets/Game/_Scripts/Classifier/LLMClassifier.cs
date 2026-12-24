#if UNITY_EDITOR || !UNITY_STANDALONE_WIN
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;

public class LLMClassifier : MonoBehaviour, IService
{
    public TMP_InputField inputField;
    public TMP_Text resultText;

    private const string API_URL = "http://127.0.0.1:8080/v1/chat/completions";
    private ClassifierHealthManager healthManager;
    private readonly HashSet<UnityWebRequest> activeRequests = new HashSet<UnityWebRequest>();
    [Min(1)] [SerializeField] private int warmupRequestTimeout = 120;

    public bool InitializationFinished { get; private set; }
    public bool IsWarmingUp { get; private set; }
    public string InitializationError { get; private set; }
    public bool IsReady => InitializationFinished &&
        string.IsNullOrEmpty(InitializationError) &&
        healthManager != null && healthManager.IsReady;

    [Serializable]
    public class ClassificationResult
    {
        public string action;
        public int price;
    }

    [Serializable] private class ChatMessage
    {
        public string role;
        public string content;
    }

    [Serializable] private class ChatRequest
    {
        public ChatMessage[] messages;
        public float temperature;
        public int max_tokens;
        public bool stream;
        public bool cache_prompt;
        public ResponseFormat response_format;
    }

    [Serializable] private class ResponseFormat
    {
        public string type;
    }

    [Serializable] private class ChatResponse
    {
        public Choice[] choices;
    }

    [Serializable] private class Choice
    {
        public Message message;
    }

    [Serializable] private class Message
    {
        public string content;
    }

    // Допускает обычные числа и числа с разделителями тысяч: "1 200".
    private static readonly Regex PricePattern =
        new Regex(@"(?<![0-9\-−])(?:[0-9]{1,3}(?:[ \u00A0\u202F][0-9]{3})+|[0-9]+)(?![0-9])",
            RegexOptions.CultureInvariant);

    void IService.Init()
    {
        StopSession();
        InitializationFinished = false;
        healthManager = new ClassifierHealthManager();
        StartCoroutine(healthManager.Initialize(HandleServerInitialization));
    }

    private void HandleServerInitialization(bool success)
    {
        if (!success || healthManager == null)
        {
            FinishInitialization("Не удалось запустить языковую модель.");
            return;
        }

        // /health означает, что сервер готов принять запрос, но реальный
        // inference и обработка длинного system prompt ещё не выполнялись.
        IsWarmingUp = true;
        StartCoroutine(WarmupModel());
    }

    private IEnumerator WarmupModel()
    {
        const string warmupMessage = "Привет";
        float started = Time.realtimeSinceStartup;
        Debug.Log("LLM warm-up: first real chat completion...");
        UnityWebRequest request = CreateChatRequest(
            warmupMessage, Mathf.Max(1, warmupRequestTimeout));
        yield return request.SendWebRequest();

        bool success = request.result == UnityWebRequest.Result.Success;
        string error = success ? null : request.error;
        string response = request.downloadHandler.text;
        DisposeRequest(request);

        float elapsed = Time.realtimeSinceStartup - started;
        if (!success)
        {
            Debug.LogError($"LLM warm-up failed after {elapsed:F2}s: {error}");
            FinishInitialization("Не удалось прогреть модель.");
            yield break;
        }

        // Проверяем ответ классификатора, но не передаём его в игровой
        // DialogueManager. Прогрев не создаёт реплик и не меняет состояние NPC.
        if (ParseClassification(response, warmupMessage) == null)
        {
            FinishInitialization("Модель вернула некорректный ответ при прогреве.");
            yield break;
        }

        Debug.Log($"LLM warm-up complete: {elapsed:F2}s");
        FinishInitialization(null);
    }

    private void FinishInitialization(string error)
    {
        InitializationError = error;
        IsWarmingUp = false;
        InitializationFinished = true;
        if (error == null)
            Debug.Log("LLMClassifier initialized and warmed up successfully.");
        else
            Debug.LogError("LLMClassifier initialization failed: " + error);
    }

    public static bool ContainsDigit(string message)
    {
        if (string.IsNullOrEmpty(message))
            return false;

        foreach (char c in message)
            if (c >= '0' && c <= '9')
                return true;

        return false;
    }

    // Чистое целое число — предложение цены даже при выключенном LLM.
    public static bool TryDirectOffer(string message, out ClassificationResult result)
    {
        result = null;
        string value = message?.Trim();

        if (string.IsNullOrEmpty(value))
            return false;

        foreach (char c in value)
            if (c < '0' || c > '9')
                return false;

        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int price);

        result = new ClassificationResult
        {
            action = ClassificationActions.Offer(),
            price = price
        };
        return true;
    }

    public void Classify(string playerText, Action<ClassificationResult> onComplete)
    {
        if (TryDirectOffer(playerText, out ClassificationResult direct))
        {
            LogResult(direct);
            onComplete?.Invoke(direct);
            return;
        }

        if (string.IsNullOrWhiteSpace(playerText))
        {
            onComplete?.Invoke(new ClassificationResult
                { action = ClassificationActions.Nonsens(), price = 0 });
            return;
        }

        if (!IsReady || string.IsNullOrWhiteSpace(healthManager.SystemPrompt))
        {
            Debug.LogWarning("LLM server or system prompt is not ready.");
            onComplete?.Invoke(null);
            return;
        }

        StartCoroutine(SendRequest(playerText, onComplete));
    }

    // Один builder для прогрева и обычной игры: идентичный system prompt,
    // настройки sampler, JSON mode и cache_prompt; меняется лишь playerText.
    private UnityWebRequest CreateChatRequest(string playerText, int timeout)
    {
        var requestData = new ChatRequest
        {
            messages = new ChatMessage[]
            {
                new ChatMessage { role = "system", content = healthManager.SystemPrompt },
                new ChatMessage { role = "user", content = playerText }
            },
            temperature = 0f,
            max_tokens = 80,
            stream = false,
            cache_prompt = true,
            response_format = new ResponseFormat { type = "json_object" }
        };

        byte[] body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(requestData));
        var request = new UnityWebRequest(API_URL, "POST");
        request.uploadHandler = new UploadHandlerRaw(body);
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        request.timeout = timeout;
        activeRequests.Add(request);
        return request;
    }

    private void DisposeRequest(UnityWebRequest request)
    {
        if (activeRequests.Remove(request))
            request.Dispose();
    }

    private IEnumerator SendRequest(
        string playerText,
        Action<ClassificationResult> onComplete)
    {
        float started = Time.realtimeSinceStartup;
        var request = CreateChatRequest(playerText, 120);
        Debug.Log("Sending message to LLM...");
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError("LLM request failed: " + request.error);
            DisposeRequest(request);
            onComplete?.Invoke(null);
            yield break;
        }

        string responseText = request.downloadHandler.text;
        DisposeRequest(request);
        Debug.Log($"LLM request complete: {Time.realtimeSinceStartup - started:F2}s");
        Debug.Log("Raw LLM response: " + responseText);

        ClassificationResult result = ParseClassification(responseText, playerText);
        if (result != null)
            LogResult(result);

        // Callback вызывается и при обычной ошибке ответа.
        onComplete?.Invoke(result);
    }

    private static ClassificationResult ParseClassification(string responseText, string playerText)
    {
        try
        {
            ChatResponse response = JsonUtility.FromJson<ChatResponse>(responseText);
            if (response?.choices == null || response.choices.Length == 0 ||
                string.IsNullOrWhiteSpace(response.choices[0]?.message?.content))
            {
                Debug.LogError("Invalid or empty LLM response.");
                return null;
            }

            string content = response.choices[0].message.content.Trim();
            // На случай, если модель всё-таки обернула JSON в markdown.
            int first = content.IndexOf('{');
            int last = content.LastIndexOf('}');
            if (first < 0 || last <= first)
            {
                Debug.LogError("LLM returned no classification JSON.");
                return null;
            }

            var result = JsonUtility.FromJson<ClassificationResult>(
                content.Substring(first, last - first + 1));

            if (result == null || string.IsNullOrWhiteSpace(result.action))
            {
                Debug.LogError("Invalid classification JSON.");
                return null;
            }

            result.action = result.action.Trim().ToLowerInvariant();
            if (Array.IndexOf(ClassificationActions.GetValidActions(), result.action) < 0)
            {
                Debug.LogWarning("Unknown action: " + result.action);
                result.action = ClassificationActions.Nonsens();
            }

            // LLM определяет intent и извлекает сумму; не разрешаем выдуманную сумму.
            if (result.action != ClassificationActions.Offer() ||
                !PriceAppearsInMessage(playerText, result.price))
            {
                result.price = 0;
            }

            return result;
        }
        catch (Exception e)
        {
            Debug.LogError("Failed to parse classification JSON: " + e.Message);
            return null;
        }
    }

    private static bool PriceAppearsInMessage(string message, int price)
    {
        if (price <= 0)
            return false;

        foreach (Match match in PricePattern.Matches(message))
        {
            string digits = match.Value.Replace(" ", "")
                .Replace("\u00A0", "").Replace("\u202F", "");
            if (int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture,
                    out int number) && number == price)
                return true;
        }

        return false;
    }

    private static void LogResult(ClassificationResult result)
    {
        Debug.Log($"CLASSIFIER: ACTION: {result.action} | PRICE: {result.price}");
    }

    public void ClassifyMessage(string message, Action<ClassificationResult> callback)
    {
        Classify(message, callback);
    }

    public void ReadFromInpputField()
    {
        if (inputField == null)
        {
            Debug.LogError("There is no base input field in llm classifier");
            return;
        }

        Classify(inputField.text, result =>
        {
            if (resultText != null)
                resultText.text = result == null
                    ? "CLASSIFIER ERROR"
                    : $"ACTION: {result.action}\nPRICE: {result.price}";
        });
    }

    public void TestClassification()
    {
        Classify("Давай за 300", result =>
        {
            if (result != null)
                LogResult(result);
        });
    }

    public void StopSession()
    {
        // Не оставляем нативный HTTP-запрос выполняться после выхода из сцены.
        StopAllCoroutines();
        foreach (UnityWebRequest request in activeRequests)
        {
            request.Abort();
            request.Dispose();
        }
        activeRequests.Clear();
        if (healthManager != null)
        {
            healthManager.StopServer();
            healthManager = null;
        }
        InitializationFinished = false;
        IsWarmingUp = false;
        InitializationError = null;
    }

    private void OnDestroy()
    {
        StopSession();
        if (ServiceLocator.Instance != null)
            ServiceLocator.Instance.Forget<LLMClassifier>(this);
    }

    private void OnApplicationQuit()
    {
        StopSession();
    }
}

#else
using System;
using System.Collections;
using System.Threading.Tasks;
using System.Globalization;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;

public class LLMClassifier : MonoBehaviour, IService
{
    public TMP_InputField inputField;
    public TMP_Text resultText;

    private const string API_URL = "http://127.0.0.1:8080/v1/chat/completions";
    private ClassifierHealthManager healthManager;
    private LocalLlmHttp chatHttp;
    [Min(1)] [SerializeField] private int warmupRequestTimeout = 120;

    public bool InitializationFinished { get; private set; }
    public bool IsWarmingUp { get; private set; }
    public string InitializationError { get; private set; }
    public bool IsReady => InitializationFinished &&
        string.IsNullOrEmpty(InitializationError) &&
        healthManager != null && healthManager.IsReady;

    [Serializable]
    public class ClassificationResult
    {
        public string action;
        public int price;
    }

    [Serializable] private class ChatMessage
    {
        public string role;
        public string content;
    }

    [Serializable] private class ChatRequest
    {
        public ChatMessage[] messages;
        public float temperature;
        public int max_tokens;
        public bool stream;
        public bool cache_prompt;
        public ResponseFormat response_format;
    }

    [Serializable] private class ResponseFormat
    {
        public string type;
    }

    [Serializable] private class ChatResponse
    {
        public Choice[] choices;
    }

    [Serializable] private class Choice
    {
        public Message message;
    }

    [Serializable] private class Message
    {
        public string content;
    }

    // Допускает обычные числа и числа с разделителями тысяч: "1 200".
    private static readonly Regex PricePattern =
        new Regex(@"(?<![0-9\-−])(?:[0-9]{1,3}(?:[ \u00A0\u202F][0-9]{3})+|[0-9]+)(?![0-9])",
            RegexOptions.CultureInvariant);

    void IService.Init()
    {
        Debug.Log("[LLM][Classifier] Init called, starting health manager.", this);
        StopSession();
        InitializationFinished = false;
        try
        {
            chatHttp = new LocalLlmHttp();
        }
        catch (Exception e)
        {
            Debug.LogError("[LLM][DirectHTTP] Cannot create chat transport: " + e);
        }
        if (chatHttp == null)
        {
            FinishInitialization("Не удалось создать прямое соединение с моделью.");
            return;
        }
        healthManager = new ClassifierHealthManager();
        StartCoroutine(healthManager.Initialize(HandleServerInitialization));
    }

    private void HandleServerInitialization(bool success)
    {
        Debug.Log($"[LLM][Classifier] Health initialization callback: success={success}", this);
        if (!success || healthManager == null)
        {
            FinishInitialization("Не удалось запустить языковую модель.");
            return;
        }

        // /health означает, что сервер готов принять запрос, но реальный
        // inference и обработка длинного system prompt ещё не выполнялись.
        IsWarmingUp = true;
        StartCoroutine(WarmupModel());
    }

    private IEnumerator WarmupModel()
    {
        const string warmupMessage = "Привет";
        float started = Time.realtimeSinceStartup;
        Debug.Log("LLM warm-up: first real chat completion...");
        Task<LocalLlmHttp.Response> task = StartChatRequest(
            warmupMessage, Mathf.Max(1, warmupRequestTimeout));
        Debug.Log($"[LLM][Warmup] Direct request sent: {API_URL}, timeout={warmupRequestTimeout}s");
        while (!task.IsCompleted)
            yield return null;

        LocalLlmHttp.Response answer = ReadCompleted(task);
        bool success = answer.Success;
        string error = answer.error;
        string response = answer.body;
        float elapsed = Time.realtimeSinceStartup - started;
        Debug.Log($"[LLM][Warmup] Direct HTTP={answer.code}; result={answer.result}; " +
            $"elapsed={elapsed:F2}s; error={answer.error}; response={ClipLog(response, 1000)}");
        if (!success)
        {
            Debug.LogError($"LLM warm-up failed after {elapsed:F2}s: {error}");
            FinishInitialization("Не удалось прогреть модель.");
            yield break;
        }

        // Проверяем ответ классификатора, но не передаём его в игровой
        // DialogueManager. Прогрев не создаёт реплик и не меняет состояние NPC.
        if (ParseClassification(response, warmupMessage) == null)
        {
            FinishInitialization("Модель вернула некорректный ответ при прогреве.");
            yield break;
        }

        Debug.Log($"LLM warm-up complete: {elapsed:F2}s");
        FinishInitialization(null);
    }

    private void FinishInitialization(string error)
    {
        InitializationError = error;
        IsWarmingUp = false;
        InitializationFinished = true;
        if (error == null)
            Debug.Log("LLMClassifier initialized and warmed up successfully.");
        else
            Debug.LogError("LLMClassifier initialization failed: " + error);
    }

    public static bool ContainsDigit(string message)
    {
        if (string.IsNullOrEmpty(message))
            return false;

        foreach (char c in message)
            if (c >= '0' && c <= '9')
                return true;

        return false;
    }

    // Чистое целое число — предложение цены даже при выключенном LLM.
    public static bool TryDirectOffer(string message, out ClassificationResult result)
    {
        result = null;
        string value = message?.Trim();

        if (string.IsNullOrEmpty(value))
            return false;

        foreach (char c in value)
            if (c < '0' || c > '9')
                return false;

        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int price);

        result = new ClassificationResult
        {
            action = ClassificationActions.Offer(),
            price = price
        };
        return true;
    }

    public void Classify(string playerText, Action<ClassificationResult> onComplete)
    {
        if (TryDirectOffer(playerText, out ClassificationResult direct))
        {
            LogResult(direct);
            onComplete?.Invoke(direct);
            return;
        }

        if (string.IsNullOrWhiteSpace(playerText))
        {
            onComplete?.Invoke(new ClassificationResult
                { action = ClassificationActions.Nonsens(), price = 0 });
            return;
        }

        if (!IsReady || string.IsNullOrWhiteSpace(healthManager.SystemPrompt))
        {
            Debug.LogWarning("LLM server or system prompt is not ready.");
            onComplete?.Invoke(null);
            return;
        }

        StartCoroutine(SendRequest(playerText, onComplete));
    }

    // Один builder для прогрева и обычной игры: идентичный system prompt,
    // настройки sampler, JSON mode и cache_prompt; меняется лишь playerText.
    private Task<LocalLlmHttp.Response> StartChatRequest(string playerText, int timeout)
    {
        try
        {
            var requestData = new ChatRequest
            {
                messages = new ChatMessage[]
                {
                    new ChatMessage { role = "system", content = healthManager.SystemPrompt },
                    new ChatMessage { role = "user", content = playerText }
                },
                temperature = 0f,
                max_tokens = 80,
                stream = false,
                cache_prompt = true,
                response_format = new ResponseFormat { type = "json_object" }
            };

            return chatHttp.Chat(JsonUtility.ToJson(requestData), timeout);
        }
        catch (Exception e)
        {
            return Task.FromResult(new LocalLlmHttp.Response
            {
                result = "EXCEPTION",
                error = e.ToString()
            });
        }
    }

    private static LocalLlmHttp.Response ReadCompleted(Task<LocalLlmHttp.Response> task) =>
        task.Status == TaskStatus.RanToCompletion
            ? task.Result
            : new LocalLlmHttp.Response { result = "EXCEPTION", error = task.Exception?.ToString() };

    private static string ClipLog(string value, int max) =>
        string.IsNullOrEmpty(value) ? "" :
        value.Length <= max ? value : value.Substring(0, max) + "…";

    private IEnumerator SendRequest(
        string playerText,
        Action<ClassificationResult> onComplete)
    {
        float started = Time.realtimeSinceStartup;
        Task<LocalLlmHttp.Response> task = StartChatRequest(playerText, 120);
        Debug.Log("Sending direct message to LLM...");
        while (!task.IsCompleted)
            yield return null;

        LocalLlmHttp.Response answer = ReadCompleted(task);
        if (!answer.Success)
        {
            Debug.LogError($"LLM direct request failed: HTTP={answer.code}; " +
                $"result={answer.result}; error={answer.error}; body={ClipLog(answer.body, 600)}");
            onComplete?.Invoke(null);
            yield break;
        }

        string responseText = answer.body;
        Debug.Log($"LLM request complete: {Time.realtimeSinceStartup - started:F2}s");
        Debug.Log("Raw LLM response: " + responseText);

        ClassificationResult result = ParseClassification(responseText, playerText);
        if (result != null)
            LogResult(result);

        onComplete?.Invoke(result);
    }

    private static ClassificationResult ParseClassification(string responseText, string playerText)
    {
        try
        {
            ChatResponse response = JsonUtility.FromJson<ChatResponse>(responseText);
            if (response?.choices == null || response.choices.Length == 0 ||
                string.IsNullOrWhiteSpace(response.choices[0]?.message?.content))
            {
                Debug.LogError("Invalid or empty LLM response.");
                return null;
            }

            string content = response.choices[0].message.content.Trim();
            // На случай, если модель всё-таки обернула JSON в markdown.
            int first = content.IndexOf('{');
            int last = content.LastIndexOf('}');
            if (first < 0 || last <= first)
            {
                Debug.LogError("LLM returned no classification JSON.");
                return null;
            }

            var result = JsonUtility.FromJson<ClassificationResult>(
                content.Substring(first, last - first + 1));

            if (result == null || string.IsNullOrWhiteSpace(result.action))
            {
                Debug.LogError("Invalid classification JSON.");
                return null;
            }

            result.action = result.action.Trim().ToLowerInvariant();
            if (Array.IndexOf(ClassificationActions.GetValidActions(), result.action) < 0)
            {
                Debug.LogWarning("Unknown action: " + result.action);
                result.action = ClassificationActions.Nonsens();
            }

            // LLM определяет intent и извлекает сумму; не разрешаем выдуманную сумму.
            if (result.action != ClassificationActions.Offer() ||
                !PriceAppearsInMessage(playerText, result.price))
            {
                result.price = 0;
            }

            return result;
        }
        catch (Exception e)
        {
            Debug.LogError("Failed to parse classification JSON: " + e.Message);
            return null;
        }
    }

    private static bool PriceAppearsInMessage(string message, int price)
    {
        if (price <= 0)
            return false;

        foreach (Match match in PricePattern.Matches(message))
        {
            string digits = match.Value.Replace(" ", "")
                .Replace("\u00A0", "").Replace("\u202F", "");
            if (int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture,
                    out int number) && number == price)
                return true;
        }

        return false;
    }

    private static void LogResult(ClassificationResult result)
    {
        Debug.Log($"CLASSIFIER: ACTION: {result.action} | PRICE: {result.price}");
    }

    public void ClassifyMessage(string message, Action<ClassificationResult> callback)
    {
        Classify(message, callback);
    }

    public void ReadFromInpputField()
    {
        if (inputField == null)
        {
            Debug.LogError("There is no base input field in llm classifier");
            return;
        }

        Classify(inputField.text, result =>
        {
            if (resultText != null)
                resultText.text = result == null
                    ? "CLASSIFIER ERROR"
                    : $"ACTION: {result.action}\nPRICE: {result.price}";
        });
    }

    public void TestClassification()
    {
        Classify("Давай за 300", result =>
        {
            if (result != null)
                LogResult(result);
        });
    }

    public void StopSession()
    {
        // Отменяем всех ожидающих локальных HTTP-запросов.
        StopAllCoroutines();
        chatHttp?.Dispose();
        chatHttp = null;
        if (healthManager != null)
        {
            healthManager.StopServer();
            healthManager = null;
        }
        InitializationFinished = false;
        IsWarmingUp = false;
        InitializationError = null;
    }

    private void OnDestroy()
    {
        StopSession();
        if (ServiceLocator.Instance != null)
            ServiceLocator.Instance.Forget<LLMClassifier>(this);
    }

    private void OnApplicationQuit()
    {
        StopSession();
    }
}

#endif
