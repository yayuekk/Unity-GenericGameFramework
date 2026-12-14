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
    public class GameFrameworkUnityUIUIServiceWrap 
    {
        public static void __Register(RealStatePtr L)
        {
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			System.Type type = typeof(GameFramework.Unity.UI.UIService);
			Utils.BeginObjectRegister(type, L, translator, 0, 0, 0, 0);
			
			
			
			
			
			
			Utils.EndObjectRegister(type, L, translator, null, null,
			    null, null, null);

		    Utils.BeginClassRegister(type, L, __CreateInstance, 13, 4, 0);
			Utils.RegisterFunc(L, Utils.CLS_IDX, "IsOpen", _m_IsOpen_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "OpenAsync", _m_OpenAsync_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Close", _m_Close_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "CloseTop", _m_CloseTop_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "CloseAll", _m_CloseAll_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "GetStatus", _m_GetStatus_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "GetView", _m_GetView_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "CreateChildAsync", _m_CreateChildAsync_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "InstallLuaBridge", _m_InstallLuaBridge_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "UninstallLuaBridge", _m_UninstallLuaBridge_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Initialize", _m_Initialize_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Shutdown", _m_Shutdown_xlua_st_);
            
			
            
			Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "IsInitialized", _g_get_IsInitialized);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "OpenCount", _g_get_OpenCount);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "CacheCount", _g_get_CacheCount);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "CacheSeconds", _g_get_CacheSeconds);
            
			
			
			Utils.EndClassRegister(type, L, translator);
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CreateInstance(RealStatePtr L)
        {
            return LuaAPI.luaL_error(L, "GameFramework.Unity.UI.UIService does not have a constructor!");
        }
        
		
        
		
        
        
        
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_IsOpen_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
                
                {
                    string _key = LuaAPI.lua_tostring(L, 1);
                    
                        var gen_ret = GameFramework.Unity.UI.UIService.IsOpen( _key );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_OpenAsync_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 3&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& translator.Assignable<System.Action<GameFramework.Unity.UI.UIViewBase>>(L, 2)&& translator.Assignable<System.Action<string>>(L, 3)) 
                {
                    string _key = LuaAPI.lua_tostring(L, 1);
                    System.Action<GameFramework.Unity.UI.UIViewBase> _onOpened = translator.GetDelegate<System.Action<GameFramework.Unity.UI.UIViewBase>>(L, 2);
                    System.Action<string> _onFailed = translator.GetDelegate<System.Action<string>>(L, 3);
                    
                    GameFramework.Unity.UI.UIService.OpenAsync( _key, _onOpened, _onFailed );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 2&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& translator.Assignable<System.Action<GameFramework.Unity.UI.UIViewBase>>(L, 2)) 
                {
                    string _key = LuaAPI.lua_tostring(L, 1);
                    System.Action<GameFramework.Unity.UI.UIViewBase> _onOpened = translator.GetDelegate<System.Action<GameFramework.Unity.UI.UIViewBase>>(L, 2);
                    
                    GameFramework.Unity.UI.UIService.OpenAsync( _key, _onOpened );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Unity.UI.UIService.OpenAsync!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_Close_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 1&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)) 
                {
                    string _key = LuaAPI.lua_tostring(L, 1);
                    
                        var gen_ret = GameFramework.Unity.UI.UIService.Close( _key );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                if(gen_param_count == 2&& (LuaAPI.lua_isnil(L, 1) || LuaAPI.lua_type(L, 1) == LuaTypes.LUA_TSTRING)&& LuaTypes.LUA_TBOOLEAN == LuaAPI.lua_type(L, 2)) 
                {
                    string _key = LuaAPI.lua_tostring(L, 1);
                    bool _immediate = LuaAPI.lua_toboolean(L, 2);
                    
                        var gen_ret = GameFramework.Unity.UI.UIService.Close( _key, _immediate );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Unity.UI.UIService.Close!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_CloseTop_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
                
                {
                    
                        var gen_ret = GameFramework.Unity.UI.UIService.CloseTop(  );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_CloseAll_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
			    int gen_param_count = LuaAPI.lua_gettop(L);
            
                if(gen_param_count == 0) 
                {
                    
                    GameFramework.Unity.UI.UIService.CloseAll(  );
                    
                    
                    
                    return 0;
                }
                if(gen_param_count == 1&& LuaTypes.LUA_TBOOLEAN == LuaAPI.lua_type(L, 1)) 
                {
                    bool _releaseCache = LuaAPI.lua_toboolean(L, 1);
                    
                    GameFramework.Unity.UI.UIService.CloseAll( _releaseCache );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
            return LuaAPI.luaL_error(L, "invalid arguments to GameFramework.Unity.UI.UIService.CloseAll!");
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_GetStatus_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    string _key = LuaAPI.lua_tostring(L, 1);
                    
                        var gen_ret = GameFramework.Unity.UI.UIService.GetStatus( _key );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_GetView_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    string _key = LuaAPI.lua_tostring(L, 1);
                    
                        var gen_ret = GameFramework.Unity.UI.UIService.GetView( _key );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_CreateChildAsync_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.UIViewBase _owner = (GameFramework.Unity.UI.UIViewBase)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.UIViewBase));
                    string _key = LuaAPI.lua_tostring(L, 2);
                    UnityEngine.Transform _parent = (UnityEngine.Transform)translator.GetObject(L, 3, typeof(UnityEngine.Transform));
                    System.Action<GameFramework.Unity.UI.UIViewBase> _onLoaded = translator.GetDelegate<System.Action<GameFramework.Unity.UI.UIViewBase>>(L, 4);
                    System.Action<string> _onFailed = translator.GetDelegate<System.Action<string>>(L, 5);
                    
                    GameFramework.Unity.UI.UIService.CreateChildAsync( _owner, _key, _parent, _onLoaded, _onFailed );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_InstallLuaBridge_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Unity.UI.IUILuaBridge _bridge = (GameFramework.Unity.UI.IUILuaBridge)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.IUILuaBridge));
                    
                    GameFramework.Unity.UI.UIService.InstallLuaBridge( _bridge );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_UninstallLuaBridge_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
                
                {
                    
                    GameFramework.Unity.UI.UIService.UninstallLuaBridge(  );
                    
                    
                    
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
                    GameFramework.Unity.UI.IUIService _service = (GameFramework.Unity.UI.IUIService)translator.GetObject(L, 1, typeof(GameFramework.Unity.UI.IUIService));
                    
                    GameFramework.Unity.UI.UIService.Initialize( _service );
                    
                    
                    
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
                    
                    GameFramework.Unity.UI.UIService.Shutdown(  );
                    
                    
                    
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
            
			    LuaAPI.lua_pushboolean(L, GameFramework.Unity.UI.UIService.IsInitialized);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_OpenCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.Unity.UI.UIService.OpenCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_CacheCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.Unity.UI.UIService.CacheCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_CacheSeconds(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.lua_pushnumber(L, GameFramework.Unity.UI.UIService.CacheSeconds);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        
        
		
		
		
		
    }
}
