namespace VoiceAssistantConsoleApp.Models
{
    /// <summary>
    /// Dify 语音转文字响应
    /// </summary>
    public class DifySpeechToTextResponse
    {
        public string text { get; set; }
    }

    /// <summary>
    /// Dify 流式响应数据结构
    /// </summary>
    public class DifyStreamResponse
    {
        public string @event { get; set; }
        public string conversation_id { get; set; }
        public string message_id { get; set; }
        public string task_id { get; set; }
        public long created_at { get; set; }

        // message 和 agent_message 事件
        public string answer { get; set; }

        // agent_thought 事件
        public string thought { get; set; }
        public string observation { get; set; }
        public string tool { get; set; }
        public string tool_input { get; set; }

        // workflow 相关
        public WorkflowData data { get; set; }

        // message_end 事件
        public MessageMetadata metadata { get; set; }

        // error 事件
        public string message { get; set; }
        public string code { get; set; }
    }

    public class WorkflowData
    {
        public string id { get; set; }
        public string workflow_id { get; set; }
        public string status { get; set; }
        public string title { get; set; }
        public string node_id { get; set; }
        public string node_type { get; set; }
        public Dictionary<string, object> outputs { get; set; }
    }

    public class MessageMetadata
    {
        public UsageInfo usage { get; set; }
        public object annotation_reply { get; set; }
        public List<object> retriever_resources { get; set; }
    }

    public class UsageInfo
    {
        public int prompt_tokens { get; set; }
        public int completion_tokens { get; set; }
        public int total_tokens { get; set; }
        public string total_price { get; set; }
        public string currency { get; set; }
        public double latency { get; set; }
    }

    /// <summary>
    /// Dify 对话请求
    /// </summary>
    public class DifyChatRequest
    {
        public string response_mode { get; set; } = "streaming";
        public string conversation_id { get; set; } = "";
        public object[] files { get; set; } = Array.Empty<object>();
        public string query { get; set; } = "";
        public object inputs { get; set; } = new { };
        public string user { get; set; } = "";
    }
}
