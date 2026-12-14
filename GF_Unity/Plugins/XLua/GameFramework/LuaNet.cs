using System;
using System.Text;
using GameFramework.Logging;
using GameFramework.Net;
using GameFramework.Runtime.Net;
using XLua;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 的网络入口，位于 XLua 层。补上 Runtime 网络门面无法直接映射给 Lua 的部分：
    /// <c>ReadOnlySpan&lt;byte&gt;</c> 收发、消息处理器和通道监听器接口、以及按主机和端口拼装配置对象。
    /// <para>
    /// 职责：创建 TCP/KCP/HTTP/WebSocket 通道、把 Lua 回调包装成 <see cref="INetMessageHandler"/> 和
    /// <see cref="INetChannelListener"/>、在 Lua 侧用字节数组和字符串收发。不创建网络模块，
    /// 也不在工作线程回调 Lua；所有 Lua 回调都在主拍派发时执行。
    /// </para>
    /// <para>
    /// 寿命与分配：通道、处理器和监听器由 Lua 持有对应包装，取消时注销并释放 <c>LuaFunction</c> 引用。
    /// 建连、注册和收发字符串属于冷路径，允许分配；收到的消息在跨到 Lua 前会复制成字节数组。
    /// 线程：只允许 Unity 主线程调用，没有锁。
    /// </para>
    /// </summary>
    public static class LuaNet
    {
        /// <summary>通道容量，由组合根在启动期确定。</summary>
        public static int ChannelCapacity
        {
            get { return NetService.ChannelCapacity; }
        }

        /// <summary>当前通道数量，包含连接中和已关闭但尚未释放的通道。</summary>
        public static int ChannelCount
        {
            get { return NetService.ChannelCount; }
        }

        /// <summary>建立 TCP 连接。</summary>
        /// <param name="host">服务器地址，可以是 IP 或域名。</param>
        /// <param name="port">服务器端口，1 到 65535。</param>
        /// <returns>通道包装；参数非法或容量满时返回 null。</returns>
        public static LuaNetChannel ConnectTcp(string host, int port)
        {
            TcpChannelOptions options = new TcpChannelOptions
            {
                Host = host,
                Port = port,
            };

            try
            {
                INetChannel channel = NetService.ConnectTcp(options);
                return channel == null ? null : new LuaNetChannel(channel);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return null;
            }
        }

        /// <summary>建立 KCP 连接。会话编号两端必须一致。</summary>
        /// <param name="host">服务器地址。</param>
        /// <param name="port">服务器 UDP 端口。</param>
        /// <param name="conv">KCP 会话编号，0 也是合法值。</param>
        /// <returns>通道包装；参数非法或容量满时返回 null。</returns>
        public static LuaNetChannel ConnectKcp(string host, int port, uint conv)
        {
            KcpChannelOptions options = new KcpChannelOptions
            {
                Host = host,
                Port = port,
                Conv = conv,
            };

            try
            {
                INetChannel channel = NetService.ConnectKcp(options);
                return channel == null ? null : new LuaNetChannel(channel);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return null;
            }
        }

        /// <summary>打开一个 WebSocket 通道并开始握手。结果通过通道监听器通知。</summary>
        /// <param name="url">完整的 ws 或 wss 地址。</param>
        /// <returns>通道包装；地址非法或容量满时返回 null。</returns>
        public static LuaNetChannel ConnectWebSocket(string url)
        {
            WebSocketChannelOptions options = new WebSocketChannelOptions
            {
                Url = url,
            };

            try
            {
                INetChannel channel = NetService.ConnectWebSocket(options);
                return channel == null ? null : new LuaNetChannel(channel);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return null;
            }
        }

        /// <summary>打开一个 HTTP 通道。</summary>
        /// <param name="url">完整的 http 或 https 地址。</param>
        /// <returns>通道包装；地址非法或容量满时返回 null。</returns>
        public static LuaNetChannel OpenHttp(string url)
        {
            HttpChannelOptions options = new HttpChannelOptions
            {
                Url = url,
            };

            try
            {
                INetChannel channel = NetService.OpenHttp(options);
                return channel == null ? null : new LuaNetChannel(channel);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return null;
            }
        }

        /// <summary>关闭并释放一个由本类创建的通道。</summary>
        /// <param name="channel">通道包装，可为 null；关闭后包装失效。</param>
        /// <returns>找到并关闭返回 true。</returns>
        public static bool CloseChannel(LuaNetChannel channel)
        {
            return channel != null && channel.CloseAndDispose();
        }

        /// <summary>按协议号注册 Lua 消息处理器。同一协议号重复注册返回 null。</summary>
        /// <param name="messageId">协议号，不能为 0。</param>
        /// <param name="handler">Lua 回调，参数为连接编号和字节数组，不得为 null。</param>
        /// <returns>注销凭证；注册失败时返回 null，回调引用已经释放。</returns>
        public static LuaNetHandler RegisterHandler(ushort messageId, LuaFunction handler)
        {
            if (handler == null)
            {
                Log.Warning("LuaNet.RegisterHandler 忽略空回调。");
                return null;
            }

            LuaNetHandler adapter = new LuaNetHandler(messageId, handler);
            try
            {
                if (!NetService.RegisterHandler(messageId, adapter))
                {
                    adapter.Dispose();
                    return null;
                }

                return adapter;
            }
            catch (Exception exception)
            {
                adapter.Dispose();
                Log.Error(exception);
                return null;
            }
        }

        /// <summary>按协议号注销处理器。Lua 侧应优先调用返回凭证的 Cancel。</summary>
        /// <param name="messageId">协议号。</param>
        /// <returns>注销成功返回 true。</returns>
        public static bool UnregisterHandler(ushort messageId)
        {
            return NetService.UnregisterHandler(messageId);
        }

        /// <summary>注册 Lua 通道监听器，接收连接、断开和错误事件。</summary>
        /// <param name="handler">
        /// Lua 回调，参数依次为事件类型、通道类型、连接编号和说明文本；说明文本可能为 null。
        /// 不得为 null。
        /// </param>
        /// <returns>注销凭证；注册失败时返回 null，回调引用已经释放。</returns>
        public static LuaNetListener RegisterListener(LuaFunction handler)
        {
            if (handler == null)
            {
                Log.Warning("LuaNet.RegisterListener 忽略空回调。");
                return null;
            }

            LuaNetListener adapter = new LuaNetListener(handler);
            try
            {
                if (!NetService.RegisterListener(adapter))
                {
                    adapter.Dispose();
                    return null;
                }

                return adapter;
            }
            catch (Exception exception)
            {
                adapter.Dispose();
                Log.Error(exception);
                return null;
            }
        }
    }

    /// <summary>
    /// Lua 持有的网络通道，位于 XLua 层。把 <c>ReadOnlySpan&lt;byte&gt;</c> 收发换成字节数组和字符串。
    /// <para>
    /// 寿命：由 <see cref="LuaNet"/> 创建并交给 Lua；<see cref="Dispose"/> 释放底层通道的缓冲和线程。
    /// 包装不拥有通道的所有权以外的东西，重复 Dispose 是空操作。
    /// </para>
    /// <para>线程：只允许 Unity 主线程构造和释放；发送可跨线程，但本包装只能主线程调用。</para>
    /// </summary>
    public sealed class LuaNetChannel : IDisposable
    {
        /// <summary>底层通道。释放后为 null。</summary>
        private INetChannel _channel;

        /// <summary>创建包装。只由 <see cref="LuaNet"/> 调用。</summary>
        /// <param name="channel">底层通道，不得为 null，本类型取得所有权。</param>
        internal LuaNetChannel(INetChannel channel)
        {
            _channel = channel;
        }

        /// <summary>通道实例编号，断开后不复用。</summary>
        public int ConnectionId
        {
            get { return _channel == null ? 0 : _channel.ConnectionId; }
        }

        /// <summary>
        /// 通道类型的整数值，与 C# <see cref="NetChannelKind"/> 的取值一致。
        /// xLua 会把枚举推成 userdata，Lua 侧比较和格式化都会失败，所以在这里转成整数。
        /// </summary>
        public int Kind
        {
            get { return _channel == null ? (int)NetChannelKind.Tcp : (int)_channel.Kind; }
        }

        /// <summary>通道当前状态的整数值，与 C# <see cref="NetChannelState"/> 的取值一致。</summary>
        public int State
        {
            get { return _channel == null ? (int)NetChannelState.Closed : (int)_channel.State; }
        }

        /// <summary>通道是否处于已连接状态。</summary>
        public bool IsConnected
        {
            get { return _channel != null && _channel.State == NetChannelState.Connected; }
        }

        /// <summary>底层通道，只给同层 RPC 桥使用。</summary>
        internal INetChannel Inner
        {
            get { return _channel; }
        }

        /// <summary>按协议号发送字节数组。调用返回后 Lua 可以复用或丢弃数组。</summary>
        /// <param name="messageId">协议号，不能为 0。</param>
        /// <param name="body">消息体，可为 null 表示空消息。</param>
        /// <returns>成功进入发送队列返回 true。</returns>
        public bool Send(ushort messageId, byte[] body)
        {
            INetChannel channel = _channel;
            if (channel == null)
            {
                return false;
            }

            return body == null
                ? channel.Send(messageId, ReadOnlySpan<byte>.Empty)
                : channel.Send(messageId, new ReadOnlySpan<byte>(body));
        }

        /// <summary>按协议号发送 UTF-8 字符串。每次调用都会分配一份字节。</summary>
        /// <param name="messageId">协议号，不能为 0。</param>
        /// <param name="body">消息文本，可为 null 表示空消息。</param>
        /// <returns>成功进入发送队列返回 true。</returns>
        public bool SendString(ushort messageId, string body)
        {
            if (string.IsNullOrEmpty(body))
            {
                return Send(messageId, Array.Empty<byte>());
            }

            return Send(messageId, Encoding.UTF8.GetBytes(body));
        }

        /// <summary>把批量缓冲里的消息立即编码成一个帧放进发送队列。</summary>
        public void Flush()
        {
            _channel?.Flush();
        }

        /// <summary>请求关闭通道，不释放底层资源；释放请调用 <see cref="Dispose"/>。</summary>
        public void Close()
        {
            _channel?.Close();
        }

        /// <summary>关闭并释放底层通道。重复调用是空操作。</summary>
        public void Dispose()
        {
            INetChannel channel = _channel;
            _channel = null;
            if (channel == null)
            {
                return;
            }

            try
            {
                channel.Close();
                channel.Dispose();
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
        }

        /// <summary>关闭并释放通道，释放后包装不可再用。</summary>
        /// <returns>确实释放了一个通道返回 true。</returns>
        internal bool CloseAndDispose()
        {
            bool had = _channel != null;
            Dispose();
            return had;
        }
    }

    /// <summary>
    /// Lua 消息处理器的注销凭证，位于 XLua 层，同时实现 <see cref="INetMessageHandler"/>。
    /// <para>
    /// 寿命：由 <see cref="LuaNet.RegisterHandler"/> 创建；<see cref="Cancel"/> 注销并按协议号释放 Lua 引用。
    /// 线程：只在主拍回调，没有锁。
    /// </para>
    /// </summary>
    public sealed class LuaNetHandler : INetMessageHandler, IDisposable
    {
        /// <summary>注册的协议号。</summary>
        private readonly ushort _messageId;

        /// <summary>回调参数数组，处理多条消息时复用，避免每次都分配。</summary>
        private readonly object[] _args;

        /// <summary>Lua 回调；注销后为 null。</summary>
        private LuaFunction _handler;

        /// <summary>创建处理器。</summary>
        /// <param name="messageId">协议号。</param>
        /// <param name="handler">Lua 回调，不得为 null，本类型取得所有权。</param>
        internal LuaNetHandler(ushort messageId, LuaFunction handler)
        {
            _messageId = messageId;
            _handler = handler;
            _args = new object[2];
        }

        /// <summary>收到一条消息：复制消息体后调用 Lua(连接编号, 字节数组)。</summary>
        /// <param name="message">消息视图，只在回调期间有效。</param>
        void INetMessageHandler.OnNetMessage(in NetMessageView message)
        {
            if (!LuaBridge.IsAlive)
            {
                return;
            }

            LuaFunction handler = _handler;
            if (handler == null)
            {
                return;
            }

            ReadOnlySpan<byte> body = message.Body;
            _args[0] = message.ConnectionId;
            _args[1] = body.Length == 0 ? null : body.ToArray();
            handler.Call(_args);
        }

        /// <summary>注销处理器并释放 Lua 回调引用。重复调用是空操作。</summary>
        public void Cancel()
        {
            if (_handler == null)
            {
                return;
            }

            NetService.UnregisterHandler(_messageId);
            Dispose();
        }

        /// <summary>只释放 Lua 回调引用，不注销处理器；由 <see cref="Cancel"/> 和注册失败路径调用。</summary>
        public void Dispose()
        {
            LuaBridge.Release(ref _handler);
        }
    }

    /// <summary>
    /// Lua 通道监听器的注销凭证，位于 XLua 层，同时实现 <see cref="INetChannelListener"/>。
    /// <para>
    /// 寿命：由 <see cref="LuaNet.RegisterListener"/> 创建；<see cref="Cancel"/> 注销并释放 Lua 引用。
    /// 线程：只在主拍回调，没有锁。
    /// </para>
    /// </summary>
    public sealed class LuaNetListener : INetChannelListener, IDisposable
    {
        /// <summary>回调参数数组，处理多条事件时复用。</summary>
        private readonly object[] _args;

        /// <summary>Lua 回调；注销后为 null。</summary>
        private LuaFunction _handler;

        /// <summary>创建监听器。</summary>
        /// <param name="handler">Lua 回调，不得为 null，本类型取得所有权。</param>
        internal LuaNetListener(LuaFunction handler)
        {
            _handler = handler;
            _args = new object[4];
        }

        /// <summary>收到一条通道事件：调用 Lua(事件类型, 通道类型, 连接编号, 说明)。</summary>
        /// <param name="channelEvent">通道事件，只在回调期间有效。</param>
        void INetChannelListener.OnChannelEvent(in NetChannelEvent channelEvent)
        {
            if (!LuaBridge.IsAlive)
            {
                return;
            }

            LuaFunction handler = _handler;
            if (handler == null)
            {
                return;
            }

            string detail = channelEvent.Detail;
            if (detail == null && channelEvent.Error != null)
            {
                detail = channelEvent.Error.Message;
            }

            _args[0] = (int)channelEvent.Kind;
            _args[1] = (int)channelEvent.Channel;
            _args[2] = channelEvent.ConnectionId;
            _args[3] = detail;
            handler.Call(_args);
        }

        /// <summary>注销监听器并释放 Lua 回调引用。重复调用是空操作。</summary>
        public void Cancel()
        {
            if (_handler == null)
            {
                return;
            }

            NetService.UnregisterListener(this);
            Dispose();
        }

        /// <summary>只释放 Lua 回调引用，不注销监听器；由 <see cref="Cancel"/> 和注册失败路径调用。</summary>
        public void Dispose()
        {
            LuaBridge.Release(ref _handler);
        }
    }
}
