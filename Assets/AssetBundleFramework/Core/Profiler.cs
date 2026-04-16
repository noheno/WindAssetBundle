using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace AssetBundleFramework
{
    /// <summary>
    /// 分析类
    /// </summary>
    public class Profiler
    {
        /// <summary>
        /// 用于检测函数运行耗时
        /// </summary>
        private static readonly Stopwatch ms_Stopwatch = Stopwatch.StartNew();
        
        private static readonly StringBuilder ms_StringBuilder = new StringBuilder();
        
        /// <summary>
        /// 用作栈的列表
        /// </summary>
        private static readonly List<Profiler> ms_Stack = new List<Profiler>();

        private List<Profiler> m_children;
        private string m_Name;
        private int m_Level;
        private long m_Timestamp;
        private long m_Time;
        private int m_Count;

        public Profiler(string name)
        {
            m_children = null;
            m_Name = name;
            m_Level = 0;
            m_Timestamp = -1;
            m_Time = 0;
            m_Count = 0;
        }

        private Profiler(string name, int level) : this(name)
        {
            m_Level = level;
        }

        public static Profiler Create(string name)
        {
            return new Profiler(name);
        }

        /// <summary>
        /// 创建“子类”
        /// 新建一个Profiler实例，加入当前Profiler的子类列表中
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        public Profiler CreateChild(string name)
        {
            if (m_children == null)
            {
                m_children = new List<Profiler>();
            }

            Profiler profiler = new Profiler(name, m_Level + 1);
            m_children.Add(profiler);
            return profiler;
        }

        public void Reset()
        {
            m_Timestamp = -1;
            m_Time = 0;
            m_Count = 0;

            if (m_children == null)
            {
                return;
            }

            for (int i = 0; i < m_children.Count; ++i)
            {
                m_children[i].Reset();
            }
        }

        /// <summary>
        /// Profiler开始执行
        /// </summary>
        /// <exception cref="Exception">如果Profiler已开始执行，抛出异常</exception>
        public void Start()
        {
            if (m_Timestamp != -1)
            {
                throw new Exception($"{nameof(Profiler)} {nameof(Start)} error, repeat start, name: {m_Name}");
            }

            m_Timestamp = ms_Stopwatch.ElapsedTicks;
        }

        public void Restart()
        {
            Reset();
            Start();
        }

        /// <summary>
        /// Profiler结束执行
        /// </summary>
        /// <exception cref="Exception">如果Profiler未开始执行，抛出异常</exception>
        public void Stop()
        {
            if (m_Timestamp == -1)
            {
                throw new Exception($"{nameof(Profiler)} {nameof(Stop)} error, repeat stop, name: {m_Name}");
            }

            // 计算耗时
            m_Time += ms_Stopwatch.ElapsedTicks - m_Timestamp;
            // 计数+1
            m_Count += 1;
            // 重置时间戳
            m_Timestamp = -1;
        }

        /// <summary>
        /// 自定义字符串格式化
        /// </summary>
        private void Format()
        {
            // 换行
            ms_StringBuilder.AppendLine();

            for (int i = 0; i < m_Level; ++i)
            {
                // 最后一个元素为 “|--”，其余为 “|  ”
                ms_StringBuilder.Append(i < m_Level - 1 ? "|  " : "|--");
            }

            // 加入名字
            ms_StringBuilder.Append(m_Name);

            if (m_Count <= 0)
            {
                return;
            }

            ms_StringBuilder.Append(" [");
            ms_StringBuilder.Append("Count");
            ms_StringBuilder.Append(": ");
            ms_StringBuilder.Append(m_Count);
            ms_StringBuilder.Append(", ");
            ms_StringBuilder.Append("Time");
            ms_StringBuilder.Append(": ");

            // m_Time的结果为tick，转换成以下单位（F2表示保留两位小数）
            ms_StringBuilder.Append($"{(float)m_Time / TimeSpan.TicksPerMillisecond:F2}");
            ms_StringBuilder.Append("毫秒    ");

            ms_StringBuilder.Append($"{(float)m_Time / TimeSpan.TicksPerSecond:F2}");
            ms_StringBuilder.Append("秒    ");

            ms_StringBuilder.Append($"{(float)m_Time / TimeSpan.TicksPerMinute:F4}");
            ms_StringBuilder.Append("分");

            ms_StringBuilder.Append("]");
        }

        public override string ToString()
        {
            // 清空StringBuilder
            ms_StringBuilder.Clear();
            
            // 清空栈
            ms_Stack.Clear();
            
            // 将本Profiler入栈
            ms_Stack.Add(this);

            // 栈不为空
            while (ms_Stack.Count > 0)
            {
                // 栈顶元素出栈
                int index = ms_Stack.Count - 1;
                Profiler profiler = ms_Stack[index];
                ms_Stack.RemoveAt(index);

                // 栈顶元素格式化
                profiler.Format();

                // 临时列表存储children
                List<Profiler> children = profiler.m_children;
                
                // 检查每个Profiler有没有children，没有则跳过，执行下一次循环
                if (children == null)
                {
                    continue;
                }

                // 有children则全部入栈
                for (int i = children.Count - 1; i >= 0; --i)
                {
                    ms_Stack.Add(children[i]);
                }
            }

            // 返回StringBuilder的结果
            return ms_StringBuilder.ToString();
        }
    }
}