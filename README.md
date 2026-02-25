#### 这是一个语音唤醒控制程序，用于语音唤醒，并调用智能体api语音转文字，以及下发指令到智能体等
#### 语音唤醒使用的是Microsoft.CognitiveServices.Speech，可以自行去Azure上生成唤醒关键词，替换项目中的keyword_xiaoyi.table，并修改appsettings.json中的KeywordModel节点下的配置即可，智能体配置修改Dify节点配置，前端应用修改WebSocket节点配置。
#### 前端应用通过WebSocket接收语音转文字后的内容，做响应的处理，比如将收到的指令丢给Dify的智能体做相关流程处理等
