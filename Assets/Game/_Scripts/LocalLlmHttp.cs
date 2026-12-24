#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// Только два фиксированных loopback endpoint. Системные параметры proxy,
// Unity HTTP policy и браузер не меняем; перенаправления запрещены.
public sealed class LocalLlmHttp : IDisposable
{
    private static readonly Uri HealthUri = new Uri("http://127.0.0.1:8080/health");
    private static readonly Uri ChatUri = new Uri("http://127.0.0.1:8080/v1/chat/completions");
    private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
    private readonly HttpClient client;
    private bool disposed;

    public sealed class Response
    {
        public int code;
        public string result;
        public string error;
        public string body;
        public bool Success => code >= 200 && code < 300 && string.IsNullOrEmpty(error);
    }

    public enum PortState { Open, Closed, Unknown }
    public sealed class PortResult
    {
        public PortState state;
        public string detail;
    }

    public LocalLlmHttp()
    {
        var handler = new HttpClientHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            UseCookies = false
        };
        client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public Task<Response> GetHealth(int timeoutSeconds) =>
        Send(HttpMethod.Get, HealthUri, null, timeoutSeconds);

    public Task<Response> Chat(string json, int timeoutSeconds) =>
        Send(HttpMethod.Post, ChatUri, json, timeoutSeconds);

    private Task<Response> Send(HttpMethod method, Uri uri, string json, int timeoutSeconds)
    {
        if (disposed)
            return Task.FromResult(new Response { result = "Cancelled", error = "Local transport disposed." });

        // Worker запускает даже первую сетевую инициализацию вне Unity thread.
        CancellationToken token = lifetime.Token;
        return Task.Run(() => SendAsync(method, uri, json, timeoutSeconds, token));
    }

    private async Task<Response> SendAsync(HttpMethod method, Uri uri, string json,
        int timeoutSeconds, CancellationToken token)
    {
        try
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            using (var request = new HttpRequestMessage(method, uri))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, timeoutSeconds)));
                if (json != null)
                    request.Content = new StringContent(json, Encoding.UTF8, "application/json");

                using (HttpResponseMessage answer = await client.SendAsync(request,
                    HttpCompletionOption.ResponseContentRead, timeout.Token).ConfigureAwait(false))
                {
                    string body = await answer.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return new Response
                    {
                        code = (int)answer.StatusCode,
                        result = answer.IsSuccessStatusCode ? "Success" : "ProtocolError",
                        body = body,
                        error = answer.IsSuccessStatusCode ? null : answer.ReasonPhrase
                    };
                }
            }
        }
        catch (OperationCanceledException e)
        {
            return new Response { result = token.IsCancellationRequested ? "Cancelled" : "Timeout", error = e.Message };
        }
        catch (Exception e)
        {
            return new Response { result = "TransportError", error = e.ToString() };
        }
    }

    // ОС знает список TCP listeners даже когда первый HTTP/TCP connect
    // долго ждёт таймаут. Проверка не отправляет сетевой запрос.
    public Task<PortResult> InspectPort()
    {
        if (disposed)
            return Task.FromResult(new PortResult { state = PortState.Unknown, detail = "Transport disposed." });
        return Task.Run(() =>
        {
            try
            {
                foreach (IPEndPoint endpoint in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
                {
                    if (endpoint.Port != 8080)
                        continue;
                    IPAddress address = endpoint.Address;
                    if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) ||
                        address.Equals(IPAddress.IPv6Any) ||
                        (address.IsIPv4MappedToIPv6 && IPAddress.IsLoopback(address.MapToIPv4())))
                        return new PortResult { state = PortState.Open, detail = "OS reports listener " + endpoint };
                }
                return new PortResult { state = PortState.Closed, detail = "OS reports no loopback listener on 8080." };
            }
            catch (Exception e)
            {
                return new PortResult { state = PortState.Unknown, detail = "OS listener enumeration: " + e.Message };
            }
        });
    }

    // Запасной локальный bind-test, если API списка портов недоступен.
    // Не убивает процессы, ничего не слушает и сразу освобождает сокет.
    public Task<PortResult> CheckBindablePort()
    {
        if (disposed)
            return Task.FromResult(new PortResult { state = PortState.Unknown, detail = "Transport disposed." });
        return Task.Run(() =>
        {
            try
            {
                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                {
                    socket.ExclusiveAddressUse = true;
                    socket.Bind(new IPEndPoint(IPAddress.Loopback, 8080));
                    return new PortResult { state = PortState.Closed, detail = "Exclusive local bind succeeds; socket released." };
                }
            }
            catch (SocketException e)
            {
                return new PortResult { state = e.SocketErrorCode == SocketError.AddressAlreadyInUse
                    ? PortState.Open : PortState.Unknown, detail = "Bind: " + e.SocketErrorCode + ": " + e.Message };
            }
            catch (Exception e)
            {
                return new PortResult { state = PortState.Unknown, detail = "Bind: " + e.Message };
            }
        });
    }

    public Task<PortResult> ProbePort(int timeoutMilliseconds)
    {
        if (disposed)
            return Task.FromResult(new PortResult { state = PortState.Unknown, detail = "Transport disposed." });
        CancellationToken token = lifetime.Token;
        return Task.Run(() => ProbePortAsync(timeoutMilliseconds, token));
    }

    private static async Task<PortResult> ProbePortAsync(int timeoutMilliseconds, CancellationToken token)
    {
        // Прямой TCP, без HTTP и без proxy. ConnectionRefused означает,
        // что на 127.0.0.1:8080 сейчас нет слушающего сервера.
        using (var tcp = new TcpClient(AddressFamily.InterNetwork))
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            try
            {
                Task connect = tcp.ConnectAsync(IPAddress.Loopback, 8080);
                Task delay = Task.Delay(Math.Max(1, timeoutMilliseconds), timeout.Token);
                if (await Task.WhenAny(connect, delay).ConfigureAwait(false) != connect)
                {
                    // Закрытие TcpClient отменяет незавершённое подключение;
                    // наблюдаем позднее исключение, чтобы оно не стало unobserved.
                    tcp.Close();
                    _ = connect.ContinueWith(t => { var ignored = t.Exception; },
                        CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                    return new PortResult { state = PortState.Unknown, detail = "TCP timeout/cancelled." };
                }

                timeout.Cancel();
                await connect.ConfigureAwait(false);
                return new PortResult { state = PortState.Open, detail = "TCP connected directly to 127.0.0.1:8080." };
            }
            catch (SocketException e)
            {
                return new PortResult
                {
                    state = e.SocketErrorCode == SocketError.ConnectionRefused
                        ? PortState.Closed : PortState.Unknown,
                    detail = e.SocketErrorCode + ": " + e.Message
                };
            }
            catch (Exception e)
            {
                return new PortResult { state = PortState.Unknown, detail = e.ToString() };
            }
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        lifetime.Cancel();
        client.Dispose();
        lifetime.Dispose();
    }
}

#endif
