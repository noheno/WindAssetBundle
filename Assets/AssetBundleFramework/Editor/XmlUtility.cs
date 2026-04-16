using System;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Serialization;

namespace AssetBundleFramework
{
    public static class XmlUtility
    {
        public static UTF8Encoding UTF8 = new UTF8Encoding(false);

        public static bool Save<T>(string fileName, T data)
        {
            if (File.Exists(fileName))
                File.Delete(fileName);

            FileStream stream = File.Open(fileName, FileMode.Create, FileAccess.Write);
            //去掉命名空间
            XmlSerializerNamespaces ns = new XmlSerializerNamespaces();
            ns.Add("", "");
            XmlSerializer serializer = new XmlSerializer(typeof(T));
            XmlTextWriter writer = new XmlTextWriter(stream, UTF8);
            writer.Formatting = Formatting.Indented;
            serializer.Serialize(writer, data, ns);
            writer.Close();
            stream.Close();
            return true;
        }

        /// <summary>
        /// 读XML文件，并将其转换为对象返回
        /// </summary>
        /// <param name="fileName">文件路径！不是文件名！这里作者形参写错了</param>
        /// <typeparam name="T">泛型T，必须为类</typeparam>
        /// <returns>返回的是反序列化的泛型实例</returns>
        public static T Read<T>(string fileName) where T : class
        {
            FileStream stream = null;
            if (!File.Exists(fileName))
            {
                return default(T);  // default(T)表示：T为class，返回null（T为值类型则返回0）
            }

            try
            {
                // 创建XML序列化管理器
                XmlSerializer serializer = new XmlSerializer(typeof(T));
                
                // 1. 打开指定文件名的文件
                stream = File.OpenRead(fileName);
                
                // 2. 创建XML文件读取器
                XmlReader reader = XmlReader.Create(stream);
                
                // 3. 反序列化：文件 -> 对象
                T instance = (T)serializer.Deserialize(reader);
                
                // 4. 关闭文件流
                stream.Close();
                
                // 返回泛型实例
                return instance;
            }
            catch
            {
                if (stream != null)
                    stream.Close();
                return default(T);
            }
        }

        public static string ObjectToString(Object obj)
        {
            MemoryStream stream = new MemoryStream();
            XmlSerializer serializer = new XmlSerializer(obj.GetType());
            XmlTextWriter writer = new XmlTextWriter(stream, UTF8);
            writer.Formatting = Formatting.Indented;

            serializer.Serialize(writer, obj);

            stream.Seek(0, SeekOrigin.Begin);
            StreamReader sr = new StreamReader(stream);
            string xmlString = sr.ReadToEnd();
            sr.Close();

            return xmlString;
        }

        public static T StringToObject<T>(string text) where T : class
        {
            byte[] byteArray = UTF8.GetBytes(text);
            MemoryStream stream = new MemoryStream(byteArray);

            XmlSerializer serializer = new XmlSerializer(typeof(T));
            return (T)serializer.Deserialize(stream);
        }
    }
}
