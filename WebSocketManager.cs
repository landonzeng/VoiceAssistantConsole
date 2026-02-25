using Newtonsoft.Json;
using System;
using System.Buffers;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace VoiceAssistantConsoleApp
{
    /// <summary>
    /// WebSocket 客户端管理器（优化版）
    /// </summary>
    public class WebSocketManager : IDisposable
    {
        private ClientWebSocket _webSocket;
        private readonly string _serverUrl;
        private CancellationTokenSource _cancellationTokenSource;
        private Task _receiveTask;
        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);
        private bool _isConnecting = false;
        private bool _isDisposed = false;

        // ⭐ 对象池
        private static readonly ArrayPool<byte> _bufferPool = ArrayPool<byte>.Shared;
        private const int ReceiveBufferSize = 4096;
        private const int SendBufferSize = 8192;

        public bool IsConnected => _webSocket?.State == WebSocketState.Open;

        public WebSocketManager(string serverUrl)
        {
            _serverUrl = serverUrl;
        }

        /// <summary>
        /// 连接到 WebSocket 服务器
        /// </summary>
        public async Task<bool> ConnectAsync()
        {
            if (_isDisposed)
            {
                Console.WriteLine("⚠️ WebSocketManager 已释放");
                return false;
            }

            if (_isConnecting)
            {
                Console.WriteLine("⚠️ WebSocket 正在连接中...");
                return false;
            }

            if (IsConnected)
            {
                Console.WriteLine("✅ WebSocket 已经连接");
                return true;
            }

            _isConnecting = true;

            try
            {
                // 清理旧连接
                await DisconnectAsync();

                _webSocket = new ClientWebSocket();
                _webSocket.Options.KeepAliveInterval = TimeSpan.FromSeconds(30);
                _cancellationTokenSource = new CancellationTokenSource();

                Console.WriteLine($"🔌 正在连接 WebSocket: {_serverUrl}");

                // ⭐ 添加连接超时
                using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
                    _cancellationTokenSource.Token,
                    timeoutCts.Token);

                await _webSocket.ConnectAsync(new Uri(_serverUrl), linkedCts.Token);

                Console.WriteLine("✅ WebSocket 连接成功");

                // ⭐ 启动接收消息的后台任务
                //_receiveTask = Task.Run(ReceiveMessagesAsync, _cancellationTokenSource.Token);

                return true;
            }
            catch (OperationCanceledException)
            {
                Console.WriteLine("⚠️ WebSocket 连接超时");
                await DisconnectAsync();
                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ WebSocket 连接失败: {ex.Message}");
                await DisconnectAsync();
                return false;
            }
            finally
            {
                _isConnecting = false;
            }
        }

        /// <summary>
        /// 断开 WebSocket 连接
        /// </summary>
        public async Task DisconnectAsync()
        {
            if (_isDisposed)
            {
                return;
            }

            try
            {
                // 1. 取消所有操作
                _cancellationTokenSource?.Cancel();

                // 2. 关闭 WebSocket 连接
                if (_webSocket != null)
                {
                    if (_webSocket.State == WebSocketState.Open ||
                        _webSocket.State == WebSocketState.CloseReceived)
                    {
                        try
                        {
                            using var closeCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                            await _webSocket.CloseAsync(
                                WebSocketCloseStatus.NormalClosure,
                                "Client closing",
                                closeCts.Token);
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"⚠️ 关闭 WebSocket 时出错: {ex.Message}");
                        }
                    }

                    _webSocket.Dispose();
                    _webSocket = null;
                }

                // 3. 等待接收任务完成
                if (_receiveTask != null && !_receiveTask.IsCompleted)
                {
                    try
                    {
                        await Task.WhenAny(_receiveTask, Task.Delay(3000));
                    }
                    catch { }
                    _receiveTask = null;
                }

                // 4. 释放 CancellationTokenSource
                _cancellationTokenSource?.Dispose();
                _cancellationTokenSource = null;

                Console.WriteLine("🔌 WebSocket 已断开");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"⚠️ 断开 WebSocket 时出错: {ex.Message}");
            }
        }

        /// <summary>
        /// 发送消息
        /// </summary>
        public async Task<bool> SendMessageAsync(WebSocketDto message)
        {
            if (_isDisposed)
            {
                Console.WriteLine("⚠️ WebSocketManager 已释放");
                return false;
            }

            if (!IsConnected)
            {
                Console.WriteLine("⚠️ WebSocket 未连接，尝试重新连接...");
                if (!await ConnectAsync())
                {
                    return false;
                }
            }

            await _sendLock.WaitAsync();

            // ⭐ 从对象池租用缓冲区
            byte[] buffer = _bufferPool.Rent(SendBufferSize);

            try
            {
                var json = JsonConvert.SerializeObject(message, Formatting.Indented);
                var bytes = Encoding.UTF8.GetBytes(json);

                // 检查缓冲区大小是否足够
                if (bytes.Length > buffer.Length)
                {
                    // 归还旧缓冲区，租用更大的
                    _bufferPool.Return(buffer);
                    buffer = _bufferPool.Rent(bytes.Length);
                }

                // ⭐ 复制到租用的缓冲区
                Array.Copy(bytes, buffer, bytes.Length);
                var segment = new ArraySegment<byte>(buffer, 0, bytes.Length);

                Console.WriteLine($"\n📤 发送 WebSocket 消息:");
                Console.WriteLine($"  MessageId: {message.messageId}");
                Console.WriteLine($"  Method: {message.method}");
                Console.WriteLine($"  Sender: {message.sender} → Receiver: {message.receiver}");
                Console.WriteLine($"  Text: {message.@params?.Text}");
                Console.WriteLine($"  Timestamp: {message.timestamp}");

                // ⭐ 添加发送超时
                using var sendCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
                    _cancellationTokenSource.Token,
                    sendCts.Token);

                await _webSocket.SendAsync(
                    buffer,
                    WebSocketMessageType.Text,
                    true,
                    linkedCts.Token);

                Console.WriteLine("✅ WebSocket 消息发送成功\n");
                return true;
            }
            catch (OperationCanceledException)
            {
                Console.WriteLine("⚠️ WebSocket 发送超时");
                await DisconnectAsync();
                return false;
            }
            catch (WebSocketException ex)
            {
                Console.WriteLine($"❌ WebSocket 发送失败: {ex.Message}");
                await DisconnectAsync();
                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ 发送消息时出错: {ex.Message}");
                return false;
            }
            finally
            {
                // ⭐ 归还缓冲区到对象池
                _bufferPool.Return(buffer, clearArray: true);
                _sendLock.Release();
            }
        }

        /// <summary>
        /// 接收消息的后台任务
        /// </summary>
        private async Task ReceiveMessagesAsync()
        {
            // ⭐ 从对象池租用缓冲区
            byte[] buffer = _bufferPool.Rent(ReceiveBufferSize);
            var messageBuilder = new StringBuilder();

            try
            {
                Console.WriteLine("📡 WebSocket 接收任务已启动");

                while (_webSocket.State == WebSocketState.Open &&
                       !_cancellationTokenSource.Token.IsCancellationRequested)
                {
                    try
                    {
                        messageBuilder.Clear();
                        WebSocketReceiveResult result;

                        // ⭐ 接收完整消息（支持分片）
                        do
                        {
                            var segment = new ArraySegment<byte>(buffer);

                            result = await _webSocket.ReceiveAsync(segment, _cancellationTokenSource.Token);

                            if (result.MessageType == WebSocketMessageType.Close)
                            {
                                Console.WriteLine("🔌 服务器关闭了连接");
                                await DisconnectAsync();
                                return;
                            }
                            if (result.Count > 0)
                            {
                                // 调用同步方法处理 Span
                                var text = DecodeUtf8WithSpan(buffer, result.Count);
                                messageBuilder.Append(text);
                            }

                        } while (!result.EndOfMessage);

                        var message = messageBuilder.ToString();

                        if (!string.IsNullOrWhiteSpace(message))
                        {
                            Console.WriteLine($"\n📥 收到 WebSocket 消息:");
                            Console.WriteLine($"  长度: {message.Length} 字符");
                            Console.WriteLine($"  内容: {message.Substring(0, Math.Min(200, message.Length))}...");

                            // ⭐ 处理服务器返回的消息
                            try
                            {
                                var response = JsonConvert.DeserializeObject<dynamic>(message);

                                // 检查是否是 ACK 确认
                                if (response?.method == "ACK")
                                {
                                    Console.WriteLine($"✅ 收到服务器确认: MessageId={response?.messageId}");
                                }
                                else if (response?.method == "Error")
                                {
                                    Console.WriteLine($"❌ 服务器返回错误: {response?.error}");
                                }
                                else
                                {
                                    Console.WriteLine($"📨 服务器消息类型: {response?.method}");
                                    Console.WriteLine($"  MessageId: {response.messageId}");
                                    Console.WriteLine($"  Sender: {response.sender} → Receiver: {response.receiver}");
                                }
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"⚠️ 解析服务器消息失败: {ex.Message}");
                            }

                            Console.WriteLine();
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        Console.WriteLine("📡 WebSocket 接收任务已取消");
                        break;
                    }
                    catch (WebSocketException ex) when (ex.WebSocketErrorCode == WebSocketError.ConnectionClosedPrematurely)
                    {
                        Console.WriteLine("⚠️ WebSocket 连接意外关闭");
                        break;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"❌ 接收消息时出错: {ex.Message}");
                    }
                }

                Console.WriteLine("📡 WebSocket 接收任务已结束");
            }
            finally
            {
                // ⭐ 归还缓冲区到对象池
                _bufferPool.Return(buffer, clearArray: true);
            }
        }

        /// <summary>
        /// ⭐ 同步方法：使用 Span<T> 解码 UTF-8（兼容 C# 10.0）
        /// </summary>
        private static string DecodeUtf8WithSpan(byte[] buffer, int count)
        {
            var span = new ReadOnlySpan<byte>(buffer, 0, count);
            return Encoding.UTF8.GetString(span);
        }

        /// <summary>
        /// 发送语音转文字消息（便捷方法）
        /// </summary>
        public async Task<bool> SendVoiceToTextAsync(string text, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                Console.WriteLine("⚠️ 文本内容为空，跳过发送");
                return false;
            }

            var message = new WebSocketDto
            {
                @params = new SocketDatas
                {
                    Text = text
                }
            };

            return await SendMessageAsync(message);
        }

        /// <summary>
        /// 释放资源
        /// </summary>
        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;

            try
            {
                // 同步断开连接
                DisconnectAsync().GetAwaiter().GetResult();
            }
            catch { }

            _sendLock?.Dispose();
        }
    }

    /// <summary>
    /// WebSocket 消息 DTO
    /// </summary>
    public class WebSocketDto
    {
        /// <summary>
        /// 随机Guid
        /// </summary>
        public string messageId { get; set; } = Guid.NewGuid().ToString("N");

        public string timestamp { get; set; } = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");

        public string origin { get; set; } = "ETONE";

        public string sender { get; set; } = "VoiceToTextService";

        public string receiver { get; set; } = "Web";

        public string method { get; set; } = "VoiceToText";

        /// <summary>
        /// 语音转文字的内容
        /// </summary>
        public SocketDatas @params { get; set; }

        public bool needAck { get; set; } = false;
    }

    /// <summary>
    /// Socket 数据
    /// </summary>
    public class SocketDatas
    {
        /// <summary>
        /// 语音转文字的内容
        /// </summary>
        public string Text { get; set; }
    }
}
