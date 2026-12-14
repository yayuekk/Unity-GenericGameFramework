using System;
using System.Collections.Generic;
using System.Reflection;
using GameFramework.Diagnostics;
using GameFramework.Logging;
using GameFramework.Runtime.Async;
using GameFramework.Runtime.Diagnostics;
using GameFramework.Runtime.Event;
using GameFramework.Runtime.Net;
using GameFramework.Runtime.Pool;
using GameFramework.Runtime.Tag;
using GameFramework.Runtime.Time;
using GameFramework.Save;
using GameFramework.Time;
using GameFramework.Timer;
using GameFramework.Unity.Audio;
using GameFramework.Unity.Coroutine;
using GameFramework.Unity.Lua;
using GameFramework.Unity.Resource;
using GameFramework.Unity.Scene;
using GameFramework.Unity.UI;
using XLua;

namespace GameFramework.XLua
{
    /// <summary>
    /// xLua 绑定白名单，位于 XLua 层。登记 Lua 业务真正要调用的 Runtime 模块静态类、Unity 层服务静态类、
    /// 日志门面和 XLua 层的 Lua 桥；Core 原语、模块实现类、xLua 自身类型都不进白名单。
    /// <para>
    /// 使用方式：在编辑器菜单执行 <c>XLua/Generate Code</c>，生成器把包装代码写到
    /// <c>Assets/Plugins/XLua/Gen</c>（由 <c>XLuaGenConfig</c> 指定）。白名单变化后必须重新生成，
    /// 并把生成目录一起提交，IL2CPP 构建才有可用的直接调用路径。
    /// </para>
    /// <para>
    /// 为什么要包一层 Lua 桥：<c>Span&lt;T&gt;</c>、泛型方法、<c>in</c> 参数和 <c>ref struct</c> 视图
    /// 无法直接映射到 Lua，资源加载、网络、RPC 和带回调的模块统一走 XLua 层的 Lua 桥。
    /// 桥的源码在 <c>Assets/Plugins/XLua/GameFramework</c>，和生成代码一起编译进 <c>XLua</c> 程序集：
    /// 包装代码要引用桥的类型，而生成结果还依赖 xLua 的 <c>internal</c> 成员和 <c>partial</c>，
    /// 只有同程序集才成立。白名单里的值类型和枚举只放桥和静态类签名真正用到的那些。
    /// </para>
    /// <para>
    /// 寿命与分配：列表和排除表只在编辑器生成期被反射读取，属于冷路径；播放器里特性不参与运行，
    /// 列表本身保留一份启动期长生命分配。线程：只由编辑器主线程的生成器读取，没有锁。
    /// </para>
    /// </summary>
    public static class LuaCallCSharpConfig
    {
        /// <summary>
        /// 允许 Lua 直接调用的类型。按分组登记，新增模块时把静态类或桥加进对应分组。
        /// 泛型方法不会被生成，Lua 侧需要具体类型的入口时由 XLua 层的桥提供。
        /// </summary>
        [LuaCallCSharp]
        public static List<Type> LuaCallCSharp = new List<Type>(64)
        {
            // Runtime 模块静态类。
            typeof(TimeService),
            typeof(DiagnosticsService),
            typeof(PoolService),
            typeof(AsyncService),
            typeof(EventService),
            typeof(TagService),
            typeof(NetService),
            typeof(RpcService),

            // Unity 层服务静态类。
            typeof(ResourceService),
            typeof(SceneService),
            typeof(SceneFlowService),
            typeof(AudioService),
            typeof(UIService),
            typeof(CoroutineService),
            typeof(LuaBehaviour),

            // LuaBehaviour 的曲线绑定：Lua 侧每拍 Evaluate 时走生成包装，避免反射调用分配。
            typeof(UnityEngine.AnimationCurve),
            typeof(UnityEngine.Keyframe),

            // 日志门面是 Core 唯一允许被上层直接使用的静态入口，Lua 业务只通过它写日志。
            typeof(Log),
            typeof(LogChannel),

            // XLua 层的 Lua 桥：把无法直接映射的签名收成 Lua 可调用的形状。
            typeof(LuaTime),
            typeof(LuaTimer),
            typeof(LuaTimeSubscription),
            typeof(LuaAsync),
            typeof(LuaAsyncCall),
            typeof(LuaAsyncGroup),
            typeof(LuaEvent),
            typeof(LuaEventSubscription),
            typeof(LuaEventHandle),
            typeof(LuaTag),
            typeof(LuaNet),
            typeof(LuaNetChannel),
            typeof(LuaNetHandler),
            typeof(LuaNetListener),
            typeof(LuaRpc),
            typeof(LuaRpcClient),
            typeof(LuaRpcHandler),
            typeof(LuaRpcCall),
            typeof(LuaRpcContext),
            typeof(LuaResource),
            typeof(LuaScene),
            typeof(LuaSceneFlow),
            typeof(LuaUI),
            typeof(LuaAudio),
            typeof(AudioHandle),
            typeof(AudioMusicGroup),
            typeof(AudioSpatialSettings),
            typeof(LuaCoroutine),
            typeof(LuaDiagnostics),
            typeof(LuaPerformanceStats),
            typeof(LuaPool),
            typeof(LuaSave),
            typeof(LuaScript),

            // 桥和静态类签名里用到的枚举，生成 EnumWrap 后 Lua 侧能用常量名比较。
            typeof(LogLevel),
            typeof(TimerType),
            typeof(TimeBoundaryKind),
            typeof(AudioChannel),
            typeof(AudioRolloff),
            typeof(UILayer),
            typeof(SceneTransitionResult),
            typeof(PerformancePressure),
            typeof(SaveLoadStatus),
        };

        /// <summary>
        /// 生成时排除的成员。xLua 自带的 <c>List&lt;List&lt;string&gt;&gt;</c> 黑名单对方法要求条目逐项写出参数类型，
        /// 参数个数或类型名对不上时条目会被静默跳过；原来的写法只写了「类型 + 成员名」，
        /// 于是 <c>Span&lt;T&gt;</c> 参数和接口参数的方法照样生成，直接编译失败或运行时抛错。
        /// 这里改用成员过滤器：签名里出现 <c>Span&lt;T&gt;</c> / <c>ReadOnlySpan&lt;T&gt;</c> 的一律排除，
        /// 其余按「类型全名 + 成员名」精确排除。生成期冷路径，调用次数等于白名单成员数。
        /// </summary>
        [BlackList]
        public static Func<MemberInfo, bool> MemberFilter = IsExcludedMember;

        /// <summary>
        /// 明确排除的成员，按「类型全名, 成员名」成对存放。这些成员的参数是接口、内部注册表或未登记的值类型，
        /// Lua 侧统一走 XLua 层的桥（<c>LuaNet</c> / <c>LuaRpc</c> / <c>LuaDiagnostics</c> / <c>LuaPool</c>）。
        /// 由 <see cref="IsExcludedMember"/> 线性比对，条目数很少，只在生成期使用。
        /// </summary>
        private static readonly string[] ExcludedMembers =
        {
            "GameFramework.Runtime.Pool.PoolService", "CopyInfos",
            "GameFramework.Runtime.Diagnostics.DiagnosticsService", "CopyRecentSamples",
            "GameFramework.Runtime.Diagnostics.DiagnosticsService", "TryGetStats",
            "GameFramework.Runtime.Net.NetService", "RegisterHandler",
            "GameFramework.Runtime.Net.NetService", "RegisterListener",
            "GameFramework.Runtime.Net.RpcService", "CreateClient",
            "GameFramework.Runtime.Net.RpcService", "RegisterHandler",
            "GameFramework.Runtime.Net.RpcService", "Methods",
            "GameFramework.Runtime.Net.RpcService", "Server",
        };

        /// <summary>
        /// 生成器对每个白名单成员调用一次，判断是否跳过。签名含 <c>Span&lt;T&gt;</c> 时先排除，
        /// 再按排除表比对声明类型和成员名；都不命中返回 false。
        /// </summary>
        /// <param name="member">待判断的成员，可以是构造函数、方法、属性或字段，生成期不为 null。</param>
        /// <returns>跳过生成返回 true；需要生成包装返回 false。</returns>
        private static bool IsExcludedMember(MemberInfo member)
        {
            if (member == null)
            {
                return false;
            }

            if (HasSpanSignature(member))
            {
                return true;
            }

            Type declaringType = member.DeclaringType;
            if (declaringType == null)
            {
                return false;
            }

            string typeName = declaringType.FullName;
            for (int i = 0; i < ExcludedMembers.Length; i += 2)
            {
                if (string.Equals(ExcludedMembers[i], typeName, StringComparison.Ordinal)
                    && string.Equals(ExcludedMembers[i + 1], member.Name, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 判断成员的签名里是否出现 <c>Span&lt;T&gt;</c> 或 <c>ReadOnlySpan&lt;T&gt;</c>。
        /// 生成器会把这些类型写进泛型实参，C# 不允许，所以必须在生成前排除。只在生成期调用。
        /// </summary>
        /// <param name="member">待判断的成员，不为 null。</param>
        /// <returns>任一参数、返回值、字段或属性类型是 Span 系列时返回 true。</returns>
        private static bool HasSpanSignature(MemberInfo member)
        {
            if (member is MethodInfo method && IsSpanLike(method.ReturnType))
            {
                return true;
            }

            if (member is FieldInfo field && IsSpanLike(field.FieldType))
            {
                return true;
            }

            if (member is PropertyInfo property && IsSpanLike(property.PropertyType))
            {
                return true;
            }

            if (member is MethodBase methodBase)
            {
                ParameterInfo[] parameters = methodBase.GetParameters();
                for (int i = 0; i < parameters.Length; i++)
                {
                    if (IsSpanLike(parameters[i].ParameterType))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 判断类型是不是 <c>Span&lt;T&gt;</c> 或 <c>ReadOnlySpan&lt;T&gt;</c>。只看泛型定义，不看元素类型。
        /// </summary>
        /// <param name="type">待判断的类型，可为 null；null 返回 false。</param>
        /// <returns>是 Span 系列返回 true。</returns>
        private static bool IsSpanLike(Type type)
        {
            if (type == null || !type.IsGenericType)
            {
                return false;
            }

            Type definition = type.GetGenericTypeDefinition();
            return definition == typeof(Span<>) || definition == typeof(ReadOnlySpan<>);
        }
    }
}
