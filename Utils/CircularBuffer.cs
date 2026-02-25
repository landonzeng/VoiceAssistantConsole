namespace VoiceAssistantConsoleApp.Utils
{
    /// <summary>
    /// 循环缓冲区（用于保存唤醒前的音频）
    /// </summary>
    public class CircularBuffer
    {
        private readonly byte[] _buffer;
        private int _writePosition;
        private int _dataLength;
        private readonly object _lock = new object();

        public CircularBuffer(int size)
        {
            if (size <= 0)
                throw new ArgumentException("Buffer size must be positive", nameof(size));

            _buffer = new byte[size];
            _writePosition = 0;
            _dataLength = 0;
        }

        /// <summary>
        /// 写入数据
        /// </summary>
        public void Write(byte[] data, int offset, int count)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));

            if (offset < 0 || count < 0 || offset + count > data.Length)
                throw new ArgumentException("Invalid offset or count");

            lock (_lock)
            {
                for (int i = 0; i < count; i++)
                {
                    _buffer[_writePosition] = data[offset + i];
                    _writePosition = (_writePosition + 1) % _buffer.Length;

                    if (_dataLength < _buffer.Length)
                    {
                        _dataLength++;
                    }
                }
            }
        }

        /// <summary>
        /// 转换为数组
        /// </summary>
        public byte[] ToArray()
        {
            lock (_lock)
            {
                if (_dataLength == 0)
                {
                    return Array.Empty<byte>();
                }

                byte[] result = new byte[_dataLength];

                if (_dataLength < _buffer.Length)
                {
                    // 缓冲区未满
                    Array.Copy(_buffer, 0, result, 0, _dataLength);
                }
                else
                {
                    // 缓冲区已满，需要按正确顺序读取
                    int firstPartLength = _buffer.Length - _writePosition;
                    Array.Copy(_buffer, _writePosition, result, 0, firstPartLength);
                    Array.Copy(_buffer, 0, result, firstPartLength, _writePosition);
                }

                return result;
            }
        }

        /// <summary>
        /// 清空缓冲区
        /// </summary>
        public void Clear()
        {
            lock (_lock)
            {
                _writePosition = 0;
                _dataLength = 0;
                Array.Clear(_buffer, 0, _buffer.Length);
            }
        }

        /// <summary>
        /// 获取当前数据长度
        /// </summary>
        public int Length
        {
            get
            {
                lock (_lock)
                {
                    return _dataLength;
                }
            }
        }
    }
}
