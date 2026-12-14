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
    public class GameFrameworkRuntimePoolPoolServiceWrap 
    {
        public static void __Register(RealStatePtr L)
        {
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			System.Type type = typeof(GameFramework.Runtime.Pool.PoolService);
			Utils.BeginObjectRegister(type, L, translator, 0, 0, 0, 0);
			
			
			
			
			
			
			Utils.EndObjectRegister(type, L, translator, null, null,
			    null, null, null);

		    Utils.BeginClassRegister(type, L, __CreateInstance, 12, 8, 0);
			Utils.RegisterFunc(L, Utils.CLS_IDX, "SchedulePrewarm", _m_SchedulePrewarm_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Clear", _m_Clear_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "TryGetInfo", _m_TryGetInfo_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "GetInfo", _m_GetInfo_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "DestroyPool", _m_DestroyPool_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "DestroyAll", _m_DestroyAll_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "SetMaxSize", _m_SetMaxSize_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "RentStringBuilder", _m_RentStringBuilder_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "ReturnStringBuilder", _m_ReturnStringBuilder_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Initialize", _m_Initialize_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Shutdown", _m_Shutdown_xlua_st_);
            
			
            
			Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "IsInitialized", _g_get_IsInitialized);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "PoolCount", _g_get_PoolCount);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "TotalSeconds", _g_get_TotalSeconds);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "BudgetFactor", _g_get_BudgetFactor);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "PrewarmQueueCount", _g_get_PrewarmQueueCount);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "LastPrewarmCount", _g_get_LastPrewarmCount);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "TotalPrewarmCreated", _g_get_TotalPrewarmCreated);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "BudgetFailureCount", _g_get_BudgetFailureCount);
            
			
			
			Utils.EndClassRegister(type, L, translator);
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CreateInstance(RealStatePtr L)
        {
            return LuaAPI.luaL_error(L, "GameFramework.Runtime.Pool.PoolService does not have a constructor!");
        }
        
		
        
		
        
        
        
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_SchedulePrewarm_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Pool.PoolKey _key;translator.Get(L, 1, out _key);
                    int _targetCount = LuaAPI.xlua_tointeger(L, 2);
                    
                        var gen_ret = GameFramework.Runtime.Pool.PoolService.SchedulePrewarm( _key, _targetCount );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Clear_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Pool.PoolKey _key;translator.Get(L, 1, out _key);
                    
                        var gen_ret = GameFramework.Runtime.Pool.PoolService.Clear( _key );
                        LuaAPI.xlua_pushinteger(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_TryGetInfo_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Pool.PoolKey _key;translator.Get(L, 1, out _key);
                    GameFramework.Pool.PoolInfo _info;
                    
                        var gen_ret = GameFramework.Runtime.Pool.PoolService.TryGetInfo( _key, out _info );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    translator.Push(L, _info);
                        
                    
                    
                    
                    return 2;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_GetInfo_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Pool.PoolKey _key;translator.Get(L, 1, out _key);
                    
                        var gen_ret = GameFramework.Runtime.Pool.PoolService.GetInfo( _key );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_DestroyPool_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Pool.PoolKey _key;translator.Get(L, 1, out _key);
                    GameFramework.Pool.PoolInfo _info;
                    
                        var gen_ret = GameFramework.Runtime.Pool.PoolService.DestroyPool( _key, out _info );
                        translator.Push(L, gen_ret);
                    translator.Push(L, _info);
                        
                    
                    
                    
                    return 2;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_DestroyAll_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
                
                {
                    
                        var gen_ret = GameFramework.Runtime.Pool.PoolService.DestroyAll(  );
                        LuaAPI.xlua_pushinteger(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_SetMaxSize_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Pool.PoolKey _key;translator.Get(L, 1, out _key);
                    int _maxSize = LuaAPI.xlua_tointeger(L, 2);
                    
                        var gen_ret = GameFramework.Runtime.Pool.PoolService.SetMaxSize( _key, _maxSize );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_RentStringBuilder_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    
                        var gen_ret = GameFramework.Runtime.Pool.PoolService.RentStringBuilder(  );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_ReturnStringBuilder_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    System.Text.StringBuilder _builder = (System.Text.StringBuilder)translator.GetObject(L, 1, typeof(System.Text.StringBuilder));
                    
                    GameFramework.Runtime.Pool.PoolService.ReturnStringBuilder( _builder );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Initialize_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Runtime.Pool.IPoolService _service = (GameFramework.Runtime.Pool.IPoolService)translator.GetObject(L, 1, typeof(GameFramework.Runtime.Pool.IPoolService));
                    
                    GameFramework.Runtime.Pool.PoolService.Initialize( _service );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Shutdown_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
                
                {
                    
                    GameFramework.Runtime.Pool.PoolService.Shutdown(  );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        
        
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_IsInitialized(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.lua_pushboolean(L, GameFramework.Runtime.Pool.PoolService.IsInitialized);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_PoolCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.Runtime.Pool.PoolService.PoolCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_TotalSeconds(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.lua_pushnumber(L, GameFramework.Runtime.Pool.PoolService.TotalSeconds);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_BudgetFactor(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.lua_pushnumber(L, GameFramework.Runtime.Pool.PoolService.BudgetFactor);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_PrewarmQueueCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.Runtime.Pool.PoolService.PrewarmQueueCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_LastPrewarmCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.Runtime.Pool.PoolService.LastPrewarmCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_TotalPrewarmCreated(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.lua_pushint64(L, GameFramework.Runtime.Pool.PoolService.TotalPrewarmCreated);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_BudgetFailureCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.Runtime.Pool.PoolService.BudgetFailureCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        
        
		
		
		
		
    }
}
