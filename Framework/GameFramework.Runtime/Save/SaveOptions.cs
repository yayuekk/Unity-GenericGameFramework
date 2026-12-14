using System;
using System.IO;
using System.Text;

namespace GameFramework.Runtime.Save
{
    /// <summary>
    /// 存档模块的配置，位于 Runtime。由宿主在启动前构造一份，组合根读取后复制到模块里，
    /// 之后修改本对象不再影响已经创建的组合根。
    /// <para>
    /// 职责：只保存参数和校验，不创建文件、不持有存储。目录名相对于宿主给的持久化目录，
    /// 三端都落在 <c>persistentDataPath/Save</c> 下。
    /// </para>
    /// <para>
    /// 寿命：启动期构造一次，属于启动期长生命分配；<see cref="Key"/> 在模块构造时被复制，
    /// 调用方之后可以自己改或清零原数组。
    /// </para>
    /// <para>
    /// 线程：构造后到交给组合根之前配置，运行期只读；模块内部不读本对象。
    /// </para>
    /// </summary>
    public sealed class SaveOptions
    {
        /// <summary>密钥最小字节数。太短的密钥无法提供任何混淆效果。</summary>
        public const int MinKeyLength = 16;

        /// <summary>密钥最大字节数。超过这个长度对混淆没有额外收益，只会拖慢派生。</summary>
        public const int MaxKeyLength = 64;

        /// <summary>默认密钥的文本形式，正好 32 个 ASCII 字符。</summary>
        private const string DefaultKeyText = "GameFramework.Save::DefaultKey::1";

        /// <summary>存档子目录名，相对于宿主的持久化目录。</summary>
        private string _directoryName = "Save";

        /// <summary>单个存档文件的字节上限。</summary>
        private int _maxFileBytes = 8 * 1024 * 1024;

        /// <summary>同时在飞的写请求与已登记分节编解码器的容量提示。</summary>
        private int _slotCapacity = 16;

        /// <summary>是否对存档体做异或混淆。</summary>
        private bool _obfuscate = true;

        /// <summary>混淆和 MAC 用的密钥。模块构造时复制一份，之后两边互不影响。</summary>
        private byte[] _key = CreateDefaultKey();

        /// <summary>停后台或退出时等待写盘完成的毫秒数。</summary>
        private int _flushTimeoutMilliseconds = 3000;

        /// <summary>
        /// 存档子目录名，相对于宿主的持久化目录，默认 <c>Save</c>。不能为空、不能含路径分隔符和
        /// <c>..</c>，避免把存档写到应用目录之外。
        /// </summary>
        /// <exception cref="ArgumentException">赋值为空或含非法字符。</exception>
        public string DirectoryName
        {
            get { return _directoryName; }
            set
            {
                if (value == null)
                {
                    throw new ArgumentNullException(nameof(value));
                }

                if (value.Length == 0)
                {
                    throw new ArgumentException("存档目录名不能为空。", nameof(value));
                }

                if (value == "." || value == ".." || value.IndexOf('/') >= 0 || value.IndexOf('\\') >= 0 ||
                    value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                {
                    throw new ArgumentException("存档目录名不能含路径分隔符或非法字符。", nameof(value));
                }

                _directoryName = value;
            }
        }

        /// <summary>
        /// 单个存档文件的字节上限，默认 8 MiB。必须大于等于文件头和 MAC 的总长度，
        /// 小于这个值无法写出任何存档。
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">赋值小于 48。</exception>
        public int MaxFileBytes
        {
            get { return _maxFileBytes; }
            set
            {
                if (value < CoreMinFileBytes)
                {
                    throw new ArgumentOutOfRangeException(nameof(value), "存档文件上限至少 48 字节。");
                }

                _maxFileBytes = value;
            }
        }

        /// <summary>同时在飞的写请求与已登记分节编解码器的容量提示，默认 16，必须大于 0。</summary>
        /// <exception cref="ArgumentOutOfRangeException">赋值小于等于 0。</exception>
        public int SlotCapacity
        {
            get { return _slotCapacity; }
            set
            {
                if (value <= 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(value));
                }

                _slotCapacity = value;
            }
        }

        /// <summary>是否对存档体做异或混淆，默认 true。关闭后存档体是明文文档，只保留 MAC 和 CRC。</summary>
        public bool Obfuscate
        {
            get { return _obfuscate; }
            set { _obfuscate = value; }
        }

        /// <summary>
        /// 混淆和 MAC 用的密钥，长度必须在 <see cref="MinKeyLength"/> 到 <see cref="MaxKeyLength"/> 之间。
        /// 默认值内嵌在程序集里，只能挡手改，不是真正的加密；需要更强保护时换成从服务器下发的密钥。
        /// 不要用设备指纹派生这个密钥，否则系统备份恢复到新机后存档解不开。
        /// </summary>
        /// <exception cref="ArgumentNullException">赋值为 null。</exception>
        /// <exception cref="ArgumentException">长度超出范围。</exception>
        public byte[] Key
        {
            get { return _key; }
            set
            {
                if (value == null)
                {
                    throw new ArgumentNullException(nameof(value));
                }

                if (value.Length < MinKeyLength || value.Length > MaxKeyLength)
                {
                    throw new ArgumentException("存档密钥长度必须在 16 到 64 字节之间。", nameof(value));
                }

                _key = value;
            }
        }

        /// <summary>停后台或退出时等待写盘完成的毫秒数，默认 3000，必须大于 0。</summary>
        /// <exception cref="ArgumentOutOfRangeException">赋值小于等于 0。</exception>
        public int FlushTimeoutMilliseconds
        {
            get { return _flushTimeoutMilliseconds; }
            set
            {
                if (value <= 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(value));
                }

                _flushTimeoutMilliseconds = value;
            }
        }

        /// <summary>文件头和 MAC 的总字节数，配置上限时不能低于它。</summary>
        private const int CoreMinFileBytes = GameFramework.Save.SaveFileCodec.MinFileSize;

        /// <summary>
        /// 生成一份默认密钥。每次调用返回独立数组，调用方可以自己清零，不影响其它配置。
        /// </summary>
        /// <returns>32 字节密钥。</returns>
        public static byte[] CreateDefaultKey()
        {
            return Encoding.UTF8.GetBytes(DefaultKeyText);
        }
    }
}
