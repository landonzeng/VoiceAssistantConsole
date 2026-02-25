namespace VoiceAssistantConsoleApp.Models
{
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

    /// <summary>
    /// WebSocket 服务器响应
    /// </summary>
    public class WebSocketResponse
    {
        public string? method { get; set; }
        public string? messageId { get; set; }
        public string? error { get; set; }
        public object? data { get; set; }
    }
}
