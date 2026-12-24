#if UNITY_EDITOR || !UNITY_STANDALONE_WIN
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using Debug = UnityEngine.Debug;

public class ClassifierHealthManager
{
    private const string SERVER_URL = "http://127.0.0.1:8080/health";
    private static Process ownedProcess; // только процесс, запущенный самой игрой
    private Process serverProcess;
    private bool stopped;
    private bool serverReady;

    public string SystemPrompt { get; private set; }
    public bool IsReady => serverReady;

    public IEnumerator Initialize(Action<bool> onComplete)
    {
        stopped = false;
        serverReady = false;
        if (!LoadSystemPrompt())
        {
            onComplete?.Invoke(false);
            yield break;
        }

        // Если от предыдущей сцены остался живой принадлежащий нам процесс,
        // не стартуем второй. Внешний сервер на 8080 не убиваем.
        if (IsAlive(ownedProcess))
            serverProcess = ownedProcess;
        else if (ownedProcess != null)
        {
            ownedProcess.Dispose();
            ownedProcess = null;
        }

        bool endpointExists;
        using (UnityWebRequest check = UnityWebRequest.Get(SERVER_URL))
        {
            check.timeout = 2;
            yield return check.SendWebRequest();
            if (stopped) yield break;

            if (check.result == UnityWebRequest.Result.Success)
            {
                serverReady = true;
                onComplete?.Invoke(true);
                yield break;
            }
            // llama.cpp может ответить 503, пока ещё загружает модель.
            endpointExists = check.responseCode > 0;
        }

        if (serverProcess == null && !endpointExists && !LaunchServer())
        {
            onComplete?.Invoke(false);
            yield break;
        }

        float started = Time.realtimeSinceStartup;
        while (!stopped && Time.realtimeSinceStartup - started < 120f)
        {
            if (serverProcess != null && !IsAlive(serverProcess))
            {
                Debug.LogError("LLM server process exited unexpectedly.");
                StopServer();
                onComplete?.Invoke(false);
                yield break;
            }

            using (UnityWebRequest check = UnityWebRequest.Get(SERVER_URL))
            {
                check.timeout = 2;
                yield return check.SendWebRequest();
                if (stopped) yield break;
                if (check.result == UnityWebRequest.Result.Success)
                {
                    serverReady = true;
                    Debug.Log("LLM server is ready.");
                    onComplete?.Invoke(true);
                    yield break;
                }
            }

            yield return new WaitForSecondsRealtime(1f);
        }

        if (stopped) yield break;
        Debug.LogError("LLM server startup timed out.");
        StopServer();
        onComplete?.Invoke(false);
    }

    private bool LaunchServer()
    {
        try
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string serverPath = Path.Combine(root, "LLM", "llama", "llama-server.exe");
            string modelPath = Path.Combine(root, "LLM", "model.gguf");

            if (!File.Exists(serverPath) || !File.Exists(modelPath))
            {
                Debug.LogError("LLM server/model not found: " + serverPath + " | " + modelPath);
                return false;
            }

            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = serverPath,
                Arguments = "-m \"" + modelPath + "\" --host 127.0.0.1 --port 8080 " +
                    "-ngl 99 -c 2048 --reasoning off --reasoning-budget 0",
                WorkingDirectory = Path.GetDirectoryName(serverPath),
                UseShellExecute = false,
                CreateNoWindow = true
            };

            serverProcess = Process.Start(startInfo);
            ownedProcess = serverProcess;
            if (serverProcess == null) return false;
            Debug.Log("Starting LLM server. PID: " + serverProcess.Id);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("Failed to start LLM server: " + e.Message);
            return false;
        }
    }

    private bool LoadSystemPrompt()
    {
        try
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string promptPath = Path.Combine(root, "LLM", "system_prompt.txt");
            SystemPrompt = File.ReadAllText(promptPath);
            if (string.IsNullOrWhiteSpace(SystemPrompt))
            {
                Debug.LogError("System prompt is empty.");
                return false;
            }
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("Failed to load system prompt: " + e.Message);
            return false;
        }
    }

    private static bool IsAlive(Process process)
    {
        if (process == null) return false;
        try { return !process.HasExited; }
        catch { return false; }
    }

    public void StopServer()
    {
        stopped = true;
        serverReady = false;
        Process process = serverProcess;
        serverProcess = null;
        if (process == null || !ReferenceEquals(process, ownedProcess))
            return;

        try
        {
            if (IsAlive(process))
            {
                process.Kill();
                process.WaitForExit(3000);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("Could not stop LLM server: " + e.Message);
        }
        finally
        {
            if (!IsAlive(process))
            {
                process.Dispose();
                if (ReferenceEquals(ownedProcess, process))
                    ownedProcess = null;
            }
            else
            {
                // Сохраняем ссылку: при следующем запуске не создаём второй процесс.
                Debug.LogWarning("LLM process is still alive; next session will reuse it.");
            }
        }
    }
}

#else
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;
using System.Threading.Tasks;
using Debug = UnityEngine.Debug;

public class ClassifierHealthManager
{
    private const string SERVER_URL = "http://127.0.0.1:8080/health";
    private static Process ownedProcess; // только процесс, запущенный самой игрой
    private static bool ownedStopRequested;
    private Process serverProcess;
    private LocalLlmHttp http;
    private bool stopped;
    private bool serverReady;

    public string SystemPrompt { get; private set; }
    public bool IsReady => serverReady;

    private sealed class HealthResult
    {
        public bool success;
        public bool isLoading;
        public long code;
        public string result;
        public string error;
        public string body;
        public string Summary => $"result={result}; HTTP={code}; loading={isLoading}; error={error}; body={body}";
    }

    [Serializable] private sealed class HealthPayload
    {
        public string status;
        public HealthError error;
    }

    [Serializable] private sealed class HealthError
    {
        public int code;
        public string message;
    }

    public IEnumerator Initialize(Action<bool> onComplete)
    {
        stopped = false;
        serverReady = false;
        try
        {
            http = new LocalLlmHttp();
        }
        catch (Exception e)
        {
            Debug.LogError("[LLM][DirectHTTP] Cannot create direct transport: " + e);
        }
        if (http == null)
        {
            onComplete?.Invoke(false);
            yield break;
        }
        Debug.Log("[LLM][DirectHTTP] Proxy disabled, fixed loopback 127.0.0.1:8080.");
        float initStarted = Time.realtimeSinceStartup;
        Debug.Log($"[LLM][Health] Initialize: url={SERVER_URL}; isEditor={Application.isEditor}; " +
            $"platform={Application.platform}; unity={Application.unityVersion}");
        Debug.Log($"[LLM][Path] dataPath={Application.dataPath}; persistentDataPath={Application.persistentDataPath}");

        if (!LoadSystemPrompt())
        {
            Debug.LogError("[LLM][Health] Initialization failed: system prompt.");
            onComplete?.Invoke(false);
            yield break;
        }

        // Если предыдущая сцена только что запросила завершение процесса,
        // ждём асинхронно несколько секунд, не создавая второй сервер.
        if (ownedStopRequested && IsAlive(ownedProcess))
        {
            Debug.Log("[LLM][Process] Waiting for previous owned process to exit...");
            float stopStarted = Time.realtimeSinceStartup;
            while (!stopped && IsAlive(ownedProcess) &&
                Time.realtimeSinceStartup - stopStarted < 3f)
                yield return null;
            if (stopped) yield break;
            if (IsAlive(ownedProcess))
            {
                Debug.LogError("[LLM][Process] Previous owned process did not exit; cannot start duplicate.");
                onComplete?.Invoke(false);
                yield break;
            }
        }

        if (IsAlive(ownedProcess))
        {
            serverProcess = ownedProcess;
            Debug.Log("[LLM][Process] Reusing still-running owned server.");
        }
        else if (ownedProcess != null)
        {
            Process old = ownedProcess;
            ownedProcess = null;
            ownedStopRequested = false;
            DisposeExitedInBackground(old);
        }

        // Standalone: проверяем состояние порта у ОС ДО первого HTTP.
        // Когда слушателя нет, не теряем время на запрос к несуществующему
        // серверу и не блокируем запуск из-за пустого proxy-503/timeout.
        if (serverProcess == null)
        {
            Task<LocalLlmHttp.PortResult> portTask = http.InspectPort();
            float portStarted = Time.realtimeSinceStartup;
            while (!portTask.IsCompleted && !stopped &&
                Time.realtimeSinceStartup - portStarted < 3f)
                yield return null;
            if (stopped) yield break;

            LocalLlmHttp.PortResult port = ReadPort(portTask, "OS listener enumeration timed out.");
            Debug.Log($"[LLM][TCP] Port 8080: {port.state}; {port.detail}");

            if (port.state == LocalLlmHttp.PortState.Unknown)
            {
                Task<LocalLlmHttp.PortResult> bindTask = http.CheckBindablePort();
                float bindStarted = Time.realtimeSinceStartup;
                while (!bindTask.IsCompleted && !stopped &&
                    Time.realtimeSinceStartup - bindStarted < 3f)
                    yield return null;
                if (stopped) yield break;
                port = ReadPort(bindTask, "Local bind check timed out.");
                Debug.Log($"[LLM][TCP] Fallback: {port.state}; {port.detail}");
            }

            if (port.state == LocalLlmHttp.PortState.Closed)
            {
                Debug.Log("[LLM][TCP] Port is free; starting own llama-server.");
                if (!LaunchServer())
                {
                    Debug.LogError("[LLM][Process] Launch failed.");
                    onComplete?.Invoke(false);
                    yield break;
                }
            }
            else
            {
                // На порту есть слушатель либо ОС не смогла это проверить.
                // Сначала пытаемся распознать настоящий сервер, не запускаем
                // второй процесс на заведомо занятом адресе.
                HealthResult initial = null;
                yield return ProbeHealth(result => initial = result);
                if (stopped) yield break;
                Debug.Log("[LLM][Health] Initial direct probe: " + initial.Summary);

                if (initial.success)
                {
                    serverReady = true;
                    Debug.Log($"[LLM][Health] Existing endpoint ready after {Time.realtimeSinceStartup - initStarted:F2}s.");
                    onComplete?.Invoke(true);
                    yield break;
                }

                if (initial.isLoading)
                    Debug.Log("[LLM][Health] Recognized llama-server loading JSON; waiting.");
                else if (port.state == LocalLlmHttp.PortState.Open)
                {
                    // На старте внешнего сервера health может временно ещё
                    // не отвечать. Ждём обычный health timeout, без дубликата.
                    Debug.LogWarning("[LLM][Health] OS reports listener but health not ready: " +
                        initial.Summary + ". Waiting without starting a duplicate.");
                }
                else
                {
                    // Если получить сведения ОС и сделать bind-test не
                    // удалось, неизвестность НЕ является занятым портом.
                    // Try launch; llama-server itself проверит bind. При
                    // конфликте увидим process exit code и серверный лог.
                    Debug.LogWarning("[LLM][TCP] Port state unknown; no confirmed existing llama. " +
                        "Attempting owned server launch; no external process will be stopped.");
                    if (!LaunchServer())
                    {
                        onComplete?.Invoke(false);
                        yield break;
                    }
                }
            }
        }

        float started = Time.realtimeSinceStartup;
        float lastLogged = -10f;
        string lastSummary = null;
        int attempt = 0;
        while (!stopped && Time.realtimeSinceStartup - started < 120f)
        {
            if (serverProcess != null && !IsAlive(serverProcess))
            {
                Debug.LogError("[LLM][Process] Server exited unexpectedly: " + DescribeExit(serverProcess));
                StopServer();
                onComplete?.Invoke(false);
                yield break;
            }

            HealthResult probe = null;
            yield return ProbeHealth(result => probe = result);
            if (stopped) yield break;
            attempt++;
            float elapsed = Time.realtimeSinceStartup - started;
            string summary = probe.Summary;
            if (summary != lastSummary || elapsed - lastLogged >= 5f || probe.success)
            {
                Debug.Log($"[LLM][Health] Probe #{attempt}, {elapsed:F1}s: {summary}");
                lastLogged = elapsed;
                lastSummary = summary;
            }

            if (probe.success)
            {
                serverReady = true;
                Debug.Log($"[LLM][Health] Server ready. Total {Time.realtimeSinceStartup - initStarted:F2}s.");
                onComplete?.Invoke(true);
                yield break;
            }

            yield return new WaitForSecondsRealtime(1f);
        }

        if (stopped) yield break;
        Debug.LogError("[LLM][Health] Startup timed out after 120s. Last probe: " + lastSummary);
        StopServer();
        onComplete?.Invoke(false);
    }

    private static LocalLlmHttp.PortResult ReadPort(
        Task<LocalLlmHttp.PortResult> task, string fallback)
    {
        if (task.Status == TaskStatus.RanToCompletion)
            return task.Result;
        return new LocalLlmHttp.PortResult
        { state = LocalLlmHttp.PortState.Unknown, detail = task.Exception?.ToString() ?? fallback };
    }

    private IEnumerator ProbeHealth(Action<HealthResult> onComplete)
    {
        Task<LocalLlmHttp.Response> task = http.GetHealth(2);
        while (!task.IsCompleted && !stopped)
            yield return null;
        if (stopped) yield break;

        LocalLlmHttp.Response response = task.Status == TaskStatus.RanToCompletion
            ? task.Result
            : new LocalLlmHttp.Response { result = "EXCEPTION", error = task.Exception?.ToString() };
        var result = new HealthResult
        {
            code = response.code,
            result = response.result,
            error = response.error,
            body = Clip(response.body, 600)
        };

        // llama.cpp: 200 {"status":"ok"} или 503 {"error":{"code":503,
        // "message":"Loading model", ...}}. Сохраняем совместимость со
        // старыми версиями, которые отдавали {"status":"loading model"}.
        if (!string.IsNullOrWhiteSpace(response.body))
        {
            try
            {
                HealthPayload payload = JsonUtility.FromJson<HealthPayload>(response.body);
                if (payload != null)
                {
                    result.success = response.code == 200 &&
                        string.Equals(payload.status, "ok", StringComparison.OrdinalIgnoreCase);
                    result.isLoading = response.code == 503 &&
                        (string.Equals(payload.status, "loading model", StringComparison.OrdinalIgnoreCase) ||
                         (payload.error != null && payload.error.code == 503 &&
                          !string.IsNullOrEmpty(payload.error.message) &&
                          payload.error.message.StartsWith("Loading model", StringComparison.OrdinalIgnoreCase)));
                }
            }
            catch (Exception e)
            {
                result.error = (result.error ?? "") + "; Invalid health JSON: " + e.Message;
            }
        }

        onComplete(result);
    }

    private bool LaunchServer()
    {
        ServerOutputLog output = null;
        try
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string serverPath = Path.GetFullPath(Path.Combine(root, "LLM", "llama", "llama-server.exe"));
            string modelPath = Path.GetFullPath(Path.Combine(root, "LLM", "model.gguf"));

            Debug.Log("[LLM][Path] root=" + root);
            LogFile("server", serverPath);
            LogFile("model", modelPath);

            if (!File.Exists(serverPath) || !File.Exists(modelPath))
            {
                Debug.LogError("[LLM][Process] Server/model missing.");
                return false;
            }

            string folder = Path.GetDirectoryName(serverPath);
            Debug.Log($"[LLM][Path] WorkingDirectory={folder}; " +
                $"DLL count={Directory.GetFiles(folder, "*.dll").Length}");

            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = serverPath,
                Arguments = "-m \"" + modelPath + "\" --host 127.0.0.1 --port 8080 " +
                    "-ngl 99 -c 2048 --reasoning off --reasoning-budget 0",
                WorkingDirectory = folder,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            Debug.Log("[LLM][Process] Executable=" + startInfo.FileName);
            Debug.Log("[LLM][Process] Arguments=" + startInfo.Arguments);

            output = ServerOutputLog.TryOpen(Application.persistentDataPath);
            if (output != null)
                output.Write("launch", startInfo.FileName + " " + startInfo.Arguments);

            // Оба потока обязательно дренируются асинхронно. ReadToEnd или
            // WaitForExit на основном Unity-потоке могут зависнуть.
            Process process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            process.OutputDataReceived += (_, e) => { if (output != null) output.Receive("stdout", e.Data); };
            process.ErrorDataReceived += (_, e) => { if (output != null) output.Receive("stderr", e.Data); };
            process.Exited += (_, __) =>
            {
                if (output != null) output.Exited(DescribeExit(process));
            };

            if (!process.Start())
            {
                process.Dispose();
                output?.Close();
                Debug.LogError("[LLM][Process] Process.Start returned false.");
                return false;
            }

            serverProcess = process;
            ownedProcess = process;
            ownedStopRequested = false;
            Debug.Log("[LLM][Process] Started PID=" + process.Id);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("[LLM][Process] Launch exception: " + e);
            if (output != null) output.Write("launch-error", e.ToString());
            if (serverProcess != null) StopServer();
            output?.Close();
            return false;
        }
    }

    private bool LoadSystemPrompt()
    {
        try
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string promptPath = Path.GetFullPath(Path.Combine(root, "LLM", "system_prompt.txt"));
            LogFile("prompt", promptPath);
            SystemPrompt = File.ReadAllText(promptPath);
            if (string.IsNullOrWhiteSpace(SystemPrompt))
            {
                Debug.LogError("[LLM][Prompt] System prompt is empty.");
                return false;
            }
            Debug.Log($"[LLM][Prompt] Loaded, {SystemPrompt.Length} characters.");
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("[LLM][Prompt] Load exception: " + e);
            return false;
        }
    }

    private static void LogFile(string label, string path)
    {
        bool exists = File.Exists(path);
        long bytes = exists ? new FileInfo(path).Length : 0L;
        Debug.Log($"[LLM][Path] {label}: exists={exists}; bytes={bytes}; absolute={path}");
    }

    private static string Clip(string value, int max) =>
        string.IsNullOrEmpty(value) ? "" :
        value.Length <= max ? value : value.Substring(0, max) + "…";

    private static bool IsAlive(Process process)
    {
        if (process == null) return false;
        try { return !process.HasExited; }
        catch { return false; }
    }

    private static string DescribeExit(Process process)
    {
        try { return $"PID={process.Id}; exitCode={process.ExitCode}"; }
        catch (Exception e) { return e.Message; }
    }

    private static void DisposeExitedInBackground(Process process)
    {
        // После подтверждённого выхода ждём окончания async event handlers,
        // затем освобождаем Process вне главного потока.
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { process.WaitForExit(); }
            catch { }
            finally { process.Dispose(); }
        });
    }

    public void StopServer()
    {
        stopped = true;
        serverReady = false;
        http?.Dispose();
        http = null;
        Process process = serverProcess;
        serverProcess = null;
        if (process == null || !ReferenceEquals(process, ownedProcess))
        {
            Debug.Log("[LLM][Process] Stop: no owned process.");
            return;
        }

        ownedStopRequested = true;
        try
        {
            if (IsAlive(process))
            {
                Debug.Log("[LLM][Process] Stop requested for PID=" + process.Id);
                process.Kill();
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[LLM][Process] Could not stop server: " + e);
        }
        finally
        {
            if (!IsAlive(process))
            {
                Debug.Log("[LLM][Process] Stopped: " + DescribeExit(process));
                if (ReferenceEquals(ownedProcess, process))
                {
                    ownedProcess = null;
                    ownedStopRequested = false;
                }
                DisposeExitedInBackground(process);
            }
            // Если Kill ещё завершается, ссылка остаётся до следующего Init.
        }
    }

    // Не использует Unity API из фоновых Process callbacks.
    private sealed class ServerOutputLog
    {
        private const long MaxBytes = 16L * 1024 * 1024;
        private readonly object gate = new object();
        private StreamWriter writer;
        private long bytes;
        private int streamsEnded;
        private bool exited;
        private bool capped;

        private ServerOutputLog(StreamWriter writer) { this.writer = writer; }

        public static ServerOutputLog TryOpen(string directory)
        {
            try
            {
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, "llama-server.log");
                FileStream stream;
                try { stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read); }
                catch (IOException)
                {
                    path = Path.Combine(directory, "llama-server-" +
                        DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".log");
                    stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
                }
                var sink = new ServerOutputLog(new StreamWriter(stream, new UTF8Encoding(false))
                { AutoFlush = true });
                Debug.Log("[LLM][Output] stdout/stderr log=" + path);
                return sink;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LLM][Output] Cannot create llama log: " + e.Message);
                return null;
            }
        }

        public void Receive(string channel, string line)
        {
            if (line != null)
            {
                Write(channel, line);
                return;
            }

            lock (gate)
            {
                streamsEnded++;
                FinishIfDrained();
            }
        }

        public void Exited(string description)
        {
            Write("exit", description);
            lock (gate)
            {
                exited = true;
                FinishIfDrained();
            }
        }

        public void Write(string channel, string line)
        {
            lock (gate)
            {
                if (writer == null || capped) return;
                try
                {
                    string text = $"{DateTime.UtcNow:O} [{channel}] {Clip(line, 8192)}";
                    bytes += Encoding.UTF8.GetByteCount(text) + 2;
                    if (bytes > MaxBytes)
                    {
                        writer.WriteLine("[output capped at 16 MiB; pipes are still being drained]");
                        capped = true;
                        return;
                    }

                    writer.WriteLine(text);
                }
                catch { Close(); }
            }
        }

        private void FinishIfDrained()
        {
            if (exited && streamsEnded >= 2)
                Close();
        }

        public void Close()
        {
            lock (gate)
            {
                try { writer?.Dispose(); }
                catch { }
                writer = null;
            }
        }
    }
}

#endif
