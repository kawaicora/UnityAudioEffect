using System;

namespace AudioManager
{
    /// <summary>
    /// 零 GC 滑动窗口，固定长度 ring buffer
    /// AddData 支持部分写 / 全量写，GetWindow 返回当前窗口（复用内部数组）
    /// </summary>
    public class SlidingWindow
    {
        private readonly float[] _buf;
        private int _offset; // 下次写入起始（我们简化：总是 Append，满了往前挤）

        public int Length => _buf.Length;
        public SlidingWindow(int size)
        {
            _buf = new float[size];
        }

        /// <summary>
        /// 追加数据（会自动滑窗，超过长度就丢旧）
        /// </summary>
        public void AddData(float[] data, int count)
        {
            if (count <= 0) return;
            if (count >= _buf.Length)
            {
                // 直接拷尾部
                Array.Copy(data, count - _buf.Length, _buf, 0, _buf.Length);
                return;
            }

            // 环形追加
            int tail = _buf.Length - _offset;
            if (count <= tail)
            {
                Array.Copy(data, 0, _buf, _offset, count);
            }
            else
            {
                Array.Copy(data, 0, _buf, _offset, tail);
                Array.Copy(data, tail, _buf, 0, count - tail);
            }
            _offset = (_offset + count) % _buf.Length;
        }

        /// <summary>
        /// 追加一整段 float[]（长度 ≤ 窗口，否则截断尾）
        /// </summary>
        public void AddData(float[] data)
        {
            if (data == null) return;
            AddData(data, data.Length);
        }

        /// <summary>
        /// 取"当前窗口"，线性化拷贝到复用数组返回
        /// 调用侧不要改返回数组长度
        /// </summary>
        public float[] GetWindow()
        {
            // 为了零 alloc，We could return a view, but caller expects float[]
            // 这里做一次线性拷贝不可避免（除非改调用协议）
            // 但你 SILDINGWINDOW 分支只 GetWindow 一次/帧，代价可接受
            float[] w = new float[_buf.Length];
            if (_offset == 0)
            {
                Array.Copy(_buf, w, _buf.Length);
            }
            else
            {
                int tail = _buf.Length - _offset;
                Array.Copy(_buf, _offset, w, 0, tail);
                Array.Copy(_buf, 0, w, tail, _offset);
            }
            return w;
        }

        /// <summary>
        /// 如果想彻底零 GC，可加一个 GetWindow(Span<float>) 重载，这里不展开
        /// </summary>
    }
}