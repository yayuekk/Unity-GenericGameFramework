using System;
using System.Collections.Generic;
using System.IO;
using GameFramework.Logging;

namespace GameFramework.Runtime.Save
{
    /// <summary>
    /// 基于 <c>System.IO</c> 的存档存储实现，位于 Runtime。Android、iOS 和鸿蒙在 Unity 下都能直接用 BCL 文件 API
    /// 访问应用沙箱，所以这一份实现覆盖三端，不需要平台条件编译。
    /// <para>
    /// 职责：在构造时创建存档目录，之后按文件名提供存在判断、整文件读写、前缀读取、删除和列表。
    /// 每次写入都在返回前调用 <c>FileStream.Flush(true)</c> 落盘；失败只写日志并返回 false，不抛异常。
    /// </para>
    /// <para>
    /// 寿命：由存档模块在启动期创建并持有，目录字符串和路径拼接结果属于启动期长生命分配；
    /// 每次读写按需创建 <see cref="FileStream"/> 与缓冲，属于冷路径分配，操作结束即释放。
    /// </para>
    /// <para>
    /// 线程：所有成员都可以从主拍或工作线程调用，没有锁；同一文件同时读写由 <see cref="FileShare"/> 和
    /// 存档模块的「同一槽位只允许一个写在飞」约束保证，不依赖文件锁。
    /// </para>
    /// </summary>
    public sealed class FileSaveStorage : ISaveStorage
    {
        /// <summary>存档目录绝对路径。构造时算好，之后只读。</summary>
        private readonly string _directoryPath;

        /// <summary>目录是否创建成功。为 false 时所有写入都直接返回 false。</summary>
        private readonly bool _isAvailable;

        /// <summary>
        /// 在指定目录上创建存储。目录不存在时创建，失败只写 Error 日志并把 <see cref="IsAvailable"/> 置为 false，
        /// 不向调用方抛出。
        /// </summary>
        /// <param name="directoryPath">存档目录绝对路径，不得为 null 或空。</param>
        /// <exception cref="ArgumentNullException"><paramref name="directoryPath"/> 为 null。</exception>
        /// <exception cref="ArgumentException"><paramref name="directoryPath"/> 为空。</exception>
        public FileSaveStorage(string directoryPath)
        {
            if (directoryPath == null)
            {
                throw new ArgumentNullException(nameof(directoryPath));
            }

            if (directoryPath.Length == 0)
            {
                throw new ArgumentException("存档目录不能为空。", nameof(directoryPath));
            }

            _directoryPath = directoryPath;
            try
            {
                Directory.CreateDirectory(directoryPath);
                _isAvailable = true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                                              exception is NotSupportedException || exception is ArgumentException)
            {
                _isAvailable = false;
                Log.Error("存档目录不可用：" + directoryPath);
                Log.Error(exception);
            }
        }

        /// <summary>存档目录绝对路径。</summary>
        public string DirectoryPath
        {
            get { return _directoryPath; }
        }

        /// <summary>目录是否可用。为 false 时读写都会失败，调用方应提示玩家检查存储权限和剩余空间。</summary>
        public bool IsAvailable
        {
            get { return _isAvailable; }
        }

        /// <summary>判断文件是否存在。不存在或属性读取失败都返回 false，不写日志。</summary>
        /// <param name="fileName">相对文件名，不得为 null。</param>
        /// <returns>存在返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="fileName"/> 为 null。</exception>
        public bool Exists(string fileName)
        {
            if (fileName == null)
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            try
            {
                return File.Exists(Combine(fileName));
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                                              exception is NotSupportedException || exception is ArgumentException)
            {
                Log.Warning("读取存档文件是否存在失败：" + fileName);
                Log.Error(exception);
                return false;
            }
        }

        /// <summary>
        /// 读取整个文件。文件长度超过上限时直接返回 false，不为其分配内存。
        /// </summary>
        /// <param name="fileName">相对文件名，不得为 null。</param>
        /// <param name="maxBytes">允许读取的最大字节数，必须大于 0。</param>
        /// <param name="data">读到的字节；失败时为 null。归调用方所有。</param>
        /// <returns>读取成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="fileName"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> 小于等于 0。</exception>
        public bool TryRead(string fileName, int maxBytes, out byte[]? data)
        {
            if (fileName == null)
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            if (maxBytes <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxBytes));
            }

            data = null;
            string path = Combine(fileName);
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096, FileOptions.None))
                {
                    long fileLength = stream.Length;
                    if (fileLength < 0 || fileLength > maxBytes)
                    {
                        return false;
                    }

                    if (fileLength == 0)
                    {
                        data = Array.Empty<byte>();
                        return true;
                    }

                    byte[] buffer = new byte[(int)fileLength];
                    int read = 0;
                    while (read < buffer.Length)
                    {
                        int current = stream.Read(buffer, read, buffer.Length - read);
                        if (current <= 0)
                        {
                            break;
                        }

                        read += current;
                    }

                    if (read != buffer.Length)
                    {
                        return false;
                    }

                    data = buffer;
                    return true;
                }
            }
            catch (Exception exception) when (exception is FileNotFoundException || exception is DirectoryNotFoundException)
            {
                return false;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                                              exception is NotSupportedException || exception is ArgumentException)
            {
                Log.Warning("读取存档文件失败：" + fileName);
                Log.Error(exception);
                return false;
            }
        }

        /// <summary>
        /// 只读取文件开头指定字节数。文件比要求短时返回实际读到的部分，用于读文件头而不加载整个存档。
        /// </summary>
        /// <param name="fileName">相对文件名，不得为 null。</param>
        /// <param name="length">要读取的字节数，必须大于 0。</param>
        /// <param name="data">读到的字节；文件不存在或读失败时为 null。归调用方所有。</param>
        /// <returns>至少读到 1 个字节返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="fileName"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> 小于等于 0。</exception>
        public bool TryReadPrefix(string fileName, int length, out byte[]? data)
        {
            if (fileName == null)
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            if (length <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(length));
            }

            data = null;
            string path = Combine(fileName);
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096, FileOptions.None))
                {
                    byte[] buffer = new byte[length];
                    int read = 0;
                    while (read < buffer.Length)
                    {
                        int current = stream.Read(buffer, read, buffer.Length - read);
                        if (current <= 0)
                        {
                            break;
                        }

                        read += current;
                    }

                    if (read == 0)
                    {
                        return false;
                    }

                    if (read < buffer.Length)
                    {
                        byte[] trimmed = new byte[read];
                        Array.Copy(buffer, trimmed, read);
                        data = trimmed;
                        return true;
                    }

                    data = buffer;
                    return true;
                }
            }
            catch (Exception exception) when (exception is FileNotFoundException || exception is DirectoryNotFoundException)
            {
                return false;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                                              exception is NotSupportedException || exception is ArgumentException)
            {
                Log.Warning("读取存档文件头失败：" + fileName);
                Log.Error(exception);
                return false;
            }
        }

        /// <summary>
        /// 写入整个文件并落盘。目录不可用时直接返回 false；写入失败会把异常写进日志。
        /// </summary>
        /// <param name="fileName">相对文件名，不得为 null。</param>
        /// <param name="data">要写入的字节，不得为 null。</param>
        /// <param name="length">要写入的字节数，不得超过 <paramref name="data"/> 的长度。</param>
        /// <returns>写入并刷盘成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="fileName"/> 或 <paramref name="data"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> 小于 0 或超过数组长度。</exception>
        public bool TryWrite(string fileName, byte[] data, int length)
        {
            if (fileName == null)
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            if (length < 0 || length > data.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(length));
            }

            if (!_isAvailable)
            {
                Log.Warning("存档目录不可用，写入被跳过：" + fileName);
                return false;
            }

            string path = Combine(fileName);
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.None))
                {
                    stream.Write(data, 0, length);
                    stream.Flush(true);
                }

                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                                              exception is NotSupportedException || exception is ArgumentException)
            {
                Log.Error("写入存档文件失败：" + fileName);
                Log.Error(exception);
                return false;
            }
        }

        /// <summary>删除文件。文件本来就不存在视为成功，失败只写日志。</summary>
        /// <param name="fileName">相对文件名，不得为 null。</param>
        /// <returns>删除成功或文件不存在返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="fileName"/> 为 null。</exception>
        public bool TryDelete(string fileName)
        {
            if (fileName == null)
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            string path = Combine(fileName);
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                                              exception is NotSupportedException || exception is ArgumentException)
            {
                Log.Error("删除存档文件失败：" + fileName);
                Log.Error(exception);
                return false;
            }
        }

        /// <summary>
        /// 列出目录下的全部文件名，先清空目标列表。目录不可用或读取失败时返回空列表，不抛异常。
        /// </summary>
        /// <param name="destination">目标列表，不得为 null。</param>
        /// <exception cref="ArgumentNullException"><paramref name="destination"/> 为 null。</exception>
        public void ListFileNames(List<string> destination)
        {
            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            destination.Clear();
            if (!_isAvailable)
            {
                return;
            }

            try
            {
                string[] files = Directory.GetFiles(_directoryPath);
                for (int i = 0; i < files.Length; i++)
                {
                    string name = Path.GetFileName(files[i]);
                    if (name.Length > 0)
                    {
                        destination.Add(name);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                                              exception is NotSupportedException || exception is ArgumentException)
            {
                Log.Warning("列出存档目录失败：" + _directoryPath);
                Log.Error(exception);
                destination.Clear();
            }
        }

        /// <summary>取文件长度。文件不存在或属性读取失败返回 false。</summary>
        /// <param name="fileName">相对文件名，不得为 null。</param>
        /// <param name="length">文件字节数；失败时为 0。</param>
        /// <returns>取到长度返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="fileName"/> 为 null。</exception>
        public bool TryGetLength(string fileName, out long length)
        {
            if (fileName == null)
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            length = 0L;
            try
            {
                FileInfo info = new FileInfo(Combine(fileName));
                if (!info.Exists)
                {
                    return false;
                }

                length = info.Length;
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                                              exception is NotSupportedException || exception is ArgumentException)
            {
                Log.Warning("读取存档文件长度失败：" + fileName);
                Log.Error(exception);
                return false;
            }
        }

        /// <summary>把相对文件名拼成存档目录下的完整路径。</summary>
        /// <param name="fileName">相对文件名，不得为 null。</param>
        /// <returns>完整路径。</returns>
        private string Combine(string fileName)
        {
            return Path.Combine(_directoryPath, fileName);
        }
    }
}
