using System;
using GameFramework.Event;
using GameFramework.Logging;
using GameFramework.Runtime.Event;
using GameFramework.Unity.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using XLua;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 的界面入口，位于 XLua 层（编译进 <c>XLua</c> 程序集）。Lua 通过本类型打开、关闭界面，查找组件，
    /// 绑定按钮和事件，创建子视图，不直接操作 <see cref="UIModule"/> 或 Canvas。
    /// <para>
    /// 职责：把 Lua 回调和视图端口交给 C#，把视图表、控制器表和查询结果交回 Lua。安装和卸载由
    /// <c>LuaBootstrap</c> 在启动和关闭时调用；本类型不创建虚拟机。
    /// </para>
    /// <para>
    /// 寿命与分配：桥实例在安装时创建一次，属于启动期长生命；每次打开或创建子视图分配一个回调适配器，
    /// 回调后释放；组件查找、绑定和查询属于 Lua 边界冷路径，允许分配。线程：只允许 Unity 主线程调用。
    /// </para>
    /// </summary>
    public static class LuaUI
    {
        /// <summary>当前安装的桥。Lua 未启动或已经关闭时为 null。</summary>
        private static LuaUIBridge _bridge;

        /// <summary>TMP 输入框类型缓存，第一次绑定 TMP 输入框时解析。</summary>
        private static Type _tmpInputType;

        /// <summary>TMP 下拉框类型缓存，第一次绑定 TMP 下拉框时解析。</summary>
        private static Type _tmpDropdownType;

        /// <summary>当前打开的面板数量。</summary>
        public static int OpenCount
        {
            get { return UIService.IsInitialized ? UIService.OpenCount : 0; }
        }

        /// <summary>当前缓存中等待复用的面板数量。</summary>
        public static int CacheCount
        {
            get { return UIService.IsInitialized ? UIService.CacheCount : 0; }
        }

        /// <summary>关闭后的缓存秒数；0 表示关闭即卸载。</summary>
        public static float CacheSeconds
        {
            get { return UIService.IsInitialized ? UIService.CacheSeconds : 0f; }
        }

        /// <summary>安装 Lua UI 桥。只在 Lua 虚拟机和 Unity 运行时都就绪后调用一次。</summary>
        public static void Install()
        {
            if (!LuaBridge.IsAlive || !UIService.IsInitialized)
            {
                return;
            }

            if (_bridge == null)
            {
                _bridge = new LuaUIBridge();
            }

            UIService.InstallLuaBridge(_bridge);
        }

        /// <summary>卸载 Lua UI 桥并释放常驻 MVC。重复调用是空操作。</summary>
        public static void Uninstall()
        {
            LuaUIBridge bridge = _bridge;
            _bridge = null;

            if (UIService.IsInitialized)
            {
                UIService.UninstallLuaBridge();
            }

            if (bridge != null)
            {
                bridge.Shutdown();
            }
        }

        /// <summary>异步打开面板，成功后把 Lua 视图表交给回调；面板已经打开或缓存存在时复用实例。</summary>
        /// <param name="key">面板预制体资源键。</param>
        /// <param name="onOpened">成功回调，可为 null；为 null 时只打开面板，不回传视图。</param>
        /// <param name="onFailed">失败回调，参数是错误文本，可为 null，本方法取得所有权。</param>
        public static void Open(string key, LuaFunction onOpened, LuaFunction onFailed = null)
        {
            // 没有成功回调也要能打开：GF.UI.Open(key) 是文档里的常规写法。
            LuaUIOpen open = new LuaUIOpen(onOpened, onFailed);
            try
            {
                UIService.OpenAsync(key, open.OnOpened, open.OnFailed);
            }
            catch (Exception exception)
            {
                open.Dispose();
                Log.Error(exception);
            }
        }

        /// <summary>与 <see cref="Open"/> 相同，保留旧名字给已有 Lua 代码。</summary>
        /// <param name="key">面板预制体资源键。</param>
        /// <param name="onOpened">成功回调。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        public static void OpenAsync(string key, LuaFunction onOpened, LuaFunction onFailed = null)
        {
            Open(key, onOpened, onFailed);
        }

        /// <summary>关闭指定面板；默认隐藏并进入缓存。</summary>
        /// <param name="key">面板资源键。</param>
        /// <returns>找到并关闭返回 true。</returns>
        public static bool Close(string key)
        {
            return UIService.IsInitialized && UIService.Close(key);
        }

        /// <summary>关闭指定面板并立即卸载，不进入缓存。</summary>
        /// <param name="key">面板资源键。</param>
        /// <returns>找到并关闭返回 true。</returns>
        public static bool CloseImmediate(string key)
        {
            return UIService.IsInitialized && UIService.Close(key, true);
        }

        /// <summary>关闭打开顺序最靠后的面板。</summary>
        /// <returns>关闭了一个面板返回 true。</returns>
        public static bool CloseTop()
        {
            return UIService.IsInitialized && UIService.CloseTop();
        }

        /// <summary>关闭全部面板，默认进入缓存。</summary>
        public static void CloseAll()
        {
            if (UIService.IsInitialized)
            {
                UIService.CloseAll();
            }
        }

        /// <summary>关闭全部面板。</summary>
        /// <param name="releaseCache">true 表示连缓存一起卸载。</param>
        public static void CloseAll(bool releaseCache)
        {
            if (UIService.IsInitialized)
            {
                UIService.CloseAll(releaseCache);
            }
        }

        /// <summary>面板是否已经打开。</summary>
        /// <param name="key">面板资源键。</param>
        /// <returns>已打开返回 true。</returns>
        public static bool IsOpen(string key)
        {
            return UIService.IsInitialized && UIService.IsOpen(key);
        }

        /// <summary>按资源键取面板状态整数，没有打开或缓存时返回 0。</summary>
        /// <param name="key">面板资源键。</param>
        /// <returns><see cref="UIViewStatus"/> 的整数值。</returns>
        public static int GetState(string key)
        {
            return UIService.IsInitialized ? (int)UIService.GetStatus(key) : 0;
        }

        /// <summary>取视图状态整数。给 Lua 判断显示、隐藏和卸载。</summary>
        /// <param name="view">C# 视图，可为 null。</param>
        /// <returns><see cref="UIViewStatus"/> 的整数值；视图为空时返回 -1。</returns>
        public static int GetState(UIViewBase view)
        {
            return view == null ? -1 : (int)view.Status;
        }

        /// <summary>取视图层级整数。</summary>
        /// <param name="view">C# 视图，可为 null。</param>
        /// <returns><see cref="UILayer"/> 的整数值；视图为空时返回 -1。</returns>
        public static int GetLayer(UIViewBase view)
        {
            return view == null ? -1 : (int)view.Layer;
        }

        /// <summary>取视图打开键。</summary>
        /// <param name="view">C# 视图，可为 null。</param>
        /// <returns>打开键；视图为空时返回 null。</returns>
        public static string GetKey(UIViewBase view)
        {
            return view == null ? null : view.ViewKey;
        }

        /// <summary>取视图根节点 Transform。</summary>
        /// <param name="view">C# 视图，可为 null。</param>
        /// <returns>Transform；视图为空时返回 null。</returns>
        public static Transform GetTransform(UIViewBase view)
        {
            return view == null ? null : view.transform;
        }

        /// <summary>取视图根节点 GameObject。</summary>
        /// <param name="view">C# 视图，可为 null。</param>
        /// <returns>GameObject；视图为空时返回 null。</returns>
        public static GameObject GetGameObject(UIViewBase view)
        {
            return view == null ? null : view.gameObject;
        }

        /// <summary>视图是否正在显示。</summary>
        /// <param name="view">C# 视图，可为 null。</param>
        /// <returns>显示中返回 true。</returns>
        public static bool IsShowing(UIViewBase view)
        {
            return view != null && view.IsShowing;
        }

        /// <summary>取视图的 Lua 控制器表。控制器尚未附加或视图没有 Lua 模块时返回 null。</summary>
        /// <param name="view">C# 视图，可为 null。</param>
        /// <returns>Lua 控制器表或 null。</returns>
        public static object GetController(UIViewBase view)
        {
            if (view == null || view.LuaController == null)
            {
                return null;
            }

            return view.LuaController.Handle;
        }

        /// <summary>关闭视图本身。根视图默认隐藏并进入缓存，子视图从父视图移除并归还对象池。</summary>
        /// <param name="view">要关闭的视图，可为 null。</param>
        public static void CloseSelf(UIViewBase view)
        {
            if (view != null)
            {
                view.CloseSelf();
            }
        }

        /// <summary>关闭并立即卸载视图，不进入缓存。根视图归还实例池，子视图从父视图移除。</summary>
        /// <param name="view">要关闭的视图，可为 null。</param>
        public static void CloseSelfImmediate(UIViewBase view)
        {
            if (view != null)
            {
                view.CloseSelfImmediate();
            }
        }

        /// <summary>销毁一个直接子视图。</summary>
        /// <param name="owner">父视图，可为 null。</param>
        /// <param name="child">子视图，可为 null。</param>
        public static void DestroyChild(UIViewBase owner, UIViewBase child)
        {
            if (owner != null && child != null)
            {
                owner.DestroyChild(child);
            }
        }

        /// <summary>异步创建子视图，成功后把子视图的 Lua 表交给回调。</summary>
        /// <param name="owner">父视图，不得为 null。</param>
        /// <param name="key">子视图资源键。</param>
        /// <param name="parent">挂载父节点，可为 null。</param>
        /// <param name="onLoaded">成功回调，参数是子视图的 Lua 表或 C# 视图，可为 null。</param>
        /// <param name="onFailed">失败回调，参数是错误文本，可为 null。</param>
        public static void CreateChild(
            UIViewBase owner,
            string key,
            Transform parent,
            LuaFunction onLoaded,
            LuaFunction onFailed)
        {
            if (owner == null)
            {
                Log.Warning("LuaUI.CreateChild 父视图为空。");
                LuaBridge.Release(ref onLoaded);
                LuaBridge.Release(ref onFailed);
                return;
            }

            LuaUIChildOpen open = new LuaUIChildOpen(onLoaded, onFailed);
            try
            {
                UIService.CreateChildAsync(owner, key, parent, open.OnLoaded, open.OnFailed);
            }
            catch (Exception exception)
            {
                open.Dispose();
                Log.Error(exception);
            }
        }

        /// <summary>按路径取 Image。</summary>
        public static UnityEngine.UI.Image FindImage(UIViewBase view, string path)
        {
            return view == null ? null : view.BindImage(path);
        }

        /// <summary>按路径取 RawImage。</summary>
        public static UnityEngine.UI.RawImage FindRawImage(UIViewBase view, string path)
        {
            return view == null ? null : view.BindRawImage(path);
        }

        /// <summary>按路径取 UGUI Text。</summary>
        public static UnityEngine.UI.Text FindText(UIViewBase view, string path)
        {
            return view == null ? null : view.BindText(path);
        }

        /// <summary>按路径取 Button。</summary>
        public static UnityEngine.UI.Button FindButton(UIViewBase view, string path)
        {
            return view == null ? null : view.BindButtonComponent(path);
        }

        /// <summary>按路径取 Toggle。</summary>
        public static UnityEngine.UI.Toggle FindToggle(UIViewBase view, string path)
        {
            return view == null ? null : view.BindToggleComponent(path);
        }

        /// <summary>按路径取 Slider。</summary>
        public static UnityEngine.UI.Slider FindSlider(UIViewBase view, string path)
        {
            return view == null ? null : view.BindSliderComponent(path);
        }

        /// <summary>按路径取 ScrollRect。</summary>
        public static UnityEngine.UI.ScrollRect FindScrollRect(UIViewBase view, string path)
        {
            return view == null ? null : view.BindScrollRect(path);
        }

        /// <summary>按路径取 UGUI InputField。</summary>
        public static UnityEngine.UI.InputField FindInput(UIViewBase view, string path)
        {
            return view == null ? null : view.BindInputFieldComponent(path);
        }

        /// <summary>按路径取 UGUI Dropdown。</summary>
        public static UnityEngine.UI.Dropdown FindDropdown(UIViewBase view, string path)
        {
            return view == null ? null : view.BindDropdownComponent(path);
        }

        /// <summary>按路径取 CanvasGroup。</summary>
        public static CanvasGroup FindCanvasGroup(UIViewBase view, string path)
        {
            return view == null ? null : view.BindCanvasGroup(path);
        }

        /// <summary>按路径取 Animator。</summary>
        public static Animator FindAnimator(UIViewBase view, string path)
        {
            return view == null ? null : view.BindAnimator(path);
        }

        /// <summary>按路径取 RectTransform。</summary>
        public static RectTransform FindRect(UIViewBase view, string path)
        {
            return view == null ? null : view.BindRectTransform(path);
        }

        /// <summary>按路径取子节点 GameObject。</summary>
        public static GameObject FindObject(UIViewBase view, string path)
        {
            return view == null ? null : view.BindObject(path);
        }

        /// <summary>按路径和类型取组件，给 TMP 等 Unity 程序集未直接引用的类型使用。</summary>
        /// <param name="view">C# 视图，可为 null。</param>
        /// <param name="path">相对路径。</param>
        /// <param name="type">组件类型，可为 null。</param>
        /// <returns>组件或 null。</returns>
        public static Component FindComponent(UIViewBase view, string path, Type type)
        {
            return view == null || type == null ? null : view.BindComponent(path, type);
        }

        /// <summary>取出 Lua 视图表和回调；任一不可用时释放回调并返回 false。</summary>
        /// <param name="view">C# 视图，可为 null。</param>
        /// <param name="handler">Lua 回调；失败时被释放并置空。</param>
        /// <param name="self">成功时写入 Lua 视图表。</param>
        /// <returns>可以继续绑定时返回 true。</returns>
        private static bool TryGetBinding(UIViewBase view, ref LuaFunction handler, out LuaTable self)
        {
            self = view == null ? null : view.LuaViewHandle as LuaTable;
            if (self == null || handler == null)
            {
                LuaBridge.Release(ref handler);
                return false;
            }

            return true;
        }

        /// <summary>给按钮绑定点击回调，视图隐藏时自动移除。</summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="path">按钮相对路径。</param>
        /// <param name="handler">Lua 回调，第一个参数是视图表；不得为 null。</param>
        public static void BindButton(UIViewBase view, string path, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            LuaUIAction action = new LuaUIAction(self, handler);
            view.BindButton(path, action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>
        /// 给已经取到的按钮绑定点击回调，跳过按路径查找。视图隐藏时自动移除。
        /// 推荐配合 <see cref="FindButton"/> 或生成代码里缓存的字段使用：<c>self:BindButton(self.close, handler)</c>。
        /// </summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="button">按钮组件；null 时释放回调并返回。</param>
        /// <param name="handler">Lua 回调，第一个参数是视图表；不得为 null。</param>
        public static void BindButton(UIViewBase view, UnityEngine.UI.Button button, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            LuaUIAction action = new LuaUIAction(self, handler);
            view.BindButton(button, action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>给开关绑定值变化回调，视图隐藏时自动移除。</summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="path">开关相对路径。</param>
        /// <param name="handler">Lua 回调，参数是视图表和布尔值；不得为 null。</param>
        public static void BindToggle(UIViewBase view, string path, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            LuaUIBoolAction action = new LuaUIBoolAction(self, handler);
            view.BindToggle(path, action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>给已经取到的开关绑定值变化回调，跳过按路径查找。视图隐藏时自动移除。</summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="toggle">开关组件；null 时释放回调并返回。</param>
        /// <param name="handler">Lua 回调，参数是视图表和布尔值；不得为 null。</param>
        public static void BindToggle(UIViewBase view, UnityEngine.UI.Toggle toggle, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            LuaUIBoolAction action = new LuaUIBoolAction(self, handler);
            view.BindToggle(toggle, action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>给滑条绑定值变化回调，视图隐藏时自动移除。</summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="path">滑条相对路径。</param>
        /// <param name="handler">Lua 回调，参数是视图表和浮点值；不得为 null。</param>
        public static void BindSlider(UIViewBase view, string path, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            LuaUIFloatAction action = new LuaUIFloatAction(self, handler);
            view.BindSlider(path, action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>给已经取到的滑条绑定值变化回调，跳过按路径查找。视图隐藏时自动移除。</summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="slider">滑条组件；null 时释放回调并返回。</param>
        /// <param name="handler">Lua 回调，参数是视图表和浮点值；不得为 null。</param>
        public static void BindSlider(UIViewBase view, UnityEngine.UI.Slider slider, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            LuaUIFloatAction action = new LuaUIFloatAction(self, handler);
            view.BindSlider(slider, action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>给 UGUI 输入框绑定文本变化回调，视图隐藏时自动移除。</summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="path">输入框相对路径。</param>
        /// <param name="handler">Lua 回调，参数是视图表和文本；不得为 null。</param>
        public static void BindInput(UIViewBase view, string path, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            LuaUIStringAction action = new LuaUIStringAction(self, handler);
            view.BindInputField(path, action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>给已经取到的 UGUI 输入框绑定文本变化回调，跳过按路径查找。视图隐藏时自动移除。</summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="input">输入框组件；null 时释放回调并返回。</param>
        /// <param name="handler">Lua 回调，参数是视图表和文本；不得为 null。</param>
        public static void BindInput(UIViewBase view, UnityEngine.UI.InputField input, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            LuaUIStringAction action = new LuaUIStringAction(self, handler);
            view.BindInputField(input, action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>给 UGUI 下拉框绑定选项变化回调，视图隐藏时自动移除。</summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="path">下拉框相对路径。</param>
        /// <param name="handler">Lua 回调，参数是视图表和选项下标；不得为 null。</param>
        public static void BindDropdown(UIViewBase view, string path, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            LuaUIIntAction action = new LuaUIIntAction(self, handler);
            view.BindDropdown(path, action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>给已经取到的 UGUI 下拉框绑定选项变化回调，跳过按路径查找。视图隐藏时自动移除。</summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="dropdown">下拉框组件；null 时释放回调并返回。</param>
        /// <param name="handler">Lua 回调，参数是视图表和选项下标；不得为 null。</param>
        public static void BindDropdown(UIViewBase view, UnityEngine.UI.Dropdown dropdown, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            LuaUIIntAction action = new LuaUIIntAction(self, handler);
            view.BindDropdown(dropdown, action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>给滚动视图绑定滚动回调，视图隐藏时自动移除。</summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="path">滚动视图相对路径。</param>
        /// <param name="handler">Lua 回调，参数是视图表和归一化位置；不得为 null。</param>
        public static void BindScroll(UIViewBase view, string path, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            LuaUIVector2Action action = new LuaUIVector2Action(self, handler);
            view.BindScroll(path, action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>给已经取到的滚动视图绑定滚动回调，跳过按路径查找。视图隐藏时自动移除。</summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="scroll">滚动视图组件；null 时释放回调并返回。</param>
        /// <param name="handler">Lua 回调，参数是视图表和归一化位置；不得为 null。</param>
        public static void BindScroll(UIViewBase view, UnityEngine.UI.ScrollRect scroll, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            LuaUIVector2Action action = new LuaUIVector2Action(self, handler);
            view.BindScroll(scroll, action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>给 UGUI 输入框绑定结束编辑回调，视图隐藏时自动移除。</summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="path">输入框相对路径。</param>
        /// <param name="handler">Lua 回调，参数是视图表和最终文本；不得为 null。</param>
        public static void BindInputEndEdit(UIViewBase view, string path, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            LuaUIStringAction action = new LuaUIStringAction(self, handler);
            view.BindInputEndEdit(path, action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>给已经取到的 UGUI 输入框绑定结束编辑回调，跳过按路径查找。视图隐藏时自动移除。</summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="input">输入框组件；null 时释放回调并返回。</param>
        /// <param name="handler">Lua 回调，参数是视图表和最终文本；不得为 null。</param>
        public static void BindInputEndEdit(UIViewBase view, UnityEngine.UI.InputField input, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            LuaUIStringAction action = new LuaUIStringAction(self, handler);
            view.BindInputEndEdit(input, action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>
        /// 给节点绑定指针事件，视图隐藏时自动从 EventTrigger 上移除。事件编号使用
        /// <see cref="EventTriggerType"/> 的整数值，例如 4 是点击。
        /// </summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="path">节点相对路径。</param>
        /// <param name="eventType">事件编号，必须落在 <see cref="EventTriggerType"/> 定义范围内。</param>
        /// <param name="handler">Lua 无参回调，不得为 null。</param>
        public static void BindPointer(UIViewBase view, string path, int eventType, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            if (!TryCheckPointerEvent(eventType, ref handler))
            {
                return;
            }

            LuaUIAction action = new LuaUIAction(self, handler);
            view.BindPointer(path, (EventTriggerType)eventType, action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>
        /// 给已经取到的组件所在的节点绑定指针事件，跳过按路径查找。视图隐藏时自动移除。
        /// 传 Image、RectTransform 等任何组件都可以。
        /// </summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="target">挂载指针事件的组件；null 时释放回调并返回。</param>
        /// <param name="eventType">事件编号，必须落在 <see cref="EventTriggerType"/> 定义范围内。</param>
        /// <param name="handler">Lua 无参回调，不得为 null。</param>
        public static void BindPointer(UIViewBase view, Component target, int eventType, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            if (!TryCheckPointerEvent(eventType, ref handler) || target == null)
            {
                LuaBridge.Release(ref handler);
                return;
            }

            LuaUIAction action = new LuaUIAction(self, handler);
            view.BindPointer(target, (EventTriggerType)eventType, action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>
        /// 给已经取到的节点 GameObject 绑定指针事件，跳过按路径查找。视图隐藏时自动移除。
        /// 节点没有 EventTrigger 时补一个，属于冷路径分配。
        /// </summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="target">目标节点；null 时释放回调并返回。</param>
        /// <param name="eventType">事件编号，必须落在 <see cref="EventTriggerType"/> 定义范围内。</param>
        /// <param name="handler">Lua 无参回调，不得为 null。</param>
        public static void BindPointer(UIViewBase view, GameObject target, int eventType, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            if (!TryCheckPointerEvent(eventType, ref handler) || target == null)
            {
                LuaBridge.Release(ref handler);
                return;
            }

            LuaUIAction action = new LuaUIAction(self, handler);
            view.BindPointer(target, (EventTriggerType)eventType, action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>校验指针事件编号；越界时释放回调并写 Warning。</summary>
        /// <param name="eventType">Lua 传入的事件编号。</param>
        /// <param name="handler">Lua 回调；越界时被释放并置空。</param>
        /// <returns>编号合法返回 true。</returns>
        private static bool TryCheckPointerEvent(int eventType, ref LuaFunction handler)
        {
            if (eventType >= 0 && eventType <= (int)EventTriggerType.Cancel)
            {
                return true;
            }

            LuaBridge.Release(ref handler);
            Log.Warning("LuaUI.BindPointer 事件编号越界：" + eventType);
            return false;
        }

        /// <summary>直接切换视图根的激活状态，不推进状态机。给纯表现开关使用。</summary>
        /// <param name="view">C# 视图，可为 null。</param>
        /// <param name="visible">true 显示，false 隐藏。</param>
        public static void SetVisible(UIViewBase view, bool visible)
        {
            if (view != null)
            {
                view.SetVisible(visible);
            }
        }

        /// <summary>给 TMP 输入框绑定文本变化回调，视图隐藏时自动移除。缺 TMP 包时写 Warning。</summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="path">输入框相对路径。</param>
        /// <param name="handler">Lua 回调，参数是视图表和文本；不得为 null。</param>
        public static void BindTmpInput(UIViewBase view, string path, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            Type type = ResolveTmpInputType();
            if (type == null)
            {
                LuaBridge.Release(ref handler);
                Log.Warning("LuaUI.BindTmpInput 找不到 TMPro.TMP_InputField，项目可能没有安装 TMP。");
                return;
            }

            LuaUIStringAction action = new LuaUIStringAction(self, handler);
            view.BindStringEvent(path, type, "onValueChanged", action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>
        /// 给已经取到的 TMP 输入框绑定文本变化回调，跳过按路径查找和类型解析。视图隐藏时自动移除。
        /// 事件名固定为 <c>onValueChanged</c>，泛型是 string。
        /// </summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="input">TMP 输入框组件，以 <see cref="Component"/> 传入；null 时释放回调并返回。</param>
        /// <param name="handler">Lua 回调，参数是视图表和文本；不得为 null。</param>
        public static void BindTmpInput(UIViewBase view, Component input, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            if (input == null)
            {
                LuaBridge.Release(ref handler);
                return;
            }

            LuaUIStringAction action = new LuaUIStringAction(self, handler);
            view.BindStringEvent(input, "onValueChanged", action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>给 TMP 下拉框绑定选项变化回调，视图隐藏时自动移除。缺 TMP 包时写 Warning。</summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="path">下拉框相对路径。</param>
        /// <param name="handler">Lua 回调，参数是视图表和选项下标；不得为 null。</param>
        public static void BindTmpDropdown(UIViewBase view, string path, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            Type type = ResolveTmpDropdownType();
            if (type == null)
            {
                LuaBridge.Release(ref handler);
                Log.Warning("LuaUI.BindTmpDropdown 找不到 TMPro.TMP_Dropdown，项目可能没有安装 TMP。");
                return;
            }

            LuaUIIntAction action = new LuaUIIntAction(self, handler);
            view.BindIntEvent(path, type, "onValueChanged", action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>
        /// 给已经取到的 TMP 下拉框绑定选项变化回调，跳过按路径查找和类型解析。视图隐藏时自动移除。
        /// 事件名固定为 <c>onValueChanged</c>，泛型是 int。
        /// </summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="dropdown">TMP 下拉框组件，以 <see cref="Component"/> 传入；null 时释放回调并返回。</param>
        /// <param name="handler">Lua 回调，参数是视图表和选项下标；不得为 null。</param>
        public static void BindTmpDropdown(UIViewBase view, Component dropdown, LuaFunction handler)
        {
            if (!TryGetBinding(view, ref handler, out LuaTable self))
            {
                return;
            }

            if (dropdown == null)
            {
                LuaBridge.Release(ref handler);
                return;
            }

            LuaUIIntAction action = new LuaUIIntAction(self, handler);
            view.BindIntEvent(dropdown, "onValueChanged", action.Invoke);
            view.AddBindingToken(action);
        }

        /// <summary>
        /// 订阅事件，凭证放进视图事件袋，视图隐藏或卸载时自动取消。主题必须已经在标签注册表里登记。
        /// </summary>
        /// <param name="view">C# 视图，不得为 null。</param>
        /// <param name="topicName">点分主题名。</param>
        /// <param name="handler">Lua 回调，参数依次为主题名和事件参数；不得为 null。</param>
        /// <returns>订阅成功返回 true。</returns>
        public static bool Subscribe(UIViewBase view, string topicName, LuaFunction handler)
        {
            if (view == null || handler == null)
            {
                LuaBridge.Release(ref handler);
                return false;
            }

            LuaEventListener listener = new LuaEventListener(topicName, handler);
            EventSubscription subscription = view.Subscribe(topicName, listener);
            if (!subscription.IsValid)
            {
                listener.Dispose();
                return false;
            }

            view.AddBindingToken(listener);
            return true;
        }

        /// <summary>解析 TMP 输入框类型，失败返回 null。</summary>
        /// <returns>TMP 输入框类型或 null。</returns>
        private static Type ResolveTmpInputType()
        {
            if (_tmpInputType == null)
            {
                _tmpInputType = Type.GetType("TMPro.TMP_InputField, Unity.TextMeshPro");
            }

            return _tmpInputType;
        }

        /// <summary>解析 TMP 下拉框类型，失败返回 null。</summary>
        /// <returns>TMP 下拉框类型或 null。</returns>
        private static Type ResolveTmpDropdownType()
        {
            if (_tmpDropdownType == null)
            {
                _tmpDropdownType = Type.GetType("TMPro.TMP_Dropdown, Unity.TextMeshPro");
            }

            return _tmpDropdownType;
        }
    }

    /// <summary>
    /// 界面打开回调适配器，位于 XLua 层。成功时把 Lua 视图表交给回调，失败时传错误文本，
    /// 两种结果都只触发一次，触发后释放两个 Lua 引用。
    /// <para>线程：只在 Unity 主线程回调。</para>
    /// </summary>
    internal sealed class LuaUIOpen : IDisposable
    {
        /// <summary>成功回调；触发后为 null。</summary>
        private LuaFunction _onOpened;

        /// <summary>失败回调，可为 null。</summary>
        private LuaFunction _onFailed;

        /// <summary>创建适配器。</summary>
        /// <param name="onOpened">成功回调，可为 null；为 null 时只释放资源，不回调。</param>
        /// <param name="onFailed">失败回调，可为 null，本类型取得所有权。</param>
        public LuaUIOpen(LuaFunction onOpened, LuaFunction onFailed)
        {
            _onOpened = onOpened;
            _onFailed = onFailed;
        }

        /// <summary>成功回调：调用 Lua(视图表或 C# 视图) 并释放引用。</summary>
        /// <param name="view">打开后的视图，可为 null。</param>
        public void OnOpened(UIViewBase view)
        {
            LuaFunction handler = _onOpened;
            try
            {
                if (handler != null && LuaBridge.IsAlive)
                {
                    object handle = view == null ? null : (view.LuaViewHandle ?? (object)view);
                    handler.Action<object>(handle);
                }
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
            finally
            {
                Dispose();
            }
        }

        /// <summary>失败回调：调用 Lua(错误文本) 并释放引用。</summary>
        /// <param name="error">失败原因，可为 null。</param>
        public void OnFailed(string error)
        {
            LuaFunction handler = _onFailed;
            try
            {
                if (handler != null && LuaBridge.IsAlive)
                {
                    handler.Action(error);
                }
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
            finally
            {
                Dispose();
            }
        }

        /// <summary>释放两个 Lua 回调引用。重复调用是空操作。</summary>
        public void Dispose()
        {
            LuaBridge.Release(ref _onOpened);
            LuaBridge.Release(ref _onFailed);
        }
    }

    /// <summary>
    /// 子视图创建回调适配器，位于 XLua 层。成功时把子视图的 Lua 表交给回调，失败时传错误文本。
    /// <para>线程：只在 Unity 主线程回调。</para>
    /// </summary>
    internal sealed class LuaUIChildOpen : IDisposable
    {
        /// <summary>成功回调。</summary>
        private LuaFunction _onLoaded;

        /// <summary>失败回调。</summary>
        private LuaFunction _onFailed;

        /// <summary>创建适配器。</summary>
        /// <param name="onLoaded">成功回调，可为 null，本类型取得所有权。</param>
        /// <param name="onFailed">失败回调，可为 null，本类型取得所有权。</param>
        public LuaUIChildOpen(LuaFunction onLoaded, LuaFunction onFailed)
        {
            _onLoaded = onLoaded;
            _onFailed = onFailed;
        }

        /// <summary>成功回调：调用 Lua(子视图表或 C# 视图) 并释放引用。</summary>
        /// <param name="view">创建成功的子视图。</param>
        public void OnLoaded(UIViewBase view)
        {
            LuaFunction handler = _onLoaded;
            try
            {
                if (handler != null && LuaBridge.IsAlive)
                {
                    object handle = view == null ? null : (view.LuaViewHandle ?? (object)view);
                    handler.Action<object>(handle);
                }
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
            finally
            {
                Dispose();
            }
        }

        /// <summary>失败回调：调用 Lua(错误文本) 并释放引用。</summary>
        /// <param name="error">失败原因。</param>
        public void OnFailed(string error)
        {
            LuaFunction handler = _onFailed;
            try
            {
                if (handler != null && LuaBridge.IsAlive)
                {
                    handler.Action(error);
                }
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
            finally
            {
                Dispose();
            }
        }

        /// <summary>释放两个 Lua 回调引用。重复调用是空操作。</summary>
        public void Dispose()
        {
            LuaBridge.Release(ref _onLoaded);
            LuaBridge.Release(ref _onFailed);
        }
    }

    /// <summary>按钮点击的 Lua 回调适配器，位于 XLua 层。隐藏时随视图绑定袋释放。</summary>
    internal sealed class LuaUIAction : IDisposable
    {
        /// <summary>回调收到的视图表。</summary>
        private LuaTable _self;

        /// <summary>Lua 回调。</summary>
        private LuaFunction _handler;

        /// <summary>创建适配器。所有权转移给本类型。</summary>
        /// <param name="self">视图表。</param>
        /// <param name="handler">Lua 回调。</param>
        public LuaUIAction(LuaTable self, LuaFunction handler)
        {
            _self = self;
            _handler = handler;
        }

        /// <summary>按钮点击回调。</summary>
        public void Invoke()
        {
            LuaFunction handler = _handler;
            if (handler == null || !LuaBridge.IsAlive)
            {
                return;
            }

            try
            {
                handler.Action(_self);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
        }

        /// <summary>释放视图表和 Lua 回调引用。</summary>
        public void Dispose()
        {
            _self = null;
            LuaBridge.Release(ref _handler);
        }
    }

    /// <summary>开关值变化的 Lua 回调适配器，位于 XLua 层。</summary>
    internal sealed class LuaUIBoolAction : IDisposable
    {
        /// <summary>回调收到的视图表。</summary>
        private LuaTable _self;

        /// <summary>Lua 回调。</summary>
        private LuaFunction _handler;

        /// <summary>创建适配器。所有权转移给本类型。</summary>
        /// <param name="self">视图表。</param>
        /// <param name="handler">Lua 回调。</param>
        public LuaUIBoolAction(LuaTable self, LuaFunction handler)
        {
            _self = self;
            _handler = handler;
        }

        /// <summary>开关值变化回调。</summary>
        /// <param name="value">新值。</param>
        public void Invoke(bool value)
        {
            LuaFunction handler = _handler;
            if (handler == null || !LuaBridge.IsAlive)
            {
                return;
            }

            try
            {
                handler.Action(_self, value);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
        }

        /// <summary>释放视图表和 Lua 回调引用。</summary>
        public void Dispose()
        {
            _self = null;
            LuaBridge.Release(ref _handler);
        }
    }

    /// <summary>滑条值变化的 Lua 回调适配器，位于 XLua 层。</summary>
    internal sealed class LuaUIFloatAction : IDisposable
    {
        /// <summary>回调收到的视图表。</summary>
        private LuaTable _self;

        /// <summary>Lua 回调。</summary>
        private LuaFunction _handler;

        /// <summary>创建适配器。所有权转移给本类型。</summary>
        /// <param name="self">视图表。</param>
        /// <param name="handler">Lua 回调。</param>
        public LuaUIFloatAction(LuaTable self, LuaFunction handler)
        {
            _self = self;
            _handler = handler;
        }

        /// <summary>滑条值变化回调。</summary>
        /// <param name="value">新值。</param>
        public void Invoke(float value)
        {
            LuaFunction handler = _handler;
            if (handler == null || !LuaBridge.IsAlive)
            {
                return;
            }

            try
            {
                handler.Action(_self, value);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
        }

        /// <summary>释放视图表和 Lua 回调引用。</summary>
        public void Dispose()
        {
            _self = null;
            LuaBridge.Release(ref _handler);
        }
    }

    /// <summary>文本变化或字符串事件的 Lua 回调适配器，位于 XLua 层。</summary>
    internal sealed class LuaUIStringAction : IDisposable
    {
        /// <summary>回调收到的视图表。</summary>
        private LuaTable _self;

        /// <summary>Lua 回调。</summary>
        private LuaFunction _handler;

        /// <summary>创建适配器。所有权转移给本类型。</summary>
        /// <param name="self">视图表。</param>
        /// <param name="handler">Lua 回调。</param>
        public LuaUIStringAction(LuaTable self, LuaFunction handler)
        {
            _self = self;
            _handler = handler;
        }

        /// <summary>文本变化回调。</summary>
        /// <param name="value">新文本。</param>
        public void Invoke(string value)
        {
            LuaFunction handler = _handler;
            if (handler == null || !LuaBridge.IsAlive)
            {
                return;
            }

            try
            {
                handler.Action(_self, value);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
        }

        /// <summary>释放视图表和 Lua 回调引用。</summary>
        public void Dispose()
        {
            _self = null;
            LuaBridge.Release(ref _handler);
        }
    }

    /// <summary>选项下标变化的 Lua 回调适配器，位于 XLua 层。</summary>
    internal sealed class LuaUIIntAction : IDisposable
    {
        /// <summary>回调收到的视图表。</summary>
        private LuaTable _self;

        /// <summary>Lua 回调。</summary>
        private LuaFunction _handler;

        /// <summary>创建适配器。所有权转移给本类型。</summary>
        /// <param name="self">视图表。</param>
        /// <param name="handler">Lua 回调。</param>
        public LuaUIIntAction(LuaTable self, LuaFunction handler)
        {
            _self = self;
            _handler = handler;
        }

        /// <summary>选项变化回调。</summary>
        /// <param name="value">选项下标。</param>
        public void Invoke(int value)
        {
            LuaFunction handler = _handler;
            if (handler == null || !LuaBridge.IsAlive)
            {
                return;
            }

            try
            {
                handler.Action(_self, value);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
        }

        /// <summary>释放视图表和 Lua 回调引用。</summary>
        public void Dispose()
        {
            _self = null;
            LuaBridge.Release(ref _handler);
        }
    }

    /// <summary>滚动位置变化的 Lua 回调适配器，位于 XLua 层。</summary>
    internal sealed class LuaUIVector2Action : IDisposable
    {
        /// <summary>回调收到的视图表。</summary>
        private LuaTable _self;

        /// <summary>Lua 回调。</summary>
        private LuaFunction _handler;

        /// <summary>创建适配器。所有权转移给本类型。</summary>
        /// <param name="self">视图表。</param>
        /// <param name="handler">Lua 回调。</param>
        public LuaUIVector2Action(LuaTable self, LuaFunction handler)
        {
            _self = self;
            _handler = handler;
        }

        /// <summary>滚动回调。</summary>
        /// <param name="value">归一化滚动位置。</param>
        public void Invoke(Vector2 value)
        {
            LuaFunction handler = _handler;
            if (handler == null || !LuaBridge.IsAlive)
            {
                return;
            }

            try
            {
                handler.Action(_self, value);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
        }

        /// <summary>释放视图表和 Lua 回调引用。</summary>
        public void Dispose()
        {
            _self = null;
            LuaBridge.Release(ref _handler);
        }
    }
}
