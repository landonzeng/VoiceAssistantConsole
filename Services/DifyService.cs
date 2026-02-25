using System.Net.Http.Headers;
using System.Text;
using Newtonsoft.Json;
using Serilog;
using VoiceAssistantConsoleApp.Models;

namespace VoiceAssistantConsoleApp.Services
{
    /// <summary>
    /// Dify API 服务
    /// </summary>
    public class DifyService : IDisposable
    {
        private readonly HttpClient _httpClient;
        private readonly string _apiKey;
        private readonly string _speechToTextEndpoint;
        private readonly string _chatEndpoint;
        private bool _disposed;

        public DifyService(
            string apiKey,
            string speechToTextEndpoint,
            string chatEndpoint,
            int timeoutSeconds = 300)
        {
            _apiKey = apiKey ?? throw new ArgumentNullException(nameof(apiKey));
            _speechToTextEndpoint = speechToTextEndpoint ?? throw new ArgumentNullException(nameof(speechToTextEndpoint));
            _chatEndpoint = chatEndpoint ?? throw new ArgumentNullException(nameof(chatEndpoint));

            _httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(timeoutSeconds)
            };
        }

        /// <summary>
        /// 调用 Dify 语音转文字接口
        /// </summary>
        public async Task<string?> SpeechToTextAsync(string audioFilePath, CancellationToken cancellationToken = default)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(DifyService));
            }

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, _speechToTextEndpoint);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

                using var form = new MultipartFormDataContent();

                // 读取音频文件
                var fileBytes = await File.ReadAllBytesAsync(audioFilePath);
                var fileContent = new ByteArrayContent(fileBytes);

                // 设置 Content-Type
                string extension = Path.GetExtension(audioFilePath).ToLower().TrimStart('.');
                string contentType = GetContentType(extension);
                fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);

                // 添加文件
                form.Add(fileContent, "file", Path.GetFileName(audioFilePath));

                // 添加 user 参数
                var userId = "user_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                form.Add(new StringContent(userId), "user");

                request.Content = form;

                Log.Information($"请求 Dify 语音转文字接口：{_speechToTextEndpoint}");
                Log.Debug("文件类型: {ContentType}, 大小: {Size} KB", contentType, fileBytes.Length / 1024.0);

                var response = await _httpClient.SendAsync(request);

                Log.Information("响应状态: {StatusCode}", response.StatusCode);

                if (response.IsSuccessStatusCode)
                {
                    var responseContent = await response.Content.ReadAsStringAsync();
                    var result = JsonConvert.DeserializeObject<DifySpeechToTextResponse>(responseContent);
                    return result?.text;
                }
                else
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    Log.Error("语音转文字失败: {StatusCode}, 错误: {Error}", response.StatusCode, errorContent);
                    return null;
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "调用 Dify 语音转文字失败");
                return null;
            }
        }

        /// <summary>
        /// 调用 Dify 智能体接口（流式）
        /// </summary>
        public async Task ChatAsync(string query, CancellationToken cancellationToken = default)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(DifyService));

            Log.Information("正在调用 Dify 智能体");
            Log.Debug("问题: {Query}", query);

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, _chatEndpoint);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

                var requestData = new
                {
                    response_mode = "streaming",
                    conversation_id = "",
                    files = Array.Empty<object>(),
                    query = query,
                    inputs = new { },
                    user = "user_" + Guid.NewGuid().ToString("N")[..8]
                };

                var jsonContent = JsonConvert.SerializeObject(requestData);
                request.Content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

                var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

                if (response.IsSuccessStatusCode)
                {
                    await ProcessStreamingResponseAsync(response, cancellationToken);
                }
                else
                {
                    var errorContent = await response.Content.ReadAsStringAsync(cancellationToken);
                    Log.Error("API 调用失败: {StatusCode}, 错误: {Error}", response.StatusCode, errorContent);
                }
            }
            catch (OperationCanceledException)
            {
                Log.Warning("智能体请求已取消");
                throw;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "调用 Dify 智能体失败");
            }
        }


        /// <summary>
        /// 处理流式响应
        /// </summary>
        private async Task ProcessStreamingResponseAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            Console.WriteLine("\nDify 回复:");
            Console.WriteLine(new string('=', 50));

            try
            {
                using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                using var reader = new StreamReader(stream);

                string line;
                bool hasOutput = false;

                while ((line = await reader.ReadLineAsync()) != null)
                {
                    if (line.StartsWith("data: "))
                    {
                        var data = line.Substring(6).Trim();

                        if (string.IsNullOrWhiteSpace(data))
                        {
                            continue;
                        }

                        try
                        {
                            var jsonResponse = JsonConvert.DeserializeObject<DifyStreamResponse>(data);

                            if (jsonResponse == null)
                            {
                                continue;
                            }

                            switch (jsonResponse.@event)
                            {
                                case "message":
                                case "agent_message":
                                    if (!string.IsNullOrEmpty(jsonResponse.answer))
                                    {
                                        Console.Write(jsonResponse.answer);
                                        hasOutput = true;
                                    }
                                    break;

                                case "message_end":
                                    if (hasOutput)
                                    {
                                        Console.WriteLine("\n" + new string('=', 50));
                                    }

                                    if (jsonResponse.metadata?.usage != null)
                                    {
                                        var usage = jsonResponse.metadata.usage;
                                        Console.WriteLine($"Token 使用: {usage.total_tokens} " +
                                            $"(输入: {usage.prompt_tokens}, 输出: {usage.completion_tokens})");
                                        Console.WriteLine($"耗时: {usage.latency:F2}s");
                                    }
                                    return;

                                case "error":
                                    Log.Error("Dify 返回错误: {Message}", jsonResponse.message);
                                    return;
                            }
                        }
                        catch (JsonException ex)
                        {
                            Log.Warning(ex, "JSON 解析错误, 原始数据: {Data}", data);
                        }
                    }
                }

                if (hasOutput)
                {
                    Console.WriteLine("\n" + new string('=', 50));
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "处理响应流错误");
            }
        }

        /// <summary>
        /// 获取音频文件的 Content-Type
        /// </summary>
        private string GetContentType(string extension)
        {
            return extension switch
            {
                "mp3" => "audio/mp3",
                "mp4" => "audio/mp4",
                "mpeg" => "audio/mpeg",
                "mpga" => "audio/mpga",
                "m4a" => "audio/m4a",
                "wav" => "audio/wav",
                "webm" => "audio/webm",
                _ => "audio/mpeg"
            };
        }

        public void Dispose()
        {
            _httpClient?.Dispose();
        }
    }
}
