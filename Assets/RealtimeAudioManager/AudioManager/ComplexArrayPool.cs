// 复数数组对象池
using System.Collections.Generic;
using System.Numerics;
namespace AudioManager
{
    /// <summary>
    /// 复数数组对象池。
    /// 用于复用 Complex[] 数组以减少内存分配。
    /// </summary>
    public class ComplexArrayPool
    {
        private Queue<Complex[]> _pool;
        private int _arraySize;
        private int _maxSize;  // 手动跟踪最大大小

        /// <summary>
        /// 初始化 ComplexArrayPool 类的新实例。
        /// </summary>
        /// <param name="arraySize">每个数组的大小。</param>
        /// <param name="poolSize">池的初始和最大容量。</param>
        public ComplexArrayPool(int arraySize, int poolSize)
        {
            _arraySize = arraySize;
            _maxSize = poolSize;  // 设置最大池大小
            _pool = new Queue<Complex[]>(poolSize);
            for (int i = 0; i < poolSize; i++)
            {
                _pool.Enqueue(new Complex[arraySize]);
            }
        }

        /// <summary>
        /// 从池中租用一个数组。
        /// </summary>
        /// <returns>复数数组。</returns>
        public Complex[] Rent()
        {
            if (_pool.Count > 0)
            {
                return _pool.Dequeue();
            }
            return new Complex[_arraySize]; // 如果池为空则分配新数组
        }

        /// <summary>
        /// 将数组归还给池。
        /// </summary>
        /// <param name="array">要归还的数组。</param>
        public void Return(Complex[] array)
        {
            if (_pool.Count < _maxSize)  // 检查池是否已满
            {
                _pool.Enqueue(array);
            }
        }
    }
}