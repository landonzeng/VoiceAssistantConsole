using NAudio.Wave;
using NAudio.Lame;
using Serilog;

namespace VoiceAssistantConsoleApp.Services
{
    /// <summary>
    /// 音频处理服务
    /// </summary>
    public class AudioService : IDisposable
    {
        private readonly int _sampleRate;
        private readonly int _bitsPerSample;
        private readonly int _channels;
        private readonly int _mp3BitRate;
        private bool _disposed;

        public AudioService(
            int sampleRate = 16000,
            int bitsPerSample = 16,
            int channels = 1,
            int mp3BitRate = 64)
        {
            _sampleRate = sampleRate;
            _bitsPerSample = bitsPerSample;
            _channels = channels;
            _mp3BitRate = mp3BitRate;
        }

        /// <summary>
        /// 将 WAV 转换为 MP3
        /// </summary>
        public async Task<string?> ConvertWavToMp3Async(string wavFilePath, CancellationToken cancellationToken = default)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(AudioService));

            return await Task.Run(() =>
            {
                string mp3FilePath = Path.Combine(
                    Path.GetTempPath(),
                    $"voice_{Guid.NewGuid()}.mp3"
                );

                WaveFileReader? reader = null;
                LameMP3FileWriter? writer = null;

                try
                {
                    // 检查文件是否存在
                    if (!File.Exists(wavFilePath))
                    {
                        Log.Error("WAV 文件不存在: {FilePath}", wavFilePath);
                        return null;
                    }

                    // 等待文件释放（最多尝试3次）
                    for (int attempt = 0; attempt < 3; attempt++)
                    {
                        try
                        {
                            using (var testStream = File.Open(wavFilePath, FileMode.Open, FileAccess.Read, FileShare.None))
                            {
                                break;
                            }
                        }
                        catch (IOException)
                        {
                            if (attempt < 2)
                            {
                                Log.Warning("WAV 文件被占用，等待释放... (尝试 {Attempt}/3)", attempt + 1);
                                Thread.Sleep(500);
                            }
                            else
                            {
                                Log.Error("WAV 文件仍被占用，无法转换");
                                return null;
                            }
                        }
                    }

                    // 检查取消
                    cancellationToken.ThrowIfCancellationRequested();

                    // 开始转换
                    reader = new WaveFileReader(wavFilePath);
                    writer = new LameMP3FileWriter(mp3FilePath, reader.WaveFormat, _mp3BitRate);

                    // 复制数据
                    byte[] buffer = new byte[reader.WaveFormat.AverageBytesPerSecond];
                    int bytesRead;

                    while ((bytesRead = reader.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        writer.Write(buffer, 0, bytesRead);
                    }

                    writer.Flush();

                    Log.Information("MP3 转换完成: {Size} KB", new FileInfo(mp3FilePath).Length / 1024.0);
                    return mp3FilePath;
                }
                catch (OperationCanceledException)
                {
                    Log.Warning("MP3 转换已取消");

                    // 删除不完整的文件
                    if (File.Exists(mp3FilePath))
                    {
                        try { File.Delete(mp3FilePath); } catch { }
                    }

                    throw;
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "MP3 转换错误");

                    // 删除可能创建的不完整文件
                    if (File.Exists(mp3FilePath))
                    {
                        try { File.Delete(mp3FilePath); } catch { }
                    }

                    return null;
                }
                finally
                {
                    try { reader?.Dispose(); } catch (Exception ex) { Log.Warning(ex, "释放 reader 错误"); }
                    try { writer?.Dispose(); } catch (Exception ex) { Log.Warning(ex, "释放 writer 错误"); }
                }
            }, cancellationToken);
        }

        /// <summary>
        /// 计算音频 RMS（均方根）值
        /// </summary>
        public static float CalculateRMS(byte[] buffer, int bytesRecorded)
        {
            if (buffer == null || bytesRecorded <= 0)
                return 0;

            float sum = 0;
            int sampleCount = bytesRecorded / 2;

            for (int i = 0; i < bytesRecorded - 1; i += 2)
            {
                short sample = (short)((buffer[i + 1] << 8) | buffer[i]);
                float normalized = sample / 32768f;
                sum += normalized * normalized;
            }

            return sampleCount > 0 ? (float)Math.Sqrt(sum / sampleCount) : 0;
        }

        /// <summary>
        /// 删除临时文件（带重试）
        /// </summary>
        public static void DeleteTempFile(string? filePath, string fileType, int maxRetries = 3)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                return;
            }

            for (int i = 0; i < maxRetries; i++)
            {
                try
                {
                    File.Delete(filePath);
                    Log.Information("已删除临时 {FileType} 文件", fileType);
                    return;
                }
                catch (Exception ex)
                {
                    if (i < maxRetries - 1)
                    {
                        Thread.Sleep(300);
                    }
                    else
                    {
                        Log.Warning(ex, "删除 {FileType} 文件失败", fileType);
                    }
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            GC.SuppressFinalize(this);
        }
    }
}
