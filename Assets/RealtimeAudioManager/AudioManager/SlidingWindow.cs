
using System;

namespace AudioManager
{
    /// <summary>
    /// 实现滑动窗口缓冲区的类。
    /// 用于存储和管理固定大小的音频数据窗口，支持FIFO（先进先出）操作。
    /// </summary>
    public class SlidingWindow
    {
        private int windowSize;
        private float[] window;
        private int currentIndex;

        /// <summary>
        /// 获取窗口大小。
        /// </summary>
        public int WindowSize
        {
            get { return windowSize; }
        }

        /// <summary>
        /// 初始化 SlidingWindow 类的新实例。
        /// </summary>
        /// <param name="size">窗口大小。</param>
        public SlidingWindow(int size)
        {
            windowSize = size;
            window = new float[windowSize];
            currentIndex = 0;

            // 初始化窗口数据为 0
            for (int i = 0; i < windowSize; i++)
            {
                window[i] = 0;
            }
        }

        /// <summary>
        /// 向窗口添加新数据。
        /// 如果数据超出剩余空间，将移动现有数据以腾出空间（FIFO）。
        ///此方法假定输入数组完全有效。
        /// </summary>
        /// <param name="newData">要添加的新数据数组。</param>
        public void AddData(float[] newData)
        {
            if (newData == null) return;
            AddData(newData, newData.Length);
        }

        /// <summary>
        /// 向窗口添加指定长度的新数据。
        /// 优化用于减少GC，允许传递复用数组。
        /// </summary>
        /// <param name="newData">包含新数据的数组。</param>
        /// <param name="length">数组中有效数据的长度。</param>
        public void AddData(float[] newData, int length)
        {
            if (length <= 0) return;
            int newDataLength = length;

            if (currentIndex + newDataLength <= windowSize)
            {
                Array.Copy(newData, 0, window, currentIndex, newDataLength);
                currentIndex += newDataLength;
            }
            else
            {
                int shiftAmount = Math.Min(newDataLength, windowSize);
                Array.Copy(window, shiftAmount, window, 0, windowSize - shiftAmount);
                int remainingSpace = windowSize - shiftAmount;
                Array.Copy(newData, 0, window, remainingSpace, Math.Min(shiftAmount, newDataLength));
                currentIndex = windowSize;
            }
        }

        /// <summary>
        /// 获取当前窗口数据。
        /// </summary>
        /// <returns>当前窗口的内部缓冲区引用。</returns>
        /// <remarks>
        /// 优化：直接返回内部缓冲区以避免 GC 分配。
        /// 调用者不得修改此数组的内容，除非确定没有其他读取者。
        /// </remarks>
        public float[] GetWindow()
        {
            return window;
        }
    }
}
