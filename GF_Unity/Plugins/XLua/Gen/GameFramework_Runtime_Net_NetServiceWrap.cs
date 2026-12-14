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
    public class GameFrameworkRuntimeNetNetServiceWrap 
    {
        public static void __Register(RealStatePtr L)
        {
			ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
			System.Type type = typeof(GameFramework.Runtime.Net.NetService);
			Utils.BeginObjectRegister(type, L, translator, 0, 0, 0, 0);
			
			
			
			
			
			
			Utils.EndObjectRegister(type, L, translator, null, null,
			    null, null, null);

		    Utils.BeginClassRegister(type, L, __CreateInstance, 12, 3, 0);
			Utils.RegisterFunc(L, Utils.CLS_IDX, "UnregisterHandler", _m_UnregisterHandler_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "UnregisterListener", _m_UnregisterListener_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "ConnectTcp", _m_ConnectTcp_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "ConnectKcp", _m_ConnectKcp_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "ConnectWebSocket", _m_ConnectWebSocket_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "OpenHttp", _m_OpenHttp_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "CloseChannel", _m_CloseChannel_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "InstallHttpTransport", _m_InstallHttpTransport_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "CopyStats", _m_CopyStats_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Initialize", _m_Initialize_xlua_st_);
            Utils.RegisterFunc(L, Utils.CLS_IDX, "Shutdown", _m_Shutdown_xlua_st_);
            
			
            
			Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "IsInitialized", _g_get_IsInitialized);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "ChannelCapacity", _g_get_ChannelCapacity);
            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, "ChannelCount", _g_get_ChannelCount);
            
			
			
			Utils.EndClassRegister(type, L, translator);
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int __CreateInstance(RealStatePtr L)
        {
            return LuaAPI.luaL_error(L, "GameFramework.Runtime.Net.NetService does not have a constructor!");
        }
        
		
        
		
        
        
        
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_UnregisterHandler_xlua_st_(RealStatePtr L)
        {
		    try {
            
            
            
                
                {
                    ushort _messageId = (ushort)LuaAPI.xlua_tointeger(L, 1);
                    
                        var gen_ret = GameFramework.Runtime.Net.NetService.UnregisterHandler( _messageId );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_UnregisterListener_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Net.INetChannelListener _listener = (GameFramework.Net.INetChannelListener)translator.GetObject(L, 1, typeof(GameFramework.Net.INetChannelListener));
                    
                        var gen_ret = GameFramework.Runtime.Net.NetService.UnregisterListener( _listener );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_ConnectTcp_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Net.TcpChannelOptions _options = (GameFramework.Net.TcpChannelOptions)translator.GetObject(L, 1, typeof(GameFramework.Net.TcpChannelOptions));
                    
                        var gen_ret = GameFramework.Runtime.Net.NetService.ConnectTcp( _options );
                        translator.PushAny(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_ConnectKcp_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Net.KcpChannelOptions _options = (GameFramework.Net.KcpChannelOptions)translator.GetObject(L, 1, typeof(GameFramework.Net.KcpChannelOptions));
                    
                        var gen_ret = GameFramework.Runtime.Net.NetService.ConnectKcp( _options );
                        translator.PushAny(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_ConnectWebSocket_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Net.WebSocketChannelOptions _options = (GameFramework.Net.WebSocketChannelOptions)translator.GetObject(L, 1, typeof(GameFramework.Net.WebSocketChannelOptions));
                    
                        var gen_ret = GameFramework.Runtime.Net.NetService.ConnectWebSocket( _options );
                        translator.PushAny(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_OpenHttp_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Net.HttpChannelOptions _options = (GameFramework.Net.HttpChannelOptions)translator.GetObject(L, 1, typeof(GameFramework.Net.HttpChannelOptions));
                    
                        var gen_ret = GameFramework.Runtime.Net.NetService.OpenHttp( _options );
                        translator.PushAny(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_CloseChannel_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Net.INetChannel _channel = (GameFramework.Net.INetChannel)translator.GetObject(L, 1, typeof(GameFramework.Net.INetChannel));
                    
                        var gen_ret = GameFramework.Runtime.Net.NetService.CloseChannel( _channel );
                        LuaAPI.lua_pushboolean(L, gen_ret);
                    
                    
                    
                    return 1;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_InstallHttpTransport_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    GameFramework.Net.IHttpTransport _transport = (GameFramework.Net.IHttpTransport)translator.GetObject(L, 1, typeof(GameFramework.Net.IHttpTransport));
                    
                    GameFramework.Runtime.Net.NetService.InstallHttpTransport( _transport );
                    
                    
                    
                    return 0;
                }
                
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _m_CopyStats_xlua_st_(RealStatePtr L)
        {
		    try {
            
                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);
            
            
            
                
                {
                    
                        var gen_ret = GameFramework.Runtime.Net.NetService.CopyStats(  );
                        translator.Push(L, gen_ret);
                    
                    
                    
                    return 1;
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
                    GameFramework.Runtime.Net.INetService _service = (GameFramework.Runtime.Net.INetService)translator.GetObject(L, 1, typeof(GameFramework.Runtime.Net.INetService));
                    
                    GameFramework.Runtime.Net.NetService.Initialize( _service );
                    
                    
                    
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
                    
                    GameFramework.Runtime.Net.NetService.Shutdown(  );
                    
                    
                    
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
            
			    LuaAPI.lua_pushboolean(L, GameFramework.Runtime.Net.NetService.IsInitialized);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_ChannelCapacity(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.Runtime.Net.NetService.ChannelCapacity);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]
        static int _g_get_ChannelCount(RealStatePtr L)
        {
		    try {
            
			    LuaAPI.xlua_pushinteger(L, GameFramework.Runtime.Net.NetService.ChannelCount);
            } catch(System.Exception gen_e) {
                return LuaAPI.luaL_error(L, "c# exception:" + gen_e);
            }
            return 1;
        }
        
        
        
		
		
		
		
    }
}
