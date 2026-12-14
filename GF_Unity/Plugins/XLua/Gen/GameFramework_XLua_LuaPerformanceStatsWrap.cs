#if USE_UNI_LUA
using LuaAPI = UniLua.Lua;
using RealStatePtr = UniLua.ILuaState;
using LuaCSFunction = UniLua.CSharpFunctionDelegate;
#else
using LuaAPI = XLua.LuaDLL.Lua;
using RealStatePtr = System.IntPtr;
using LuaCSFunction = XLua.LuaDLL.lua_CSFunction;
#endif

using XLua;
using System.Collections.Generic;


namespace XLua.CSObjectWrap
{
    using Utils = XLua.Utils;
    public class GameFrameworkXLuaLuaPerformanceStatsWrap 
    {
        public static void __Register(RealStatePtr L)
        {
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			System.Type type = typeof(GameFramework.XLua.LuaPerformanceStats);
			Utils.BeginObjectRegister(type, L, translator, 0, 0, 16, 0);
			
			
			
			Utils.RegisterFunc(L, Utils.GETTER_IDX, "SampleCount", _g_get_SampleCount);
            Utils.RegisterFunc(L, Utils.GETTER_IDX, "AverageFrameMilliseconds", _g_get_AverageFrameMilliseconds);
            Utils.RegisterFunc(L, Utils.GETTER_IDX, "MinFrameMilliseconds", _g_get_MinFrameMilliseconds);
            Utils.RegisterFunc(L, Utils.GETTER_IDX, "MaxFrameMilliseconds", _g_get_MaxFrameMilliseconds);
            Utils.RegisterFunc(L, Utils.GETTER_IDX, "P50FrameMilliseconds", _g_get_P50FrameMilliseconds);
            Utils.RegisterFunc(L, Utils.GETTER_IDX, "P95FrameMilliseconds", _g_get_P95FrameMilliseconds);
            Utils.RegisterFunc(L, Utils.GETTER_IDX, "P99FrameMilliseconds", _g_get_P99FrameMilliseconds);
            Utils.RegisterFunc(L, Utils.GETTER_IDX, "AverageFps", _g_get_AverageFps);
            Utils.RegisterFunc(L, Utils.GETTER_IDX, "AverageCpuUsage", _g_get_AverageCpuUsage);
            Utils.RegisterFunc(L, Utils.GETTER_IDX, "MaxCpuUsage", _g_get_MaxCpuUsage);
            Utils.RegisterFunc(L, Utils.GETTER_IDX, "AverageGpuUsage", _g_get_AverageGpuUsage);
            Utils.RegisterFunc(L, Utils.GETTER_IDX, "MaxGpuUsage", _g_get_MaxGpuUsage);
            Utils.RegisterFunc(L, Utils.GETTER_IDX, "AverageManagedHeapBytes", _g_get_AverageManagedHeapBytes);
            Utils.RegisterFunc(L, Utils.GETTER_IDX, "MaxManagedHeapBytes", _g_get_MaxManagedHeapBytes);
            Utils.RegisterFunc(L, Utils.GETTER_IDX, "AverageWorkingSetBytes", _g_get_AverageWorkingSetBytes);
            Utils.RegisterFunc(L, Utils.GETTER_IDX, "MaxWorkingSetBytes", _g_get_MaxWorkingSetBytes);
            
			
			
			Utils.EndObjectRegister(type, L, translator, null, null,
			    null, null, null);

		    Utils.BeginClassRegister(type, L, __CreateInstance, 1, 0, 0);
			
			
            
			
			
			
			Utils.EndClassRegister(type, L, translator);
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CreateInstance(RealStatePtr L)
        {
            return LuaAPI.luaL_error(L, "GameFramework.XLua.LuaPerformanceStats does not have a constructor!");
        }
        
		
        
		
        
        
        
        
        
        
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_SampleCount(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                GameFramework.XLua.LuaPerformanceStats gen_to_be_invoked = (GameFramework.XLua.LuaPerformanceStats)translator.FastGetCSObj(L, 1);
                LuaAPI.xlua_pushinteger(L, gen_to_be_invoked.SampleCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_AverageFrameMilliseconds(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                GameFramework.XLua.LuaPerformanceStats gen_to_be_invoked = (GameFramework.XLua.LuaPerformanceStats)translator.FastGetCSObj(L, 1);
                LuaAPI.lua_pushnumber(L, gen_to_be_invoked.AverageFrameMilliseconds);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_MinFrameMilliseconds(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                GameFramework.XLua.LuaPerformanceStats gen_to_be_invoked = (GameFramework.XLua.LuaPerformanceStats)translator.FastGetCSObj(L, 1);
                LuaAPI.lua_pushnumber(L, gen_to_be_invoked.MinFrameMilliseconds);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_MaxFrameMilliseconds(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                GameFramework.XLua.LuaPerformanceStats gen_to_be_invoked = (GameFramework.XLua.LuaPerformanceStats)translator.FastGetCSObj(L, 1);
                LuaAPI.lua_pushnumber(L, gen_to_be_invoked.MaxFrameMilliseconds);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_P50FrameMilliseconds(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                GameFramework.XLua.LuaPerformanceStats gen_to_be_invoked = (GameFramework.XLua.LuaPerformanceStats)translator.FastGetCSObj(L, 1);
                LuaAPI.lua_pushnumber(L, gen_to_be_invoked.P50FrameMilliseconds);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_P95FrameMilliseconds(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                GameFramework.XLua.LuaPerformanceStats gen_to_be_invoked = (GameFramework.XLua.LuaPerformanceStats)translator.FastGetCSObj(L, 1);
                LuaAPI.lua_pushnumber(L, gen_to_be_invoked.P95FrameMilliseconds);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_P99FrameMilliseconds(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                GameFramework.XLua.LuaPerformanceStats gen_to_be_invoked = (GameFramework.XLua.LuaPerformanceStats)translator.FastGetCSObj(L, 1);
                LuaAPI.lua_pushnumber(L, gen_to_be_invoked.P99FrameMilliseconds);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_AverageFps(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                GameFramework.XLua.LuaPerformanceStats gen_to_be_invoked = (GameFramework.XLua.LuaPerformanceStats)translator.FastGetCSObj(L, 1);
                LuaAPI.lua_pushnumber(L, gen_to_be_invoked.AverageFps);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_AverageCpuUsage(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                GameFramework.XLua.LuaPerformanceStats gen_to_be_invoked = (GameFramework.XLua.LuaPerformanceStats)translator.FastGetCSObj(L, 1);
                LuaAPI.lua_pushnumber(L, gen_to_be_invoked.AverageCpuUsage);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_MaxCpuUsage(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                GameFramework.XLua.LuaPerformanceStats gen_to_be_invoked = (GameFramework.XLua.LuaPerformanceStats)translator.FastGetCSObj(L, 1);
                LuaAPI.lua_pushnumber(L, gen_to_be_invoked.MaxCpuUsage);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_AverageGpuUsage(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                GameFramework.XLua.LuaPerformanceStats gen_to_be_invoked = (GameFramework.XLua.LuaPerformanceStats)translator.FastGetCSObj(L, 1);
                LuaAPI.lua_pushnumber(L, gen_to_be_invoked.AverageGpuUsage);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_MaxGpuUsage(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                GameFramework.XLua.LuaPerformanceStats gen_to_be_invoked = (GameFramework.XLua.LuaPerformanceStats)translator.FastGetCSObj(L, 1);
                LuaAPI.lua_pushnumber(L, gen_to_be_invoked.MaxGpuUsage);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_AverageManagedHeapBytes(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                GameFramework.XLua.LuaPerformanceStats gen_to_be_invoked = (GameFramework.XLua.LuaPerformanceStats)translator.FastGetCSObj(L, 1);
                LuaAPI.lua_pushint64(L, gen_to_be_invoked.AverageManagedHeapBytes);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_MaxManagedHeapBytes(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                GameFramework.XLua.LuaPerformanceStats gen_to_be_invoked = (GameFramework.XLua.LuaPerformanceStats)translator.FastGetCSObj(L, 1);
                LuaAPI.lua_pushint64(L, gen_to_be_invoked.MaxManagedHeapBytes);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_AverageWorkingSetBytes(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                GameFramework.XLua.LuaPerformanceStats gen_to_be_invoked = (GameFramework.XLua.LuaPerformanceStats)translator.FastGetCSObj(L, 1);
                LuaAPI.lua_pushint64(L, gen_to_be_invoked.AverageWorkingSetBytes);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_MaxWorkingSetBytes(RealStatePtr L)
        {
		    try {
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			
                GameFramework.XLua.LuaPerformanceStats gen_to_be_invoked = (GameFramework.XLua.LuaPerformanceStats)translator.FastGetCSObj(L, 1);
                LuaAPI.lua_pushint64(L, gen_to_be_invoked.MaxWorkingSetBytes);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        
        
		
		
		
		
    }
}
