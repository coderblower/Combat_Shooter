using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

#if !UNITY_WEBGL || UNITY_EDITOR
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
#endif

namespace CombatStrike.Networking
{
    public enum WsConnectionState
    {
        Disconnected = 0,
        Connecting = 1,
        Open = 2,
        Error = 3
    }

    /// <summary>
    /// Cross-platform non-blocking WebSocket client:
    /// - Uses browser WebSocket via WebSocketBridge.jslib in WebGL builds.
    /// - Uses System.Net.WebSockets.ClientWebSocket in Unity Editor and Desktop builds.
    /// </summary>
    public sealed class LanWebSocketClient : IDisposable
    {
        public WsConnectionState State { get; private set; } = WsConnectionState.Disconnected;
        public string LastError { get; private set; } = "";

        public event Action OnOpened;
        public event Action<string> OnMessage;
        public event Action<string> OnError;
        public event Action OnClosed;

        private bool _openedNotified;
        private bool _closedNotified;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int WS_CreateAndConnect(string url);
        [DllImport("__Internal")] private static extern int WS_GetState(int id);
        [DllImport("__Internal")] private static extern int WS_Send(int id, string msg);
        [DllImport("__Internal")] private static extern string WS_PollMessage(int id);
        [DllImport("__Internal")] private static extern string WS_GetLastError(int id);
        [DllImport("__Internal")] private static extern void WS_Close(int id);
        [DllImport("__Internal")] private static extern string WS_GetPageHostname();

        private int _handle = -1;
#else
        private ClientWebSocket _ws;
        private CancellationTokenSource _cts;
        private readonly ConcurrentQueue<string> _incoming = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<string> _outgoing = new ConcurrentQueue<string>();
        private readonly SemaphoreSlim _sendSignal = new SemaphoreSlim(0);
        private volatile bool _nativeOpen;
        private volatile bool _nativeClosed;
        private volatile string _nativeError;
#endif

        public static string GetDefaultHostAddress()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                string h = WS_GetPageHostname();
                if (!string.IsNullOrEmpty(h)) return h;
            }
            catch { }
            return "127.0.0.1";
#else
            return GetLocalLanIPv4() ?? "127.0.0.1";
#endif
        }

        public static string GetLocalLanIPv4()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return GetDefaultHostAddress();
#else
            try
            {
                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, 0))
                {
                    socket.Connect("8.8.8.8", 65530);
                    if (socket.LocalEndPoint is IPEndPoint ep && !IPAddress.IsLoopback(ep.Address))
                        return ep.Address.ToString();
                }
            }
            catch { }

            try
            {
                string hostName = Dns.GetHostName();
                var addrs = Dns.GetHostAddresses(hostName);
                foreach (var a in addrs)
                {
                    if (a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
                        return a.ToString();
                }
            }
            catch { }

            return "127.0.0.1";
#endif
        }

        public void Connect(string url)
        {
            Close();
            LastError = "";
            _openedNotified = false;
            _closedNotified = false;
            State = WsConnectionState.Connecting;

#if UNITY_WEBGL && !UNITY_EDITOR
            _handle = WS_CreateAndConnect(url);
#else
            _nativeOpen = false;
            _nativeClosed = false;
            _nativeError = null;
            while (_incoming.TryDequeue(out _)) { }
            while (_outgoing.TryDequeue(out _)) { }

            _cts = new CancellationTokenSource();
            _ws = new ClientWebSocket();
            _ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);

            var token = _cts.Token;
            var wsRef = _ws;
            Task.Run(() => RunNativeClientAsync(wsRef, url, token));
#endif
        }

        public void Send(string text)
        {
            if (State != WsConnectionState.Open || string.IsNullOrEmpty(text)) return;

#if UNITY_WEBGL && !UNITY_EDITOR
            if (_handle >= 0)
                WS_Send(_handle, text);
#else
            _outgoing.Enqueue(text);
            try { _sendSignal.Release(); } catch { }
#endif
        }

        public void Poll()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (_handle < 0) return;

            int jsState = WS_GetState(_handle);
            if (jsState == 1 && !_openedNotified)
            {
                _openedNotified = true;
                State = WsConnectionState.Open;
                OnOpened?.Invoke();
            }

            while (true)
            {
                string msg = WS_PollMessage(_handle);
                if (string.IsNullOrEmpty(msg)) break;
                OnMessage?.Invoke(msg);
            }

            if (jsState == 3 && !_closedNotified)
            {
                _closedNotified = true;
                State = WsConnectionState.Error;
                LastError = WS_GetLastError(_handle) ?? "WebSocket error";
                OnError?.Invoke(LastError);
                OnClosed?.Invoke();
            }
            else if (jsState == 2 && !_closedNotified)
            {
                _closedNotified = true;
                State = WsConnectionState.Disconnected;
                OnClosed?.Invoke();
            }
#else
            if (_nativeOpen && !_openedNotified)
            {
                _openedNotified = true;
                State = WsConnectionState.Open;
                OnOpened?.Invoke();
            }

            while (_incoming.TryDequeue(out string msg))
            {
                OnMessage?.Invoke(msg);
            }

            if (!string.IsNullOrEmpty(_nativeError) && !_closedNotified)
            {
                _closedNotified = true;
                State = WsConnectionState.Error;
                LastError = _nativeError;
                OnError?.Invoke(LastError);
                OnClosed?.Invoke();
            }
            else if (_nativeClosed && !_closedNotified)
            {
                _closedNotified = true;
                State = WsConnectionState.Disconnected;
                OnClosed?.Invoke();
            }
#endif
        }

        public void Close()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (_handle >= 0)
            {
                WS_Close(_handle);
                _handle = -1;
            }
#else
            if (_cts != null)
            {
                try { _cts.Cancel(); } catch { }
                _cts.Dispose();
                _cts = null;
            }
            if (_ws != null)
            {
                try { _ws.Abort(); } catch { }
                try { _ws.Dispose(); } catch { }
                _ws = null;
            }
#endif
            State = WsConnectionState.Disconnected;
        }

        public void Dispose()
        {
            Close();
#if !UNITY_WEBGL || UNITY_EDITOR
            _sendSignal.Dispose();
#endif
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        private async Task RunNativeClientAsync(ClientWebSocket ws, string url, CancellationToken token)
        {
            try
            {
                await ws.ConnectAsync(new Uri(url), token).ConfigureAwait(false);
                _nativeOpen = true;

                var recvTask = ReceiveLoopAsync(ws, token);
                var sendTask = SendLoopAsync(ws, token);
                await Task.WhenAny(recvTask, sendTask).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Normal shutdown
            }
            catch (Exception ex)
            {
                _nativeError = ex.Message;
            }
            finally
            {
                _nativeClosed = true;
            }
        }

        private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken token)
        {
            var buf = new byte[8192];
            using (var ms = new MemoryStream())
            {
                while (!token.IsCancellationRequested && ws.State == WebSocketState.Open)
                {
                    ms.SetLength(0);
                    WebSocketReceiveResult res;
                    do
                    {
                        res = await ws.ReceiveAsync(new ArraySegment<byte>(buf), token).ConfigureAwait(false);
                        if (res.MessageType == WebSocketMessageType.Close)
                        {
                            _nativeClosed = true;
                            return;
                        }
                        ms.Write(buf, 0, res.Count);
                    } while (!res.EndOfMessage);

                    if (res.MessageType == WebSocketMessageType.Text)
                    {
                        string text = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
                        _incoming.Enqueue(text);
                    }
                }
            }
        }

        private async Task SendLoopAsync(ClientWebSocket ws, CancellationToken token)
        {
            while (!token.IsCancellationRequested && ws.State == WebSocketState.Open)
            {
                await _sendSignal.WaitAsync(token).ConfigureAwait(false);
                while (_outgoing.TryDequeue(out string msg))
                {
                    if (ws.State != WebSocketState.Open) return;
                    byte[] bytes = Encoding.UTF8.GetBytes(msg);
                    await ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, token).ConfigureAwait(false);
                }
            }
        }
#endif
    }
}
