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
    public class GameFrameworkXLuaLuaTimeWrap 
    {
        public static void __Register(RealStatePtr L)
        {
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			System.Type type = typeof(GameFramework.XLua.LuaTime);
			Utils.BeginObjectRegister(type, L, translator, 0, 0, 0, 0);
			
			
			
			
			
			
			Utils.EndObjectRegister(type, L, translator, null, null,
			    null, null, null);

		    Utils.BeginClassRegister(type, L, __CreateInstance, 4, 5, 0);
			Utils.RegisterFunc(L, Utils.CLS_IDX, "Schedule", _m_Schedule_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Subscribe", _m_Subscribe_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "ClearTimers", _m_ClearTimers_xlua_st_);
            
			
            
			Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "NowUnixMilliseconds", _g_get_NowUnixMilliseconds);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "DeltaSeconds", _g_get_DeltaSeconds);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "TotalSeconds", _g_get_TotalSeconds);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "FrameCount", _g_get_FrameCount);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "ActiveTimerCount", _g_get_ActiveTimerCount);
            
			
			
			Utils.EndClassRegister(type, L, translator);
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CreateInstance(RealStatePtr L)
        {
            return LuaAPI.luaL_error(L, "GameFramework.XLua.LuaTime does not have a constructor!");
        }
        
		
        
		
        
        
        
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Schedule_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Timer.TimerType _type;translator.Get(L, 1, out _type);
                    int _repeatCount = LuaAPI.xlua_tointeger(L, 2);
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 3, typeof(XLua.LuaFunction));
                    
                        var gen_ret = GameFramework.XLua.LuaTime.Schedule( _type, _repeatCount, _handler );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Subscribe_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Time.TimeBoundaryKind _kinds;translator.Get(L, 1, out _kinds);
                    XLua.LuaFunction _handler = (XLua.LuaFunction)translator.GetObject(L, 2, typeof(XLua.LuaFunction));
                    
                        var gen_ret = GameFramework.XLua.LuaTime.Subscribe( _kinds, _handler );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_ClearTimers_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
                
                {
                    
                        var gen_ret = GameFramework.XLua.LuaTime.ClearTimers(  );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        
        
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_NowUnixMilliseconds(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.lua_pushnumber(L, GameFramework.XLua.LuaTime.NowUnixMilliseconds);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_DeltaSeconds(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.lua_pushnumber(L, GameFramework.XLua.LuaTime.DeltaSeconds);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_TotalSeconds(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.lua_pushnumber(L, GameFramework.XLua.LuaTime.TotalSeconds);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_FrameCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.lua_pushint64(L, GameFramework.XLua.LuaTime.FrameCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_ActiveTimerCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.XLua.LuaTime.ActiveTimerCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        
        
		
		
		
		
    }
}
