using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
#if !UNITY_WEBGL || UNITY_EDITOR
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
#endif

namespace YifuGame.Network
{
    /// <summary>
    /// 跨平台 WSS / WebSocket 客户端组件（严禁使用裸 TCP Socket）：
    /// - WebGL / 微信 / 抖音 / 快手 / QQ / 支付宝 / 快游戏：走 YifuWebSocketBridge.jslib 自动识别宿主 connectSocket / WebSocket；
    /// - PC / Android / iOS / HarmonyOS / 主机 / Editor：走标准 System.Net.WebSockets.ClientWebSocket。
    /// </summary>
    public sealed class YifuWebSocketClient : MonoBehaviour
    {
        public event Action OnConnected;
        public event Action<string> OnMessageText;
        public event Action<string> OnError;
        public event Action OnDisconnected;

        public bool IsConnected { get; private set; }

        private readonly ConcurrentQueue<string> inboundQueue = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<string> errorQueue = new ConcurrentQueue<string>();
        private volatile bool pendingOpenEvent;
        private volatile bool pendingCloseEvent;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int YifuWsConnect(string url, string gameObjectName);
        [DllImport("__Internal")] private static extern int YifuWsSend(int socketId, string msg);
        [DllImport("__Internal")] private static extern void YifuWsClose(int socketId);
        private int jsSocketId = -1;
#else
        private ClientWebSocket nativeSocket;
        private CancellationTokenSource nativeCts;
#endif

        public void Connect(string wsUrl)
        {
            Disconnect();
            if (string.IsNullOrEmpty(wsUrl))
            {
                OnError?.Invoke("Empty battle WebSocket URL");
                return;
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            jsSocketId = YifuWsConnect(wsUrl, gameObject.name);
#else
            nativeCts = new CancellationTokenSource();
            var ct = nativeCts.Token;
            nativeSocket = new ClientWebSocket();
            Task.Run(async () =>
            {
                try
                {
                    await nativeSocket.ConnectAsync(new Uri(wsUrl), ct);
                    IsConnected = true;
                    pendingOpenEvent = true;
                    var buffer = new byte[16384];
                    var sb = new StringBuilder();
                    while (nativeSocket.State == WebSocketState.Open && !ct.IsCancellationRequested)
                    {
                        sb.Length = 0;
                        WebSocketReceiveResult res;
                        do
                        {
                            res = await nativeSocket.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
                            if (res.MessageType == WebSocketMessageType.Close)
                            {
                                IsConnected = false;
                                pendingCloseEvent = true;
                                return;
                            }
                            if (res.Count > 0)
                            {
                                sb.Append(Encoding.UTF8.GetString(buffer, 0, res.Count));
                            }
                        } while (!res.EndOfMessage);
                        if (sb.Length > 0) inboundQueue.Enqueue(sb.ToString());
                    }
                }
                catch (Exception ex)
                {
                    if (!ct.IsCancellationRequested) errorQueue.Enqueue(ex.Message);
                }
                finally
                {
                    IsConnected = false;
                    pendingCloseEvent = true;
                }
            }, ct);
#endif
        }

        public void SendText(string jsonText)
        {
            if (!IsConnected || string.IsNullOrEmpty(jsonText)) return;
#if UNITY_WEBGL && !UNITY_EDITOR
            if (jsSocketId > 0) YifuWsSend(jsSocketId, jsonText);
#else
            var sock = nativeSocket;
            var cts = nativeCts;
            if (sock == null || sock.State != WebSocketState.Open || cts == null) return;
            byte[] bytes = Encoding.UTF8.GetBytes(jsonText);
            Task.Run(async () =>
            {
                try
                {
                    await sock.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cts.Token);
                }
                catch (Exception ex)
                {
                    errorQueue.Enqueue(ex.Message);
                }
            });
#endif
        }

        public void Disconnect()
        {
            IsConnected = false;
#if UNITY_WEBGL && !UNITY_EDITOR
            if (jsSocketId > 0)
            {
                YifuWsClose(jsSocketId);
                jsSocketId = -1;
            }
#else
            if (nativeCts != null)
            {
                try { nativeCts.Cancel(); } catch { }
                nativeCts.Dispose();
                nativeCts = null;
            }
            if (nativeSocket != null)
            {
                try { nativeSocket.Dispose(); } catch { }
                nativeSocket = null;
            }
#endif
        }

        private void Update()
        {
            if (pendingOpenEvent)
            {
                pendingOpenEvent = false;
                OnConnected?.Invoke();
            }
            while (inboundQueue.TryDequeue(out string msg))
            {
                OnMessageText?.Invoke(msg);
            }
            while (errorQueue.TryDequeue(out string err))
            {
                OnError?.Invoke(err);
            }
            if (pendingCloseEvent)
            {
                pendingCloseEvent = false;
                OnDisconnected?.Invoke();
            }
        }

        // 由 YifuWebSocketBridge.jslib SendMessage 回调
        public void OnJsWsOpen(string _) { IsConnected = true; pendingOpenEvent = true; }
        public void OnJsWsMessage(string payload) { inboundQueue.Enqueue(payload); }
        public void OnJsWsError(string err) { errorQueue.Enqueue(err); }
        public void OnJsWsClose(string _) { IsConnected = false; pendingCloseEvent = true; }

        private void OnDestroy() { Disconnect(); }
    }
}
